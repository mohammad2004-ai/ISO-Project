using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace ZU.IsoSystem.Api.Services.Validation
{
    public class FileValidationResult
    {
        public bool IsValid { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string DetectedMimeType { get; set; } = string.Empty;
        public string Sha256Hash { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public string SanitizedFileName { get; set; } = string.Empty;
    }

    public interface IFileValidator
    {
        Task<FileValidationResult> ValidateFileAsync(IFormFile file, CancellationToken cancellationToken = default);
    }
}

