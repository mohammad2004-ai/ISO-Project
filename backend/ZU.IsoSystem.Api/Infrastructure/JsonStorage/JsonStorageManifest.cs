using System;
using System.Collections.Generic;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonStorageManifest
    {
        public string FormatVersion { get; set; } = JsonStorageOptions.DefaultFormatVersion;
        public string SchemaVersion { get; set; } = JsonStorageOptions.DefaultSchemaVersion;
        public string ApplicationStorageVersion { get; set; } = "ZU-ISO-V1-JSON-1.0";
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime LastUpdatedAtUtc { get; set; } = DateTime.UtcNow;
        public string IntegrityVerificationStatus { get; set; } = "Verified";
        public DateTime? LastIntegrityVerifiedAtUtc { get; set; }
        public MigrationSummaryInfo? LastSuccessfulMigration { get; set; }
        public BackupSummaryInfo? LastBackup { get; set; }
        public Dictionary<string, CollectionManifestEntry> CollectionInventory { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class CollectionManifestEntry
    {
        public string CollectionName { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string SchemaVersion { get; set; } = JsonStorageOptions.DefaultSchemaVersion;
        public int RecordCount { get; set; }
        public string Sha256 { get; set; } = string.Empty;
        public DateTime LastUpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public sealed class MigrationSummaryInfo
    {
        public string MigrationId { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public string SourceIdentifier { get; set; } = string.Empty;
        public DateTime CompletedAtUtc { get; set; }
        public int SourceTablesPresent { get; set; }
        public int TotalTargetCollections { get; set; }
        public int TotalRecordsMigrated { get; set; }
    }

    public sealed class BackupSummaryInfo
    {
        public string BackupId { get; set; } = string.Empty;
        public string BackupPath { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public int CollectionsCount { get; set; }
        public int TotalRecords { get; set; }
    }
}

