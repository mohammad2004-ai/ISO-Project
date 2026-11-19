using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Models.Configuration;

namespace ZU.IsoSystem.Api.Services.Storage
{
    public class LocalFileSystemStorageProvider : IEvidenceStorageProvider
    {
        private readonly string _rootDirectory;
        private readonly ILogger<LocalFileSystemStorageProvider> _logger;

        public LocalFileSystemStorageProvider(IOptions<EvidenceSettings> settings, ILogger<LocalFileSystemStorageProvider> logger)
        {
            _logger = logger;
            var configuredPath = settings.Value.EvidenceRootPath ?? "storage/evidence";

            _rootDirectory = Path.IsPathRooted(configuredPath)
                ? Path.GetFullPath(configuredPath)
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configuredPath));

            if (!Directory.Exists(_rootDirectory))
            {
                Directory.CreateDirectory(_rootDirectory);
            }

            _logger.LogInformation("LocalFileSystemStorageProvider initialized with root directory: '{RootDirectory}'", _rootDirectory);
        }

        public string GetPhysicalPath(string storagePath)
        {
            if (string.IsNullOrWhiteSpace(storagePath))
            {
                throw new ArgumentException("Storage path cannot be empty", nameof(storagePath));
            }

            var normalizedPath = storagePath.Replace('\\', '/').TrimStart('/');
            var combinedPath = Path.GetFullPath(Path.Combine(_rootDirectory, normalizedPath));

            // Hard Anti-traversal guard
            if (!combinedPath.StartsWith(_rootDirectory, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogCritical("Security Alert: Path traversal attempt detected with storage path: '{StoragePath}'", storagePath);
                throw new InvalidOperationException("Illegal path traversal attempted.");
            }

            return combinedPath;
        }

        public async Task<string> SaveAsync(Stream fileStream, string relativePath, CancellationToken cancellationToken = default)
        {
            var physicalPath = GetPhysicalPath(relativePath);
            var directory = Path.GetDirectoryName(physicalPath);

            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            fileStream.Position = 0;
            using (var destinationStream = new FileStream(physicalPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await fileStream.CopyToAsync(destinationStream, 81920, cancellationToken);
            }

            _logger.LogInformation("Evidence file stored successfully at relative path: '{RelativePath}'", relativePath);
            return relativePath;
        }

        public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
        {
            var physicalPath = GetPhysicalPath(storagePath);
            if (!File.Exists(physicalPath))
            {
                _logger.LogWarning("Evidence file not found on disk at physical path: '{PhysicalPath}'", physicalPath);
                throw new FileNotFoundException($"Evidence file not found: {storagePath}");
            }

            Stream stream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            return Task.FromResult(stream);
        }

        public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
        {
            try
            {
                var physicalPath = GetPhysicalPath(storagePath);
                if (File.Exists(physicalPath))
                {
                    File.Delete(physicalPath);
                    _logger.LogInformation("Cleaned up file at: '{PhysicalPath}'", physicalPath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to clean up evidence file at: '{StoragePath}'", storagePath);
            }

            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string storagePath, CancellationToken cancellationToken = default)
        {
            var physicalPath = GetPhysicalPath(storagePath);
            return Task.FromResult(File.Exists(physicalPath));
        }
    }
}

