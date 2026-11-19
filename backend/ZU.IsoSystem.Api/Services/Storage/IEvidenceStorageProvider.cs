using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Services.Storage
{
    public interface IEvidenceStorageProvider
    {
        Task<string> SaveAsync(Stream fileStream, string relativePath, CancellationToken cancellationToken = default);
        Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default);
        Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default);
        Task<bool> ExistsAsync(string storagePath, CancellationToken cancellationToken = default);
        string GetPhysicalPath(string storagePath);
    }
}

