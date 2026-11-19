using System;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public interface IJsonConcurrencyManager : IDisposable
    {
        bool IsSingleProcessLockHeld { get; }
        bool IsCurrentFlowHoldingWriterLock { get; }
        void EnsureProcessInstanceLock(string storageRootPath);
        Task<IAsyncDisposable> AcquireWriterLockAsync(CancellationToken cancellationToken = default);
        IAsyncDisposable AcquireWriterLock();
        Task<IDisposable> AcquireKeyedLockAsync(string lockKey, CancellationToken cancellationToken = default);
        void ExecuteUnderReadLock(Action action);
        T ExecuteUnderReadLock<T>(Func<T> func);
        void ExecuteUnderStateMutationLock(Action action);
        void ValidateOptimisticVersion(int expectedVersion, int actualVersion, string entityName, Guid entityId);
    }
}
