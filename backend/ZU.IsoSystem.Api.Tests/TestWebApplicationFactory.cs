using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Tests
{
    /// <summary>
    /// Shared test WebApplicationFactory running entirely on the native JSON Storage Engine
    /// in an isolated temporary directory per factory instance (zero PostgreSQL runtime dependency).
    /// Bootstraps clean baseline university entities from database/backups/zu_iso_db.dump
    /// plus test fixture users and Health Center baseline audits.
    /// </summary>
    public class TestWebApplicationFactory : WebApplicationFactory<Program>
    {
        public const string ApprovedTestDatabaseName = "zu_iso_test_db";
        public const string ApprovedTestUsername = "zu_iso_test_user";

        private readonly List<string> _allocatedStorageRoots = new();
        private readonly object _rootsLock = new();

        private IJsonConcurrencyManager? _sharedConcurrency;
        private IJsonIntegrityValidator? _sharedValidator;
        private IJsonRecoveryService? _sharedRecovery;
        private IJsonStore? _sharedStore;
        private IJsonTransactionManager? _sharedTransactionManager;
        private IJsonBackupService? _sharedBackup;

        public string StorageRootPath { get; private set; } = string.Empty;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");

            string instanceRoot;
            bool shareWithPrimary;

            lock (_rootsLock)
            {
                if (!string.IsNullOrEmpty(StorageRootPath) && _sharedStore != null)
                {
                    instanceRoot = StorageRootPath;
                    shareWithPrimary = true;
                }
                else
                {
                    instanceRoot = Path.GetFullPath(Path.Combine(
                        Path.GetTempPath(),
                        $"zu-iso-test-json-{Guid.NewGuid():N}"));
                    var defaultAppRoot = JsonStorageOptions.GetDefaultApplicationStorageRootPath();
                    if (string.Equals(instanceRoot, defaultAppRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            $"TEST_STORAGE_ISOLATION_VIOLATION: Test storage root '{instanceRoot}' must never match default application storage root '{defaultAppRoot}'.");
                    }
                    _allocatedStorageRoots.Add(instanceRoot);
                    if (string.IsNullOrEmpty(StorageRootPath))
                    {
                        StorageRootPath = instanceRoot;
                    }
                    shareWithPrimary = false;
                }
            }

            builder.ConfigureAppConfiguration((context, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["JsonStorage:StorageRootPath"] = instanceRoot,
                    ["JsonStorage:AllowMultiInstance"] = "false",
                    ["JsonStorage:SchemaVersion"] = JsonStorageOptions.DefaultSchemaVersion,
                    ["JsonStorage:FormatVersion"] = JsonStorageOptions.DefaultFormatVersion,
                    ["JsonStorage:AutoSeedInstitutionalCatalog"] = "true",
                    ["JsonStorage:AutoSeedTrustedScannerIdentities"] = "true",
                    ["EvidenceSettings:EvidenceRootPath"] = Path.Combine(instanceRoot, "attachments")
                });
            });

            builder.ConfigureServices(services =>
            {
                if (shareWithPrimary)
                {
                    ReplaceSingletonInstance(services, _sharedConcurrency!);
                    ReplaceSingletonInstance(services, _sharedValidator!);
                    ReplaceSingletonInstance(services, _sharedRecovery!);
                    ReplaceSingletonInstance(services, _sharedStore!);
                    ReplaceSingletonInstance(services, _sharedTransactionManager!);
                    ReplaceSingletonInstance(services, _sharedBackup!);
                }

                services.PostConfigure<JsonStorageOptions>(opts =>
                {
                    opts.StorageRootPath = instanceRoot;
                    opts.AllowMultiInstance = false;
                    opts.AutoSeedInstitutionalCatalog = true;
                    opts.AutoSeedTrustedScannerIdentities = true;
                    opts.BootstrapDumpPath = null;
                });

                services.PostConfigure<EvidenceSettings>(opts =>
                {
                    // Preserve custom test overrides (e.g. if a test explicitly configured a custom path),
                    // otherwise ensure attachments stay inside the isolated temp JSON storage root.
                    if (string.IsNullOrWhiteSpace(opts.EvidenceRootPath) ||
                        opts.EvidenceRootPath.EndsWith("storage\\evidence", StringComparison.OrdinalIgnoreCase) ||
                        opts.EvidenceRootPath.EndsWith("storage/evidence", StringComparison.OrdinalIgnoreCase))
                    {
                        opts.EvidenceRootPath = Path.Combine(instanceRoot, "attachments");
                    }
                });
            });
        }

        private static void ReplaceSingletonInstance<TService>(IServiceCollection services, TService instance)
            where TService : class
        {
            var existing = services.Where(d => d.ServiceType == typeof(TService)).ToList();
            foreach (var d in existing) services.Remove(d);
            services.AddSingleton(instance);
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            var host = base.CreateHost(builder);

            using (var scope = host.Services.CreateScope())
            {
                var sp = scope.ServiceProvider;
                var jsonOpts = sp.GetRequiredService<IOptions<JsonStorageOptions>>().Value;
                var effectiveRoot = Path.GetFullPath(jsonOpts.StorageRootPath);
                var defaultAppRoot = JsonStorageOptions.GetDefaultApplicationStorageRootPath();
                if (string.IsNullOrWhiteSpace(effectiveRoot) ||
                    string.Equals(effectiveRoot, defaultAppRoot, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"TEST_STORAGE_ISOLATION_VIOLATION: Effective test storage root '{effectiveRoot}' cannot target default application root '{defaultAppRoot}'.");
                }

                var store = sp.GetRequiredService<IJsonStore>();
                store.EnsureInitializedAsync().GetAwaiter().GetResult();

                var db = sp.GetRequiredService<IsoDbContext>();
                var hostEnv = sp.GetRequiredService<IHostEnvironment>();
                if (store.CommittedState.Users.Count == 0)
                {
                    NativeJsonBaselineTestFixture.EnsureSeeded(db);
                    ZU.IsoSystem.Api.Services.Security.SyntheticV2TestUsers
                        .SeedIntoIsolatedEnvironmentAsync(db, hostEnv, NativeJsonBaselineTestFixture.DefaultTestPasswordHash)
                        .GetAwaiter()
                        .GetResult();
                }

                EnsureTestFixturesAndBaselineAudits(db);

                lock (_rootsLock)
                {
                    _sharedConcurrency ??= sp.GetRequiredService<IJsonConcurrencyManager>();
                    _sharedValidator ??= sp.GetRequiredService<IJsonIntegrityValidator>();
                    _sharedRecovery ??= sp.GetRequiredService<IJsonRecoveryService>();
                    _sharedStore ??= store;
                    _sharedTransactionManager ??= sp.GetRequiredService<IJsonTransactionManager>();
                    _sharedBackup ??= sp.GetRequiredService<IJsonBackupService>();
                }
            }

            return host;
        }

        private static void EnsureTestFixturesAndBaselineAudits(IsoDbContext db)
        {
            var qmUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            var healthUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
            var itUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
            var iso9001StdId = Guid.Parse("99999999-9999-9999-9999-999999999999");
            var leadAuditorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            var dualRoleUserId = Guid.Parse("e2222222-2222-2222-2222-222222222222");

            var changed = false;

            var presidencyUnit = db.OrganizationalUnits.FirstOrDefault(u =>
                u.Id == Guid.Parse("11111111-1111-1111-1111-111111111111") || u.Code == "PRESIDENCY");
            if (presidencyUnit != null)
            {
                var existingCodes = db.OrganizationalUnits.Select(u => u.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var v2Unit in ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.CreateAllMissingV2Units(presidencyUnit.Id, DateTime.UtcNow))
                {
                    if (!existingCodes.Contains(v2Unit.Code))
                    {
                        db.OrganizationalUnits.Add(v2Unit);
                        changed = true;
                    }
                }
            }

            // Ensure baseline dual-role user fixture (Lead Auditor + IT Quality Officer) exists
            if (db.Users.Find(dualRoleUserId) == null)
            {
                var seedPasswordHash = db.Users.Find(qmUserId)?.PasswordHash
                    ?? "AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew==";

                db.Users.Add(new User
                {
                    Id = dualRoleUserId,
                    Username = "auditor.dual.test",
                    Email = "dual.test@zu.edu.jo",
                    EmployeeNumber = "4999",
                    FullNameAr = "مدقق مزدوج الصلاحيات للتجربة",
                    FullNameEn = "Dual Role Test Auditor",
                    PasswordHash = seedPasswordHash,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });

                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.Parse("cfe44684-9f19-417f-873e-f10afeac5d88"),
                    UserId = dualRoleUserId,
                    RoleName = "ROLE_LEAD_AUDITOR",
                    OrganizationalUnitId = null,
                    AssignedAtUtc = DateTime.UtcNow,
                    AssignedByUserId = qmUserId
                });

                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.Parse("ab187c55-bd7a-42fc-862d-eb0151bcc32f"),
                    UserId = dualRoleUserId,
                    RoleName = "ROLE_QUALITY_OFFICER",
                    OrganizationalUnitId = itUnitId,
                    AssignedAtUtc = DateTime.UtcNow,
                    AssignedByUserId = qmUserId
                });
                changed = true;
            }

            // Ensure Health Center baseline test audits exist
            var auditsToSeed = new (Guid Id, string Status, Guid? LeadId)[]
            {
                (Guid.Parse("66666666-aaaa-bbbb-cccc-000000000001"), "EvidenceCollection", leadAuditorId),
                (Guid.Parse("66666666-aaaa-bbbb-cccc-000000000002"), "Ready", leadAuditorId),
                (Guid.Parse("66666666-aaaa-bbbb-cccc-000000000003"), "Draft", null),
                (Guid.Parse("66666666-aaaa-bbbb-cccc-000000000004"), "EvidenceCollection", leadAuditorId),
                (Guid.Parse("66666666-aaaa-bbbb-cccc-000000000005"), "EvidenceCollection", leadAuditorId),
                (Guid.Parse("66666666-aaaa-bbbb-cccc-000000000006"), "EvidenceCollection", leadAuditorId),
            };

            var pendingTransitions = new List<(Audit audit, string initialStatus, string targetStatus)>();
            foreach (var (id, status, leadId) in auditsToSeed)
            {
                if (db.Audits.Find(id) == null)
                {
                    var initialStatus = (status == "Draft" || status == "Ready")
                        ? status
                        : (leadId.HasValue ? "Ready" : "Draft");

                    var audit = new Audit
                    {
                        Id = id,
                        OrganizationalUnitId = healthUnitId,
                        IsoStandardId = iso9001StdId,
                        CurrentStatus = initialStatus,
                        StartDate = DateTime.UtcNow.AddDays(7),
                        EndDate = DateTime.UtcNow.AddDays(14),
                        LeadAuditorUserId = leadId,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    db.Audits.Add(audit);

                    db.WorkflowTransitions.Add(new WorkflowTransition
                    {
                        Id = Guid.NewGuid(),
                        AuditId = id,
                        FromStatus = "None",
                        ToStatus = initialStatus,
                        TriggeredByUserId = qmUserId,
                        TransitionedAtUtc = DateTime.UtcNow,
                        Reason = "تهيئة بيانات التدقيق التشغيلي لمركز صحي الجامعة لأغراض الاختبار",
                        IdempotencyKey = $"SEED_{id:N}"
                    });

                    if (!string.Equals(status, initialStatus, StringComparison.Ordinal))
                    {
                        pendingTransitions.Add((audit, initialStatus, status));
                    }
                    changed = true;
                }
            }

            if (changed)
            {
                db.SaveChanges();
                if (pendingTransitions.Count > 0)
                {
                    foreach (var (audit, initialStatus, targetStatus) in pendingTransitions)
                    {
                        audit.CurrentStatus = targetStatus;
                        db.WorkflowTransitions.Add(new WorkflowTransition
                        {
                            Id = Guid.NewGuid(),
                            AuditId = audit.Id,
                            FromStatus = initialStatus,
                            ToStatus = targetStatus,
                            TriggeredByUserId = qmUserId,
                            TransitionedAtUtc = DateTime.UtcNow,
                            Reason = "تهيئة الحالة التشغيلية لبيانات الاختبار",
                            IdempotencyKey = $"SEED_STEP2_{audit.Id:N}"
                        });
                    }
                    db.SaveChanges();
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                List<string> rootsCopy;
                lock (_rootsLock)
                {
                    rootsCopy = _allocatedStorageRoots.ToList();
                }

                foreach (var root in rootsCopy)
                {
                    try
                    {
                        if (Directory.Exists(root))
                        {
                            Directory.Delete(root, recursive: true);
                        }
                    }
                    catch
                    {
                        // Ignore best-effort temp cleanup errors
                    }
                }
            }
        }
    }
}
