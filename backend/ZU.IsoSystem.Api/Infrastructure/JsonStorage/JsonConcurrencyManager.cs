using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonConcurrencyManager : IJsonConcurrencyManager
    {
        private sealed class WriterLockContext
        {
            public int Depth;
        }

        private readonly JsonStorageOptions _options;
        private readonly SemaphoreSlim _writerSemaphore = new(1, 1);
        private readonly ReaderWriterLockSlim _inMemoryStateRwLock = new(LockRecursionPolicy.SupportsRecursion);
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyedLocks = new(StringComparer.OrdinalIgnoreCase);
        private readonly AsyncLocal<WriterLockContext?> _writerContext = new();
        private readonly object _instanceLockSync = new();
        private FileStream? _processLockFileStream;
        private string? _lockedRootPath;
        private bool _disposed;

        public JsonConcurrencyManager(IOptions<JsonStorageOptions> options)
        {
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));

            if (_options.AllowMultiInstance)
            {
                throw new InvalidOperationException(
                    "FATAL CONFIGURATION ERROR: Multi-instance execution against local JSON file storage (JsonStorage:AllowMultiInstance=true) " +
                    "is strictly unsupported because distributed filesystem locking and shared consensus storage are not configured.");
            }
        }

        public bool IsSingleProcessLockHeld => _processLockFileStream != null;
        public bool IsCurrentFlowHoldingWriterLock => _writerContext.Value is { } ctx && Volatile.Read(ref ctx.Depth) > 0;

        public void EnsureProcessInstanceLock(string storageRootPath)
        {
            if (_options.AllowMultiInstance)
            {
                throw new InvalidOperationException(
                    "FATAL CONFIGURATION ERROR: Multi-instance JSON storage execution is strictly unsupported.");
            }

            if (string.IsNullOrWhiteSpace(storageRootPath))
            {
                throw new ArgumentException("Storage root path cannot be empty.", nameof(storageRootPath));
            }

            lock (_instanceLockSync)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(JsonConcurrencyManager));

                var fullRoot = Path.GetFullPath(storageRootPath);
                if (_processLockFileStream != null && string.Equals(_lockedRootPath, fullRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                Directory.CreateDirectory(fullRoot);
                var lockFilePath = Path.Combine(fullRoot, "storage.lock");

                try
                {
                    _processLockFileStream?.Dispose();
                    _processLockFileStream = new FileStream(
                        lockFilePath,
                        FileMode.OpenOrCreate,
                        FileAccess.ReadWrite,
                        FileShare.None,
                        bufferSize: 1,
                        FileOptions.DeleteOnClose);

                    var pidBytes = System.Text.Encoding.UTF8.GetBytes($"pid={Environment.ProcessId};startedUtc={DateTime.UtcNow:O}");
                    _processLockFileStream.SetLength(0);
                    _processLockFileStream.Write(pidBytes, 0, pidBytes.Length);
                    _processLockFileStream.Flush(flushToDisk: true);
                    _lockedRootPath = fullRoot;
                }
                catch (IOException ex)
                {
                    throw new JsonConcurrencyException(
                        $"Another process holds an active lock on JSON storage root '{fullRoot}'. Single-process exclusive writer lock could not be acquired.",
                        ex);
                }
            }
        }

        public Task<IAsyncDisposable> AcquireWriterLockAsync(CancellationToken cancellationToken = default)
        {
            var existing = _writerContext.Value;
            if (existing != null && Volatile.Read(ref existing.Depth) > 0)
            {
                Interlocked.Increment(ref existing.Depth);
                return Task.FromResult<IAsyncDisposable>(new ReentrantWriterReleaser(existing, _writerSemaphore, acquiredSemaphore: false));
            }

            // Allocate context synchronously in caller's ExecutionContext BEFORE awaiting so AsyncLocal flows across subsequent awaits in caller.
            var newCtx = new WriterLockContext();
            _writerContext.Value = newCtx;
            return WaitAndAcquireAsync(newCtx, cancellationToken);
        }

        private async Task<IAsyncDisposable> WaitAndAcquireAsync(WriterLockContext ctx, CancellationToken cancellationToken)
        {
            await _writerSemaphore.WaitAsync(cancellationToken);
            Interlocked.Exchange(ref ctx.Depth, 1);
            return new ReentrantWriterReleaser(ctx, _writerSemaphore, acquiredSemaphore: true);
        }

        public IAsyncDisposable AcquireWriterLock()
        {
            var existing = _writerContext.Value;
            if (existing != null && Volatile.Read(ref existing.Depth) > 0)
            {
                Interlocked.Increment(ref existing.Depth);
                return new ReentrantWriterReleaser(existing, _writerSemaphore, acquiredSemaphore: false);
            }

            var newCtx = new WriterLockContext();
            _writerContext.Value = newCtx;
            _writerSemaphore.Wait();
            Interlocked.Exchange(ref newCtx.Depth, 1);
            return new ReentrantWriterReleaser(newCtx, _writerSemaphore, acquiredSemaphore: true);
        }

        public async Task<IDisposable> AcquireKeyedLockAsync(string lockKey, CancellationToken cancellationToken = default)
        {
            var sem = _keyedLocks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));
            await sem.WaitAsync(cancellationToken);
            return new SemaphoreReleaser(sem);
        }

        public void ExecuteUnderReadLock(Action action)
        {
            _inMemoryStateRwLock.EnterReadLock();
            try
            {
                action();
            }
            finally
            {
                _inMemoryStateRwLock.ExitReadLock();
            }
        }

        public T ExecuteUnderReadLock<T>(Func<T> func)
        {
            _inMemoryStateRwLock.EnterReadLock();
            try
            {
                return func();
            }
            finally
            {
                _inMemoryStateRwLock.ExitReadLock();
            }
        }

        public void ExecuteUnderStateMutationLock(Action action)
        {
            _inMemoryStateRwLock.EnterWriteLock();
            try
            {
                action();
            }
            finally
            {
                _inMemoryStateRwLock.ExitWriteLock();
            }
        }

        public void ValidateOptimisticVersion(int expectedVersion, int actualVersion, string entityName, Guid entityId)
        {
            if (expectedVersion != actualVersion)
            {
                throw new JsonConcurrencyException(
                    $"Optimistic concurrency conflict on {entityName} ({entityId}): expected revision {expectedVersion}, current revision {actualVersion}.");
            }
        }

        public void Dispose()
        {
            lock (_instanceLockSync)
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    _processLockFileStream?.Dispose();
                }
                catch
                {
                }
                _processLockFileStream = null;
                _lockedRootPath = null;
            }
            _writerSemaphore.Dispose();
            _inMemoryStateRwLock.Dispose();
        }

        private sealed class ReentrantWriterReleaser : IAsyncDisposable
        {
            private readonly WriterLockContext _ctx;
            private readonly SemaphoreSlim _semaphore;
            private readonly bool _acquiredSemaphore;
            private int _disposed;

            public ReentrantWriterReleaser(WriterLockContext ctx, SemaphoreSlim semaphore, bool acquiredSemaphore)
            {
                _ctx = ctx;
                _semaphore = semaphore;
                _acquiredSemaphore = acquiredSemaphore;
            }

            public ValueTask DisposeAsync()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    Interlocked.Decrement(ref _ctx.Depth);
                    if (_acquiredSemaphore)
                    {
                        _semaphore.Release();
                    }
                }
                return ValueTask.CompletedTask;
            }
        }

        private sealed class SemaphoreReleaser : IDisposable
        {
            private readonly SemaphoreSlim _semaphore;
            private int _disposed;

            public SemaphoreReleaser(SemaphoreSlim semaphore) => _semaphore = semaphore;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    _semaphore.Release();
                }
            }
        }
    }
}
