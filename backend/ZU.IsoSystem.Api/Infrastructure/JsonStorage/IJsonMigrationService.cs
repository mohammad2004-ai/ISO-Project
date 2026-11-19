using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class TableMigrationAuditEntry
    {
        public string TableName { get; set; } = string.Empty;
        public string JsonFileName { get; set; } = string.Empty;
        public bool PresentInSource { get; set; }
        public int SourceRowCount { get; set; }
        public int TargetRowCount { get; set; }
        public bool PrimaryKeySetMatched { get; set; }
        public bool SampledRowsVerified { get; set; }
        public string TargetRecordsSha256 { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
    }

    public sealed class MigrationVerificationReport
    {
        public string MigrationId { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public string SourceIdentifier { get; set; } = string.Empty;
        public string TargetStorageRoot { get; set; } = string.Empty;
        public DateTime StartedAtUtc { get; set; }
        public DateTime CompletedAtUtc { get; set; }
        public bool SkippedBecauseTargetNonEmpty { get; set; }
        public bool Success { get; set; }
        public int SourceTablesPresentCount { get; set; }
        public int TotalTargetCollectionsCount { get; set; }
        public int TotalSourceRows { get; set; }
        public int TotalTargetRowsMigrated { get; set; }
        public int TotalSeededCatalogRows { get; set; }
        public int TotalAttachmentPathsChecked { get; set; }
        public List<string> MissingAttachmentPaths { get; set; } = new();
        public List<string> IntegrityErrors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<TableMigrationAuditEntry> Tables { get; set; } = new();
    }

    public interface IJsonMigrationService
    {
        Task<MigrationVerificationReport> MigrateFromDumpFileAsync(
            string dumpFilePath,
            bool preserveExistingDataIfNonEmpty = false,
            CancellationToken cancellationToken = default);

        Task<MigrationVerificationReport> MigrateFromLivePostgreSqlAsync(
            string connectionString,
            bool preserveExistingDataIfNonEmpty = false,
            CancellationToken cancellationToken = default);

        Task<MigrationVerificationReport> ValidateCurrentStorageAsync(
            CancellationToken cancellationToken = default);
    }
}

