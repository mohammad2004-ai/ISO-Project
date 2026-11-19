namespace ZU.IsoSystem.Api.Models.Configuration
{
    /// <summary>
    /// Configuration settings for evidence file storage and security validation.
    /// Default values represent project engineering defaults (15 MB per file, 250 MB cumulative per audit)
    /// pending formal university institutional policy approval.
    /// </summary>
    public class EvidenceSettings
    {
        public string EvidenceRootPath { get; set; } = "storage/evidence";
        public long MaxFileSizeBytes { get; set; } = 15 * 1024 * 1024; // 15 MB
        public long MaxAuditCumulativeSizeBytes { get; set; } = 250 * 1024 * 1024; // 250 MB
        public int MaxDecompressedSizeBytes { get; set; } = 50 * 1024 * 1024; // 50 MB safety limit for OpenXML decompression
        public int MaxZipEntriesCount { get; set; } = 500; // Anti-zip-bomb entries threshold
    }
}

