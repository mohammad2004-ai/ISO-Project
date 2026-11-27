using System;
using System.IO;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonStorageOptions
    {
        public const string SectionName = "JsonStorage";
        public const string DefaultFormatVersion = "ZU-ISO-JSON-V1";
        public const string DefaultSchemaVersion = "1.0.0";

        /// <summary>
        /// Absolute or external directory root for ZU-ISO JSON storage.
        /// Must remain outside the Git source repository by default.
        /// </summary>
        public string StorageRootPath { get; set; } = string.Empty;

        /// <summary>
        /// Single-process storage cannot safely guarantee distributed locking across multiple server instances
        /// unless an explicit distributed coordinator is used. Setting this to true fails fast on startup.
        /// </summary>
        public bool AllowMultiInstance { get; set; }

        /// <summary>
        /// Expected manifest schema version. Mismatches fail safely on startup.
        /// </summary>
        public string SchemaVersion { get; set; } = DefaultSchemaVersion;

        /// <summary>
        /// Expected storage format identifier.
        /// </summary>
        public string FormatVersion { get; set; } = DefaultFormatVersion;

        /// <summary>
        /// Automatically seeds official institutional checklist catalog (13 domains, 31 questions, 36 items, 90 links, 7 records)
        /// and active cycle config when empty.
        /// </summary>
        public bool AutoSeedInstitutionalCatalog { get; set; } = true;

        /// <summary>
        /// Automatically seeds default trusted scanner identity binding ('zu-clamav-daemon' / 'ClamAV') if empty.
        /// </summary>
        public bool AutoSeedTrustedScannerIdentities { get; set; } = true;

        /// <summary>
        /// Optional path to a verified PostgreSQL dump (e.g. zu_iso_db.dump) used to bootstrap an uninitialized storage root.
        /// </summary>
        public string? BootstrapDumpPath { get; set; }

        /// <summary>
        /// Test/fault-injection hook: forces disk write failure during commit to test fail-safe rollback.
        /// </summary>
        public bool SimulateDiskWriteFailure { get; set; }

        /// <summary>
        /// Test/fault-injection hook: simulates process crash/failure after journal preparation before commit completion.
        /// </summary>
        public bool SimulateCrashBeforeCommitCompletion { get; set; }

        private string? _cachedAutoTestRootPath;

        /// <summary>
        /// Test/fault-injection hook: makes readiness check report unavailable.
        /// </summary>
        public bool SimulateStorageUnavailable { get; set; }

        public string ResolveEffectiveRootPath(string? contentRootPath = null)
        {
            var envRoot = Environment.GetEnvironmentVariable("ZU_JSON_STORAGE_ROOT");
            var configured = !string.IsNullOrWhiteSpace(envRoot)
                ? envRoot.Trim()
                : StorageRootPath?.Trim();

            if (!string.IsNullOrWhiteSpace(configured))
            {
                if (Path.IsPathRooted(configured))
                {
                    return Path.GetFullPath(configured);
                }

                // Place relative paths in sibling external App_Data rather than inside source repository
                var baseDir = !string.IsNullOrWhiteSpace(contentRootPath)
                    ? Directory.GetParent(Path.GetFullPath(contentRootPath))?.FullName ?? Path.GetTempPath()
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                return Path.GetFullPath(Path.Combine(baseDir, configured));
            }

            // Inside xUnit test host without an explicit root, isolate each Options instance so parallel factories never contend on storage.lock.
            if (IsRunningUnderTestRunner())
            {
                return _cachedAutoTestRootPath ??= Path.Combine(
                    Path.GetTempPath(),
                    $"zu-iso-json-test-{Guid.NewGuid():N}");
            }

            return GetDefaultApplicationStorageRootPath();
        }

        public static string GetDefaultApplicationStorageRootPath()
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Path.GetTempPath();
            }

            return Path.GetFullPath(Path.Combine(localAppData, "ZU-ISO-JSON"));
        }

        internal static bool IsRunningUnderTestRunner()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var name = asm.GetName().Name;
                if (name != null &&
                    (name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("testhost", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

