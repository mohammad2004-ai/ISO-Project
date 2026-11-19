using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Storage;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public interface IJsonTransactionSession : IDbContextTransaction
    {
        bool IsCompleted { get; }
    }

    public interface IJsonTransactionManager
    {
        bool HasActiveTransaction { get; }
        IJsonTransactionSession? CurrentTransaction { get; }
        Task<IJsonTransactionSession> BeginTransactionAsync(CancellationToken cancellationToken = default);
        IJsonTransactionSession BeginTransaction();

        /// <summary>
        /// Saves current WorkingState changes either into the active explicit transaction
        /// (running validation while deferring disk commit until CommitAsync) OR in an
        /// automatic single-call atomic transaction.
        /// </summary>
        Task PersistChangesAsync(CancellationToken cancellationToken = default);
        void PersistChanges();

        Task PersistPendingChangesAsync(Action applyPendingMutations, bool joinExistingTransaction = false, CancellationToken cancellationToken = default);
        void PersistPendingChanges(Action applyPendingMutations, bool joinExistingTransaction = false);
    }
}

