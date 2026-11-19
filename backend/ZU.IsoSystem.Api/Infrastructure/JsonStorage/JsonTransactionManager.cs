using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonTransactionManager : IJsonTransactionManager
    {
        private readonly IJsonStore _store;
        private readonly IJsonConcurrencyManager _concurrency;
        private readonly IJsonIntegrityValidator _validator;
        private readonly JsonStorageOptions _options;
        private readonly ILogger<JsonTransactionManager> _logger;
        private ActiveJsonTransactionSession? _currentTransaction;

        public JsonTransactionManager(
            IJsonStore store,
            IJsonConcurrencyManager concurrency,
            IJsonIntegrityValidator validator,
            IOptions<JsonStorageOptions> options,
            ILogger<JsonTransactionManager> logger)
        {
            _store = store;
            _concurrency = concurrency;
            _validator = validator;
            _options = options.Value;
            _logger = logger;
        }

        public bool HasActiveTransaction => _currentTransaction != null && !_currentTransaction.IsCompleted;
        public IJsonTransactionSession? CurrentTransaction => HasActiveTransaction ? _currentTransaction : null;

        public async Task<IJsonTransactionSession> BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);

            var writerReleaser = await _concurrency.AcquireWriterLockAsync(cancellationToken);
            try
            {
                if (_currentTransaction != null && !_currentTransaction.IsCompleted)
                {
                    // Nested explicit transaction joins the active transaction cleanly
                    await writerReleaser.DisposeAsync();
                    return new NestedTransactionWrapper(_currentTransaction);
                }

                await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);

                var txId = Guid.NewGuid();
                var session = new ActiveJsonTransactionSession(
                    txId,
                    this,
                    _store,
                    _validator,
                    _options,
                    _logger,
                    writerReleaser);

                _currentTransaction = session;
                return session;
            }
            catch
            {
                await writerReleaser.DisposeAsync();
                throw;
            }
        }

        public IJsonTransactionSession BeginTransaction()
        {
            return BeginTransactionAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public Task PersistChangesAsync(CancellationToken cancellationToken = default)
            => PersistPendingChangesAsync(static () => { }, joinExistingTransaction: HasActiveTransaction, cancellationToken);

        public void PersistChanges()
            => PersistPendingChanges(static () => { }, joinExistingTransaction: HasActiveTransaction);

        public async Task PersistPendingChangesAsync(
            Action applyPendingMutations,
            bool joinExistingTransaction = false,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(applyPendingMutations);
            await _store.EnsureInitializedAsync(cancellationToken);

            if (joinExistingTransaction && HasActiveTransaction)
            {
                // Validate integrity eagerly within the caller's own active explicit transaction; rollback working state if invalid.
                try
                {
                    _concurrency.ExecuteUnderStateMutationLock(applyPendingMutations);
                    _validator.ValidateCommit(_store.CommittedState, _store.WorkingState);
                    _store.WorkingState.FixupNavigations();
                    return;
                }
                catch
                {
                    _store.RestoreWorkingStateFromCommittedBytes();
                    throw;
                }
            }

            // Acquire writer lock strictly in queue and execute an isolated single-call atomic WAL transaction.
            await using var tx = await BeginTransactionAsync(cancellationToken);
            try
            {
                _concurrency.ExecuteUnderStateMutationLock(applyPendingMutations);
                await tx.CommitAsync(cancellationToken);
            }
            catch
            {
                await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public void PersistPendingChanges(Action applyPendingMutations, bool joinExistingTransaction = false)
        {
            PersistPendingChangesAsync(applyPendingMutations, joinExistingTransaction, CancellationToken.None).GetAwaiter().GetResult();
        }

        internal void ClearCurrent(ActiveJsonTransactionSession session)
        {
            if (ReferenceEquals(_currentTransaction, session))
            {
                _currentTransaction = null;
            }
        }

        internal sealed class ActiveJsonTransactionSession : IJsonTransactionSession
        {
            private readonly JsonTransactionManager _manager;
            private readonly IJsonStore _store;
            private readonly IJsonIntegrityValidator _validator;
            private readonly JsonStorageOptions _options;
            private readonly ILogger _logger;
            private readonly IAsyncDisposable _writerLockReleaser;
            private bool _committed;
            private bool _rolledBack;
            private bool _disposed;

            public Guid TransactionId { get; }
            public bool IsCompleted => _committed || _rolledBack || _disposed;

            public ActiveJsonTransactionSession(
                Guid transactionId,
                JsonTransactionManager manager,
                IJsonStore store,
                IJsonIntegrityValidator validator,
                JsonStorageOptions options,
                ILogger logger,
                IAsyncDisposable writerLockReleaser)
            {
                TransactionId = transactionId;
                _manager = manager;
                _store = store;
                _validator = validator;
                _options = options;
                _logger = logger;
                _writerLockReleaser = writerLockReleaser;
            }

            public void Commit() => CommitAsync(CancellationToken.None).GetAwaiter().GetResult();

            public async Task CommitAsync(CancellationToken cancellationToken = default)
            {
                if (_committed) return;
                if (_rolledBack) throw new InvalidOperationException("Cannot commit a transaction that has already been rolled back.");

                var txDir = Path.Combine(_store.JournalDirectoryPath, $"tx-{TransactionId:N}");
                var opToken = TransactionId.ToString("N")[..12];
                IReadOnlyList<string> modifiedCollections = Array.Empty<string>();
                Dictionary<string, byte[]> postImageBytes = new();

                try
                {
                    // 1. Validate full integrity of WorkingState against CommittedState before writing anything to disk
                    _validator.ValidateCommit(_store.CommittedState, _store.WorkingState);
                    _store.WorkingState.FixupNavigations();

                    // 2. Serialize all collections and find exact changed subset
                    postImageBytes = _store.SerializeAllWorkingCollections();
                    modifiedCollections = _store.DetectChangedCollections(postImageBytes);

                    if (modifiedCollections.Count == 0)
                    {
                        _committed = true;
                        return;
                    }

                    // 3. Write WAL Journal (Pre-Images + Post-Images + Prepared status)
                    var now = DateTime.UtcNow;
                    var preDir = Path.Combine(txDir, "pre");
                    var postDir = Path.Combine(txDir, "post");
                    Directory.CreateDirectory(preDir);
                    Directory.CreateDirectory(postDir);

                    var committedBytes = _store.GetCommittedEnvelopeBytes();
                    foreach (var colName in modifiedCollections)
                    {
                        var fileName = JsonCollectionNames.GetCollectionFileName(colName);
                        if (committedBytes.TryGetValue(colName, out var preBytes))
                        {
                            await JsonEntitySerializer.WriteAtomicAsync(
                                Path.Combine(preDir, fileName),
                                preBytes,
                                $"pre-{opToken}",
                                simulateDiskFailure: false,
                                cancellationToken);
                        }

                        await JsonEntitySerializer.WriteAtomicAsync(
                            Path.Combine(postDir, fileName),
                            postImageBytes[colName],
                            $"post-{opToken}",
                            simulateDiskFailure: false,
                            cancellationToken);
                    }

                    var meta = new TransactionJournalMeta
                    {
                        TransactionId = TransactionId,
                        Status = "Prepared",
                        StartedAtUtc = now,
                        PreparedAtUtc = DateTime.UtcNow,
                        ModifiedCollections = modifiedCollections.ToList()
                    };

                    await JsonEntitySerializer.WriteAtomicAsync(
                        Path.Combine(txDir, "meta.json"),
                        JsonEntitySerializer.SerializeObjectBytes(meta),
                        $"meta-{opToken}",
                        simulateDiskFailure: false,
                        cancellationToken);

                    // Fault injection hook for crash recovery tests (Prepared journal left on disk!)
                    if (_options.SimulateCrashBeforeCommitCompletion)
                    {
                        throw new IOException($"Simulated crash/interruption after Prepared journal write for transaction '{TransactionId}'.");
                    }

                    // 4. Atomically write modified collections into state/ & update manifest/indexes/committed cache
                    await _store.CommitPreparedChangesAsync(modifiedCollections, postImageBytes, opToken, cancellationToken);

                    // 5. Mark journal Committed and archive to transactions/
                    meta.Status = "Committed";
                    meta.CompletedAtUtc = DateTime.UtcNow;
                    var archivePath = Path.Combine(_store.TransactionsDirectoryPath, $"tx-{TransactionId:N}.committed.json");
                    await JsonEntitySerializer.WriteAtomicAsync(
                        archivePath,
                        JsonEntitySerializer.SerializeObjectBytes(meta),
                        $"arc-{opToken}",
                        simulateDiskFailure: false,
                        cancellationToken);

                    try { Directory.Delete(txDir, recursive: true); } catch { }
                    _committed = true;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "JSON transaction '{TxId}' aborted during commit; executing rollback of working and disk state.", TransactionId);
                    await SafeRollbackInternalAsync(txDir, modifiedCollections, cancellationToken);
                    throw;
                }
                finally
                {
                    _manager.ClearCurrent(this);
                }
            }

            public void Rollback() => RollbackAsync(CancellationToken.None).GetAwaiter().GetResult();

            public async Task RollbackAsync(CancellationToken cancellationToken = default)
            {
                if (_committed || _rolledBack) return;
                var txDir = Path.Combine(_store.JournalDirectoryPath, $"tx-{TransactionId:N}");
                await SafeRollbackInternalAsync(txDir, Array.Empty<string>(), cancellationToken);
            }

            private async Task SafeRollbackInternalAsync(
                string txDir,
                IReadOnlyList<string> candidateModified,
                CancellationToken cancellationToken)
            {
                try
                {
                    // Restore any partially committed files on disk back to committedBytes (skip if SimulateCrashBeforeCommitCompletion is active so crash recovery tests can observe raw Prepared journal on disk!)
                    if (!_options.SimulateCrashBeforeCommitCompletion)
                    {
                        var committedBytes = _store.GetCommittedEnvelopeBytes();
                        foreach (var col in candidateModified)
                        {
                            if (committedBytes.TryGetValue(col, out var preBytes))
                            {
                                var targetPath = Path.Combine(_store.StateDirectoryPath, JsonCollectionNames.GetCollectionFileName(col));
                                await JsonEntitySerializer.WriteAtomicAsync(
                                    targetPath,
                                    preBytes,
                                    $"rb-{TransactionId:N}"[..15],
                                    simulateDiskFailure: false,
                                    cancellationToken);
                            }
                        }

                        if (Directory.Exists(txDir))
                        {
                            var metaPath = Path.Combine(txDir, "meta.json");
                            if (File.Exists(metaPath))
                            {
                                try
                                {
                                    var meta = JsonEntitySerializer.Deserialize<TransactionJournalMeta>(
                                        await File.ReadAllTextAsync(metaPath, cancellationToken), metaPath);
                                    meta.Status = "RolledBack";
                                    meta.CompletedAtUtc = DateTime.UtcNow;
                                    var archivePath = Path.Combine(_store.TransactionsDirectoryPath, $"tx-{TransactionId:N}.rolledback.json");
                                    await JsonEntitySerializer.WriteAtomicAsync(
                                        archivePath,
                                        JsonEntitySerializer.SerializeObjectBytes(meta),
                                        "rb-arc",
                                        simulateDiskFailure: false,
                                        cancellationToken);
                                }
                                catch { }
                            }
                            try { Directory.Delete(txDir, recursive: true); } catch { }
                        }
                    }

                    // Always restore in-memory WorkingState cleanly back to last committed valid state
                    _store.RestoreWorkingStateFromCommittedBytes(candidateModified.Count > 0 ? candidateModified : null);
                }
                finally
                {
                    _rolledBack = true;
                    _manager.ClearCurrent(this);
                }
            }

            public void Dispose()
            {
                DisposeAsync().AsTask().GetAwaiter().GetResult();
            }

            public async ValueTask DisposeAsync()
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    if (!_committed && !_rolledBack)
                    {
                        await RollbackAsync(CancellationToken.None);
                    }
                }
                finally
                {
                    _manager.ClearCurrent(this);
                    await _writerLockReleaser.DisposeAsync();
                }
            }
        }

        private sealed class NestedTransactionWrapper : IJsonTransactionSession
        {
            private readonly ActiveJsonTransactionSession _inner;
            public NestedTransactionWrapper(ActiveJsonTransactionSession inner) => _inner = inner;
            public Guid TransactionId => _inner.TransactionId;
            public bool IsCompleted => _inner.IsCompleted;
            public void Commit() { }
            public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
            public void Rollback() => _inner.Rollback();
            public Task RollbackAsync(CancellationToken cancellationToken = default) => _inner.RollbackAsync(cancellationToken);
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

