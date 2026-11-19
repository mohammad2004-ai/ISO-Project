using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    /// <summary>
    /// V14.1 Scanner &amp; Privilege Integration Tests running against the native JSON Storage Engine
    /// and <see cref="JsonAuthoritativeSecurityScanGateway"/> (zero PostgreSQL runtime dependency).
    /// </summary>
    [Collection("DatabaseIntegrationTests")]
    public class V14_1_ScannerPostgreSqlIntegrationTests
    {
        private static readonly Guid QualityManagerUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid OpenHealthCenterAuditId = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000001");

        [Fact]
        public async Task PostgreSql_FunctionSignatureAndMandatoryTimestamps_MatchContractAndSupportedVersion()
        {
            using var factory = new TestWebApplicationFactory();
            using var _client = factory.CreateClient();

            using var scope = factory.Services.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IJsonStore>();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var gateway = scope.ServiceProvider.GetRequiredService<IAuthoritativeSecurityScanGateway>();

            await store.EnsureInitializedAsync();
            Assert.Equal(JsonStorageOptions.DefaultSchemaVersion, store.Manifest.SchemaVersion);

            var clamAv = await db.TrustedSecurityScannerIdentities
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.ScannerIdentity == "zu-clamav-daemon");
            Assert.NotNull(clamAv);
            Assert.True(clamAv!.IsActive);
            Assert.Equal("ClamAV", clamAv.ApprovedScannerName);
            Assert.Equal("zu_iso_scanner_service", clamAv.BoundDbRole);

            var validSha = new string('a', 64);
            // Default/missing ScannerReportedAtUtc & ResultReceivedAtUtc MUST be rejected (no DB clock fabrication)
            var badTsEx1 = await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                    Guid.NewGuid(),
                    FileSecurityScanStatuses.Passed,
                    "zu-clamav-daemon",
                    "ClamAV",
                    "1.4.2",
                    "27450",
                    validSha,
                    $"V141-DEFAULT-TS1-{Guid.NewGuid():N}",
                    default,
                    DateTime.UtcNow,
                    null)));
            Assert.Equal(EvidenceErrorCodes.ScannerProvenanceInvalid, badTsEx1.ErrorCode);

            var badTsEx2 = await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                    Guid.NewGuid(),
                    FileSecurityScanStatuses.Passed,
                    "zu-clamav-daemon",
                    "ClamAV",
                    "1.4.2",
                    "27450",
                    validSha,
                    $"V141-DEFAULT-TS2-{Guid.NewGuid():N}",
                    DateTime.UtcNow.AddMinutes(-1),
                    default,
                    null)));
            Assert.Equal(EvidenceErrorCodes.ScannerProvenanceInvalid, badTsEx2.ErrorCode);
        }

        [Fact]
        public async Task PostgreSql_OrdinaryApplicationRole_IsDeniedDirectScanPathsAndInvalidPendingScanLifecycles()
        {
            using var factory = new TestWebApplicationFactory();
            using var _client = factory.CreateClient();

            var docId = Guid.NewGuid();
            var versionId = Guid.NewGuid();
            var sha = new string('1', 64);

            // Seed a PendingScan EvidenceDocument + EvidenceVersion
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.EvidenceDocuments.Add(new EvidenceDocument
                {
                    Id = docId,
                    OrganizationalUnitId = HealthCenterUnitId,
                    DocumentCode = $"V141-DOC-{docId:N}".Substring(0, 18),
                    Title = "V14.1 Security Test Doc",
                    Category = "Quality",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.EvidenceVersions.Add(new EvidenceVersion
                {
                    Id = versionId,
                    EvidenceDocumentId = docId,
                    AuditId = OpenHealthCenterAuditId,
                    VersionNumber = 1,
                    Sha256Hash = sha,
                    StoragePath = $"/tmp/v14_1_{versionId:N}.pdf",
                    FileSizeBytes = 128,
                    MimeType = "application/pdf",
                    UploadedByUserId = QualityManagerUserId,
                    RevisionReason = "Seed for negative scan path checks",
                    FileSecurityScanStatus = FileSecurityScanStatuses.PendingScan,
                    LifecycleStatus = "Active",
                    TechnicalValidationStatus = "PendingValidation",
                    UploadedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            // 1. Spoofed or untrusted scanner identity MUST fail closed with ScannerIdentityUntrusted
            using (var scope = factory.Services.CreateScope())
            {
                var gateway = scope.ServiceProvider.GetRequiredService<IAuthoritativeSecurityScanGateway>();
                var untrustedEx = await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() =>
                    gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                        versionId,
                        FileSecurityScanStatuses.Passed,
                        "spoofed-scanner",
                        "ClamAV",
                        "1.0",
                        null,
                        sha,
                        $"CORR-SPOOF-{Guid.NewGuid():N}",
                        DateTime.UtcNow.AddSeconds(-2),
                        DateTime.UtcNow,
                        null)));
                Assert.Equal(EvidenceErrorCodes.ScannerIdentityUntrusted, untrustedEx.ErrorCode);
            }

            // 2. Direct update on EvidenceVersion.FileSecurityScanStatus without authoritative event fails (42501)
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var ver = await db.EvidenceVersions.FirstAsync(v => v.Id == versionId);
                ver.FileSecurityScanStatus = FileSecurityScanStatuses.Passed;
                ver.ScanReportCorrelationId = $"DIRECT-BYPASS-{Guid.NewGuid():N}";
                db.EvidenceVersions.Update(ver);

                var directEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("42501", directEx.SqlState);
            }

            // 3. Direct update/delete on append-only EvidenceSecurityScanEvents fails (23514)
            using (var scope = factory.Services.CreateScope())
            {
                var gateway = scope.ServiceProvider.GetRequiredService<IAuthoritativeSecurityScanGateway>();
                await gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                    versionId,
                    FileSecurityScanStatuses.Passed,
                    "zu-clamav-daemon",
                    "ClamAV",
                    "1.4.2",
                    "27450",
                    sha,
                    $"V141-IMMUT-{Guid.NewGuid():N}",
                    DateTime.UtcNow.AddSeconds(-3),
                    DateTime.UtcNow,
                    null));
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var ev = await db.EvidenceSecurityScanEvents.FirstAsync(e => e.EvidenceVersionId == versionId);
                ev.ScannerNotes = "tampered note";
                db.EvidenceSecurityScanEvents.Update(ev);
                var ledgerEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ledgerEx.SqlState);
            }

            // 4. Inserting a PendingScan version with Revoked/Superseded initial lifecycle MUST fail
            var nextVerNum = 2;
            foreach (var invalidLifecycle in new[] { "Revoked", "Superseded" })
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.EvidenceVersions.Add(new EvidenceVersion
                {
                    Id = Guid.NewGuid(),
                    EvidenceDocumentId = docId,
                    AuditId = OpenHealthCenterAuditId,
                    VersionNumber = nextVerNum++,
                    Sha256Hash = sha,
                    StoragePath = "/tmp/test-invalid-lifecycle.pdf",
                    FileSizeBytes = 128,
                    MimeType = "application/pdf",
                    UploadedByUserId = QualityManagerUserId,
                    RevisionReason = "Test invalid initial lifecycle",
                    FileSecurityScanStatus = FileSecurityScanStatuses.PendingScan,
                    LifecycleStatus = invalidLifecycle,
                    UploadedAtUtc = DateTime.UtcNow
                });
                var constraintEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("EVIDENCE_INVALID_INITIAL_LIFECYCLE", constraintEx.ErrorCode);
            }
        }

        [Fact]
        public async Task PostgreSql_DedicatedScannerRole_ExecutesTransactionallyUpdatesVersionAndAppendsOrderedEvents()
        {
            using var factory = new TestWebApplicationFactory();
            using var _client = factory.CreateClient();

            var docId = Guid.NewGuid();
            var versionId = Guid.NewGuid();
            var mappingId = Guid.NewGuid();
            var fileSha = new string('a', 64);
            var wrongSha = new string('b', 64);

            Guid reqId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                reqId = (await db.IsoRequirements.AsNoTracking().FirstAsync()).Id;

                db.EvidenceDocuments.Add(new EvidenceDocument
                {
                    Id = docId,
                    OrganizationalUnitId = HealthCenterUnitId,
                    DocumentCode = $"V141-TX-{docId:N}".Substring(0, 18),
                    Title = "V14.1 Transactional Scan Doc",
                    Category = "Quality",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });

                db.EvidenceVersions.Add(new EvidenceVersion
                {
                    Id = versionId,
                    EvidenceDocumentId = docId,
                    AuditId = OpenHealthCenterAuditId,
                    VersionNumber = 1,
                    Sha256Hash = fileSha,
                    StoragePath = $"/tmp/v14_1_it_{versionId:N}.pdf",
                    FileSizeBytes = 1024,
                    MimeType = "application/pdf",
                    UploadedByUserId = QualityManagerUserId,
                    RevisionReason = "V14.1 JSON isolated transactional integration test",
                    FileSecurityScanStatus = FileSecurityScanStatuses.PendingScan,
                    LifecycleStatus = "Active",
                    TechnicalValidationStatus = "PendingValidation",
                    UploadedAtUtc = DateTime.UtcNow
                });

                db.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping
                {
                    Id = mappingId,
                    AuditId = OpenHealthCenterAuditId,
                    IsoRequirementId = reqId,
                    EvidenceVersionId = versionId,
                    SufficiencyStatus = "NotEvaluated",
                    MappingOperationalStatus = MappingOperationalStatuses.PendingScan,
                    IsActive = false
                });

                await db.SaveChangesAsync();
            }

            var scannerReportedAt = DateTime.UtcNow.AddMinutes(-10);
            var appReceivedAt = DateTime.UtcNow;

            using var testScope = factory.Services.CreateScope();
            var gateway = testScope.ServiceProvider.GetRequiredService<IAuthoritativeSecurityScanGateway>();
            var verifyDb = testScope.ServiceProvider.GetRequiredService<IsoDbContext>();

            // 1. Default ResultReceivedAtUtc MUST be rejected
            var nullTsEx = await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                    versionId,
                    FileSecurityScanStatuses.Passed,
                    "zu-clamav-daemon",
                    "ClamAV",
                    "1.4.2",
                    "27450",
                    fileSha,
                    $"IT-NULL-RCV-{versionId:N}",
                    scannerReportedAt,
                    default,
                    null)));
            Assert.Equal(EvidenceErrorCodes.ScannerProvenanceInvalid, nullTsEx.ErrorCode);

            // 2. Hash mismatch MUST roll back completely without modifying version or writing scan event
            var badEx = await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                    versionId,
                    FileSecurityScanStatuses.Passed,
                    "zu-clamav-daemon",
                    "ClamAV",
                    "1.4.2",
                    "27450",
                    wrongSha,
                    $"IT-BAD-{versionId:N}",
                    scannerReportedAt,
                    appReceivedAt,
                    null)));
            Assert.Equal(EvidenceErrorCodes.ScannerHashMismatch, badEx.ErrorCode);

            Assert.Equal(0, await verifyDb.EvidenceSecurityScanEvents.CountAsync(e => e.EvidenceVersionId == versionId));

            // 3. Authoritative Passed scan commits, promotes mapping, records distinct timestamps
            var corrPass = $"IT-PASS-{versionId:N}";
            var passRes = await gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                versionId,
                FileSecurityScanStatuses.Passed,
                "zu-clamav-daemon",
                "ClamAV",
                "1.4.2",
                "27450",
                fileSha,
                corrPass,
                scannerReportedAt,
                appReceivedAt,
                "Integration test clean"));

            Assert.Equal(FileSecurityScanStatuses.Passed, passRes.ResultingScanStatus);
            Assert.Equal("Active", passRes.ResultingLifecycleStatus);
            Assert.Equal(1, passRes.PromotedMappingCount);
            Assert.Equal(scannerReportedAt, passRes.ScannerReportedAtUtc);
            Assert.Equal(appReceivedAt, passRes.ResultReceivedAtUtc);
            Assert.True(passRes.EventIngestedAtUtc >= appReceivedAt.AddSeconds(-5));

            // 4. Subsequent Quarantined scan auto-revokes version & mapping and becomes latest by ingestion order
            var corrQuar = $"IT-QUAR-{versionId:N}";
            var quarRes = await gateway.ExecuteAuthoritativeSecurityScanAsync(new AuthoritativeSecurityScanCommand(
                versionId,
                FileSecurityScanStatuses.Quarantined,
                "zu-clamav-daemon",
                "ClamAV",
                "1.4.2",
                "27451",
                fileSha,
                corrQuar,
                scannerReportedAt.AddMinutes(-20),
                appReceivedAt.AddSeconds(2),
                "Re-scan quarantine"));
            Assert.Equal(FileSecurityScanStatuses.Quarantined, quarRes.ResultingScanStatus);
            Assert.Equal("Revoked", quarRes.ResultingLifecycleStatus);
            Assert.Equal(1, quarRes.RevokedMappingCount);

            var latestEvent = await verifyDb.EvidenceSecurityScanEvents
                .AsNoTracking()
                .Where(e => e.EvidenceVersionId == versionId)
                .OrderByDescending(e => e.CreatedAtUtc)
                .ThenByDescending(e => e.Id)
                .FirstOrDefaultAsync();
            Assert.NotNull(latestEvent);
            Assert.Equal(corrQuar, latestEvent!.ScanReportCorrelationId);
            Assert.Equal(FileSecurityScanStatuses.Quarantined, latestEvent.ScanResult);
        }
    }
}
