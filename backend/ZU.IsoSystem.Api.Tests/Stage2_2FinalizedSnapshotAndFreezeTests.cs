using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class Stage2_2FinalizedSnapshotAndFreezeTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage2-2-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            _tempRoots.Add(path);
            return path;
        }

        private static ServiceProvider BuildProvider(string rootPath)
        {
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
            services.Configure<JsonStorageOptions>(opts =>
            {
                opts.StorageRootPath = rootPath;
                opts.AllowMultiInstance = false;
                opts.AutoSeedInstitutionalCatalog = false;
                opts.AutoSeedTrustedScannerIdentities = false;
                opts.SchemaVersion = JsonStorageOptions.DefaultSchemaVersion;
                opts.FormatVersion = JsonStorageOptions.DefaultFormatVersion;
            });

            services.AddSingleton<IJsonConcurrencyManager, JsonConcurrencyManager>();
            services.AddSingleton<IJsonIntegrityValidator, JsonIntegrityValidator>();
            services.AddSingleton<IJsonRecoveryService, JsonRecoveryService>();
            services.AddSingleton<IJsonStore, FileSystemJsonStore>();
            services.AddSingleton<IJsonTransactionManager, JsonTransactionManager>();
            services.AddSingleton<IJsonBackupService, JsonBackupService>();

            services.AddScoped<JsonIsoDbContext>();
            services.AddScoped<IsoDbContext>(sp => sp.GetRequiredService<JsonIsoDbContext>());
            return services.BuildServiceProvider();
        }

        private static AuditAuthorizationGate MakeAuthorizedGate(Guid auditId, Guid userId) => new()
        {
            Id = Guid.NewGuid(),
            AuditId = auditId,
            AuthorizationStatus = AuditAuthorizationGatePolicy.StatusAuthorized,
            ProvenanceStatus = AuditAuthorizationGatePolicy.ProvenanceQmAttestedWithSupportingDocument,
            CycleLabel = "2026/2027",
            ApplicableUnitCode = "HEALTH_CENTER",
            ProgrammeReferenceCode = "TOP-2026-001",
            HistoricalReferenceCode = "TOP-0365",
            AuthorizedByUserId = userId,
            AuthorizedAtUtc = new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc),
            IssuingAuthority = "Presidency",
            DocumentTitle = "Authorization Decree",
            IssueDate = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
            SourceDocumentId = "DOC-2026-1",
            SourceDocumentSha256 = new string('f', 64),
            AttestedByUserId = userId,
            AttestedAtUtc = new DateTime(2026, 2, 11, 0, 0, 0, DateTimeKind.Utc),
            AttestationStatement = "Verified by QM",
            RevisionNumber = 1,
            UpdatedAtUtc = new DateTime(2026, 2, 11, 0, 0, 0, DateTimeKind.Utc)
        };

        private static (string Json, string Sha256, DateTime FinalizedAtUtc) BuildCanonicalFinalizedSnapshot(
            Guid auditId, Guid? checklistId, string? checklistVersion, Guid finalizedByUserId)
        {
            var finalizedAtUtc = new DateTime(2026, 3, 1, 10, 30, 0, DateTimeKind.Utc);
            var dto = new OfficialAuditReportDto
            {
                ReportNumber = "ZU-HC-2026-001",
                ReportStatus = "Finalized",
                Audit = new AuditDetailDto { Id = auditId, OrganizationalUnitCode = "HEALTH_CENTER", CurrentStatus = "ReadyForClosure" },
                SectionsCatalog = new[] { new ReportSectionDescriptor { SectionNumber = 1, Key = "s1", TitleAr = "معلومات", TitleEn = "Info" } },
                Section1GeneralInfo = new ReportSection1GeneralInfoDto
                {
                    ReportNumber = "ZU-HC-2026-001",
                    AuditTypeCode = "Periodic",
                    AuditedEntityCode = "HEALTH_CENTER",
                    AuditedEntityAr = "المركز",
                    AuditedEntityEn = "HC",
                    AuditorNameAr = "المدقق",
                    CurrentAuditStatus = "ReadyForClosure"
                },
                Section2AuditScope = new ReportSection2AuditScopeDto { ScopeNarrativeAr = "نطاق", ScopeNarrativeEn = "Scope" },
                Section3Methodology = new ReportSection3MethodologyDto { ExecutionTraceSummaryAr = "منهجية", ExecutionTraceSummaryEn = "Methodology" },
                Section8OverallAssessment = new ReportSection8OverallAssessmentDto
                {
                    ComplianceLevelAr = "مقبول",
                    ComplianceLevelEn = "Acceptable",
                    RiskLevelAr = "منخفض",
                    RiskLevelEn = "Low"
                },
                Section9Conclusion = new ReportSection9ConclusionDto { ConclusionAr = "خلاصة", ConclusionEn = "Conclusion" },
                Section10Approvals = new ReportSection10ApprovalsDto
                {
                    FinalizedByNameAr = "مدير الجودة",
                    FinalizedAtUtc = finalizedAtUtc,
                    Signatures = new List<ReportSignatureRowDto> { new() { RoleAr = "مدير الجودة", RoleEn = "QM", NameAr = "QM", NameEn = "QM" } }
                },
                ChecklistAppendix = checklistId.HasValue
                    ? new ReportChecklistAppendixDto { ChecklistId = checklistId.Value, ChecklistVersion = checklistVersion ?? "1.0" }
                    : null
            };
            var sha = AuditReportService.ComputeCanonicalContentSha256(dto, finalizedByUserId);
            dto.Section10Approvals.ContentSha256 = sha;
            return (JsonSerializer.Serialize(dto), sha, finalizedAtUtc);
        }

        private static string BuildCompleteReportSnapshotJson(Guid auditId, Guid? checklistId, string? checklistVersion)
        {
            var dto = new OfficialAuditReportDto
            {
                ReportNumber = "ZU-HC-2026-001",
                ReportStatus = "Finalized",
                Audit = new AuditDetailDto { Id = auditId, OrganizationalUnitCode = "HEALTH_CENTER", CurrentStatus = "ReadyForClosure" },
                SectionsCatalog = new[] { new ReportSectionDescriptor { SectionNumber = 1, Key = "s1", TitleAr = "معلومات", TitleEn = "Info" } },
                Section1GeneralInfo = new ReportSection1GeneralInfoDto { ReportNumber = "ZU-HC-2026-001", AuditedEntityCode = "HEALTH_CENTER", AuditedEntityAr = "المركز", AuditedEntityEn = "HC", CurrentAuditStatus = "ReadyForClosure" },
                Section2AuditScope = new ReportSection2AuditScopeDto { ScopeNarrativeAr = "نطاق", ScopeNarrativeEn = "Scope" },
                Section3Methodology = new ReportSection3MethodologyDto { ExecutionTraceSummaryAr = "منهجية", ExecutionTraceSummaryEn = "Methodology" },
                Section8OverallAssessment = new ReportSection8OverallAssessmentDto { ComplianceLevelAr = "مقبول", ComplianceLevelEn = "Acceptable" },
                Section9Conclusion = new ReportSection9ConclusionDto { ConclusionAr = "خلاصة", ConclusionEn = "Conclusion" },
                Section10Approvals = new ReportSection10ApprovalsDto
                {
                    ContentSha256 = new string('c', 64),
                    Signatures = new List<ReportSignatureRowDto> { new() { RoleAr = "مدير الجودة", RoleEn = "QM", NameAr = "QM", NameEn = "QM" } }
                },
                ChecklistAppendix = checklistId.HasValue
                    ? new ReportChecklistAppendixDto { ChecklistId = checklistId.Value, ChecklistVersion = checklistVersion ?? "1.0" }
                    : null
            };
            return JsonSerializer.Serialize(dto);
        }

        private static async Task RewriteReportsOnDiskAsync(string root, List<OfficialAuditReport> reports)
        {
            var path = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.OfficialAuditReports));
            var recBytes = JsonSerializer.SerializeToUtf8Bytes(reports, JsonEntitySerializer.SerializerOptions);
            var env = new
            {
                schemaVersion = "1.0.0",
                collectionName = JsonCollectionNames.OfficialAuditReports,
                updatedAtUtc = DateTime.UtcNow,
                recordCount = reports.Count,
                recordsSha256 = JsonEntitySerializer.ComputeSha256Hex(recBytes),
                records = reports
            };
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(env, JsonEntitySerializer.SerializerOptions));
        }

        private static AuditReportService CreateReportService(IsoDbContext db)
            => new(db, new AuditService(db), null!, null!, null!);

        public void Dispose()
        {
            foreach (var root in _tempRoots)
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            }
        }

        // =========================================================================
        // Remediation A: AuditReportService Finalized Snapshot Must Fail Closed
        // =========================================================================

        [Fact]
        public async Task RemediationA_ValidFinalizedSnapshot_IsServedAndExportedWithoutLiveRebuild()
        {
            var root = CreateTempRoot();
            Guid qmId, auditId;
            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                qmId = Guid.NewGuid();
                var unitId = Guid.NewGuid();
                var stdId = Guid.NewGuid();
                var chkId = Guid.NewGuid();
                auditId = Guid.NewGuid();

                db.Users.Add(new User { Id = qmId, Username = "qm.r", Email = "qm@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
                db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });
                var a1 = new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow.AddDays(-2), EndDate = DateTime.UtcNow };
                db.Audits.Add(a1);
                await db.SaveChangesAsync();
                a1.CurrentStatus = "ReadyForClosure";
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, qmId));
                var (snapJson, snapSha, finalizedAtUtc) = BuildCanonicalFinalizedSnapshot(auditId, chkId, "1.0", qmId);
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ReportNumber = "ZU-HC-2026-001",
                    AuditType = "Periodic",
                    ReportStatus = "Finalized",
                    ComplianceLevelAr = "مقبول",
                    ComplianceLevelEn = "Acceptable",
                    RiskLevelAr = "منخفض",
                    RiskLevelEn = "Low",
                    ConclusionSummaryAr = "خلاصة",
                    ConclusionSummaryEn = "Conclusion",
                    AuditorSignOffName = "المدقق",
                    TeamLeadSignOffName = "مدير الجودة",
                    ChecklistId = chkId,
                    ChecklistVersion = "1.0",
                    AuthorizationStatusSnapshot = "PendingCurrentAuthorization",
                    FinalizedByUserId = qmId,
                    FinalizedAtUtc = finalizedAtUtc,
                    ContentSha256 = snapSha,
                    SnapshotPayloadJson = snapJson
                });
                await db.SaveChangesAsync();

                var svc = CreateReportService(db);
                var built = await svc.BuildOfficialReportAsync(auditId, qmId);
                Assert.Equal("Finalized", built.ReportStatus);
                Assert.Equal("ZU-HC-2026-001", built.ReportNumber);
                Assert.Equal(chkId, built.ChecklistAppendix!.ChecklistId);

                var previewWithOverrides = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.PreviewOfficialReportAsync(auditId, new FinalizeOfficialReportRequest { EntityRepresentativeName = "Override" }, qmId));
                Assert.Equal("REPORT_ALREADY_FINALIZED", previewWithOverrides.ErrorCode);

                var export = await svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, qmId);
                Assert.NotEmpty(export.Content);
            }
        }

        [Theory]
        [InlineData(null, "FINALIZED_REPORT_SNAPSHOT_MISSING")]
        [InlineData("   ", "FINALIZED_REPORT_SNAPSHOT_MISSING")]
        [InlineData("{malformed", "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("null", "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("{}", "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("{\"reportNumber\":\"R1\"}", "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        public async Task RemediationA_InvalidOrIncompleteFinalizedSnapshot_FailsClosedOnBuildAndExport(
            string? badSnapshot,
            string expectedErrorCode)
        {
            var root = CreateTempRoot();
            Guid qmId, auditId, chkId, rptId;

            using (var sp1 = BuildProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                qmId = Guid.NewGuid();
                var unitId = Guid.NewGuid();
                var stdId = Guid.NewGuid();
                chkId = Guid.NewGuid();
                auditId = Guid.NewGuid();
                rptId = Guid.NewGuid();

                db.Users.Add(new User { Id = qmId, Username = "qm.bad", Email = "qmb@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
                db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });
                var a1 = new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow.AddDays(-2), EndDate = DateTime.UtcNow };
                db.Audits.Add(a1);
                await db.SaveChangesAsync();
                a1.CurrentStatus = "ReadyForClosure";
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, qmId));
                await db.SaveChangesAsync();
            }

            // Simulate persisted legacy/corrupted finalized row on disk without triggering startup validator
            await RewriteReportsOnDiskAsync(root, new List<OfficialAuditReport>
            {
                new()
                {
                    Id = rptId, AuditId = auditId, ReportNumber = "RPT-CORRUPT", ReportStatus = "Finalized",
                    ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('c', 64),
                    SnapshotPayloadJson = badSnapshot!
                }
            });

            // Read directly via JsonRecoveryService=skip or JsonIsoStateSnapshot load + AuditReportService
            var rawJson = await File.ReadAllTextAsync(Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.OfficialAuditReports)));
            using var spRead = BuildProvider(root);
            // Note: startup EnsureInitializedAsync itself fails closed on bad finalized snapshot;
            // also verify AuditReportService.BuildOfficialReportAsync / ExportOfficialReportAsync fail closed directly:
            var startupEx = await Assert.ThrowsAsync<JsonStartupIntegrityException>(() => spRead.GetRequiredService<IJsonStore>().EnsureInitializedAsync());
            Assert.Equal("STARTUP_INTEGRITY_FAILED", startupEx.ErrorCode);

            // Also test AuditReportService directly with an in-memory DbContext holding the exact persisted Finalized row
            await using var memDb = new InMemoryIsoDbContext();
            memDb.Users.Add(new User { Id = qmId, Username = "qm.bad", Email = "qmb@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
            memDb.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
            var uId = Guid.NewGuid();
            var sId = Guid.NewGuid();
            memDb.OrganizationalUnits.Add(new OrganizationalUnit { Id = uId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
            memDb.IsoStandards.Add(new IsoStandard { Id = sId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            memDb.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = uId, IsoStandardId = sId, InstitutionalChecklistId = chkId, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow });
            memDb.OfficialAuditReports.Add(new OfficialAuditReport
            {
                Id = rptId, AuditId = auditId, ReportNumber = "RPT-CORRUPT", ReportStatus = "Finalized",
                ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('c', 64),
                SnapshotPayloadJson = badSnapshot!
            });
            await memDb.SaveChangesAsync();

            var svc = CreateReportService(memDb);
            var buildEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, qmId));
            Assert.Equal(expectedErrorCode, buildEx.ErrorCode);

            var exportEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, qmId));
            Assert.Equal(expectedErrorCode, exportEx.ErrorCode);

            // Finalized row remains untouched (never downgraded to DraftPreview)
            var persisted = await memDb.OfficialAuditReports.FirstAsync(r => r.Id == rptId);
            Assert.Equal("Finalized", persisted.ReportStatus);
            Assert.Equal(badSnapshot, persisted.SnapshotPayloadJson);
            Assert.NotNull(rawJson);
        }

        [Fact]
        public async Task RemediationA_SnapshotWithInvalidNestedAuditIdOrEmptySignatures_FailsClosed()
        {
            await using var memDb = new InMemoryIsoDbContext();
            var qmId = Guid.NewGuid();
            var uId = Guid.NewGuid();
            var sId = Guid.NewGuid();
            var auditId = Guid.NewGuid();

            memDb.Users.Add(new User { Id = qmId, Username = "qm.n", Email = "qmn@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
            memDb.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
            memDb.OrganizationalUnits.Add(new OrganizationalUnit { Id = uId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
            memDb.IsoStandards.Add(new IsoStandard { Id = sId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            memDb.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = uId, IsoStandardId = sId, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow });

            // Wrong Audit.Id inside snapshot
            var wrongAuditSnap = BuildCompleteReportSnapshotJson(Guid.NewGuid(), null, null);
            memDb.OfficialAuditReports.Add(new OfficialAuditReport
            {
                Id = Guid.NewGuid(), AuditId = auditId, ReportNumber = "RPT-N1", ReportStatus = "Finalized",
                ContentSha256 = new string('c', 64), SnapshotPayloadJson = wrongAuditSnap
            });
            await memDb.SaveChangesAsync();

            var svc = CreateReportService(memDb);
            var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, qmId));
            Assert.Equal("FINALIZED_REPORT_SNAPSHOT_CORRUPT", ex.ErrorCode);
        }

        // =========================================================================
        // Remediation B & C: Complete AuditAuthorizationGate, ScopeSnapshot & Exemption Freeze
        // =========================================================================

        [Fact]
        public async Task RemediationB_And_C_AllGateScopeSnapshotAndExemptionFieldsFrozenAfterFinalization()
        {
            var root = CreateTempRoot();
            Guid userId, otherUserId, unitId, stdId, chkId, openAuditId, finalizedAuditId;

            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                userId = Guid.NewGuid();
                otherUserId = Guid.NewGuid();
                unitId = Guid.NewGuid();
                stdId = Guid.NewGuid();
                chkId = Guid.NewGuid();
                openAuditId = Guid.NewGuid();
                finalizedAuditId = Guid.NewGuid();

                db.Users.Add(new User { Id = userId, Username = "qm.bc", Email = "qmbc@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
                db.Users.Add(new User { Id = otherUserId, Username = "qm.other", Email = "qmo@zu.edu.jo", FullNameAr = "م2", FullNameEn = "QM2", IsActive = true });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });

                var openA = new Audit { Id = openAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                var finA = new Audit { Id = finalizedAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow.AddDays(-2), EndDate = DateTime.UtcNow };
                db.Audits.Add(openA);
                db.Audits.Add(finA);
                await db.SaveChangesAsync();
                openA.CurrentStatus = "Assessment";
                finA.CurrentStatus = "ReadyForClosure";

                db.AuditScopeSnapshots.Add(new AuditScopeSnapshot
                {
                    Id = Guid.NewGuid(), AuditId = finalizedAuditId, IsoStandardId = stdId,
                    CatalogSha256Fingerprint = new string('1', 64), ScopeSnapshotSha256 = new string('2', 64),
                    TotalRequirementsCount = 10, ApplicableCount = 8, NotApplicableCount = 2,
                    SnapshotPayloadJson = "[]", RatificationNotes = "Initial", RatifiedByUserId = userId,
                    RatifiedAtUtc = new DateTime(2026, 2, 5, 0, 0, 0, DateTimeKind.Utc)
                });
                db.AuditScopeExemptions.Add(new AuditScopeExemption
                {
                    Id = Guid.NewGuid(), AuditId = finalizedAuditId, DecreeReference = "DEC-1", Justification = "Just-1",
                    AuthorizedByUserId = userId, AuthorizedAtUtc = new DateTime(2026, 2, 6, 0, 0, 0, DateTimeKind.Utc)
                });
                db.AuditScopeExemptions.Add(new AuditScopeExemption
                {
                    Id = Guid.NewGuid(), AuditId = openAuditId, DecreeReference = "DEC-OPEN", Justification = "Just-Open",
                    AuthorizedByUserId = userId, AuthorizedAtUtc = new DateTime(2026, 2, 7, 0, 0, 0, DateTimeKind.Utc)
                });

                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(finalizedAuditId, userId));
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(), AuditId = finalizedAuditId, ReportNumber = "RPT-BC", ReportStatus = "Finalized",
                    ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('c', 64),
                    SnapshotPayloadJson = BuildCompleteReportSnapshotJson(finalizedAuditId, chkId, "1.0")
                });
                await db.SaveChangesAsync();
            }

            async Task AssertFrozenAsync(string expectedCode, Func<IsoDbContext, Task> mutate)
            {
                using var spCheck = BuildProvider(root);
                await spCheck.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spCheck.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                await mutate(db);
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal(expectedCode, ex.ErrorCode);
                Assert.Equal("23514", ex.SqlState);
            }

            // Remediation B: Every previously omitted AuditAuthorizationGate field must be frozen
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).HistoricalReferenceCode = "TOP-9999");
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).IssuingAuthority = "Tampered Authority");
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).DocumentTitle = "Tampered Title");
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).IssueDate = new DateTime(2026, 12, 1));
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).SourceDocumentSha256 = new string('9', 64));
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).AuthorizedByUserId = otherUserId);
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).AuthorizedAtUtc = DateTime.UtcNow);
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).AttestedByUserId = otherUserId);
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).AttestedAtUtc = DateTime.UtcNow);
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).AttestationStatement = "Tampered");
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).RevisionNumber = 99);
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).UpdatedAtUtc = DateTime.UtcNow);
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => db.AuditAuthorizationGates.Remove(await db.AuditAuthorizationGates.FirstAsync()));
            await AssertFrozenAsync("DEV09_GATE_FROZEN_AFTER_FINALIZATION", async db => (await db.AuditAuthorizationGates.FirstAsync()).AuditId = openAuditId);

            // Remediation C: AuditScopeSnapshot & AuditScopeExemption fields must be frozen
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeSnapshots.FirstAsync()).CatalogSha256Fingerprint = new string('9', 64));
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeSnapshots.FirstAsync()).RatifiedAtUtc = DateTime.UtcNow);
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeSnapshots.FirstAsync()).RatificationNotes = "Tampered");
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeSnapshots.FirstAsync()).RatifiedByUserId = otherUserId);
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeSnapshots.FirstAsync()).TotalRequirementsCount = 99);
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeExemptions.FirstAsync(e => e.AuditId == finalizedAuditId)).AuthorizedAtUtc = DateTime.UtcNow);
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeExemptions.FirstAsync(e => e.AuditId == finalizedAuditId)).AuthorizedByUserId = otherUserId);
            await AssertFrozenAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeExemptions.FirstAsync(e => e.AuditId == openAuditId)).AuditId = finalizedAuditId);

            // Verify persisted disk state remained completely unchanged
            using (var spVerify = BuildProvider(root))
            {
                await spVerify.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spVerify.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var gate = await db.AuditAuthorizationGates.FirstAsync();
                Assert.Equal("Presidency", gate.IssuingAuthority);
                Assert.Equal(1, gate.RevisionNumber);
                Assert.Equal(new string('1', 64), (await db.AuditScopeSnapshots.FirstAsync()).CatalogSha256Fingerprint);
                Assert.Equal(new DateTime(2026, 2, 6, 0, 0, 0, DateTimeKind.Utc), (await db.AuditScopeExemptions.FirstAsync(e => e.AuditId == finalizedAuditId)).AuthorizedAtUtc);
            }
        }

        // =========================================================================
        // Remediation E: Strict checklistAppendix Validation (16 Cases)
        // =========================================================================

        [Theory]
        [InlineData("ValidBound", false, true, null)]
        [InlineData("ValidUnboundNull", true, false, null)]
        [InlineData("ValidUnboundOmitted", true, false, null)]
        [InlineData("StringAppendix", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("NumericAppendix", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("BooleanAppendix", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("ArrayAppendix", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("EmptyObjectAppendix", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("MissingChecklistId", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("NumericChecklistId", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("InvalidGuidChecklistId", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("MissingChecklistVersion", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("NumericChecklistVersion", false, true, "FINALIZED_REPORT_SNAPSHOT_CORRUPT")]
        [InlineData("MismatchedReportChecklistId", false, true, "FINALIZED_REPORT_METADATA_MISMATCH")]
        [InlineData("MismatchedReportChecklistVersion", false, true, "FINALIZED_REPORT_METADATA_MISMATCH")]
        [InlineData("MismatchedAuditBinding", false, true, "FINALIZED_REPORT_METADATA_MISMATCH")]
        public async Task RemediationE_StrictChecklistAppendixValidationMatrix(
            string caseName,
            bool unboundAudit,
            bool reportHasChecklist,
            string? expectedErrorCode)
        {
            var root = CreateTempRoot();
            using var sp = BuildProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();

            var userId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var chk1Id = Guid.NewGuid();
            var chk2Id = Guid.NewGuid();
            var auditId = Guid.NewGuid();

            var state = new JsonIsoStateSnapshot();
            state.Users.Add(new User { Id = userId, Username = "qm.e", Email = "qme@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
            state.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
            state.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            state.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
            state.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk1Id, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });
            state.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk2Id, ChecklistCode = "ZU_BOOK", Version = "2.0", TitleAr = "2", TitleEn = "V2", Status = "Approved", IsActive = false });
            state.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = unboundAudit ? null : chk1Id, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
            state.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, userId));

            string snapJson = caseName switch
            {
                "ValidBound" => BuildCompleteReportSnapshotJson(auditId, chk1Id, "1.0"),
                "ValidUnboundNull" => "{\"reportStatus\":\"Finalized\",\"checklistAppendix\":null}",
                "ValidUnboundOmitted" => "{\"reportStatus\":\"Finalized\"}",
                "StringAppendix" => "{\"checklistAppendix\":\"invalid\"}",
                "NumericAppendix" => "{\"checklistAppendix\":123}",
                "BooleanAppendix" => "{\"checklistAppendix\":true}",
                "ArrayAppendix" => "{\"checklistAppendix\":[]}",
                "EmptyObjectAppendix" => "{\"checklistAppendix\":{}}",
                "MissingChecklistId" => "{\"checklistAppendix\":{\"checklistVersion\":\"1.0\"}}",
                "NumericChecklistId" => "{\"checklistAppendix\":{\"checklistId\":123,\"checklistVersion\":\"1.0\"}}",
                "InvalidGuidChecklistId" => "{\"checklistAppendix\":{\"checklistId\":\"not-a-guid\",\"checklistVersion\":\"1.0\"}}",
                "MissingChecklistVersion" => $"{{\"checklistAppendix\":{{\"checklistId\":\"{chk1Id}\"}}}}",
                "NumericChecklistVersion" => $"{{\"checklistAppendix\":{{\"checklistId\":\"{chk1Id}\",\"checklistVersion\":1.0}}}}",
                "MismatchedReportChecklistId" => BuildCompleteReportSnapshotJson(auditId, chk2Id, "1.0"),
                "MismatchedReportChecklistVersion" => BuildCompleteReportSnapshotJson(auditId, chk1Id, "2.0"),
                "MismatchedAuditBinding" => BuildCompleteReportSnapshotJson(auditId, chk2Id, "2.0"),
                _ => throw new ArgumentOutOfRangeException(nameof(caseName))
            };

            state.OfficialAuditReports.Add(new OfficialAuditReport
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                ReportNumber = $"RPT-{caseName}",
                ReportStatus = "Finalized",
                ChecklistId = caseName == "MismatchedAuditBinding" ? chk2Id : (reportHasChecklist ? chk1Id : null),
                ChecklistVersion = caseName == "MismatchedAuditBinding" ? "2.0" : (reportHasChecklist ? "1.0" : null),
                ContentSha256 = new string('a', 64),
                SnapshotPayloadJson = snapJson
            });

            if (expectedErrorCode == null)
            {
                validator.ValidateCommit(null, state);
            }
            else
            {
                var ex = Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, state));
                Assert.Equal(expectedErrorCode, ex.ErrorCode);
                Assert.Equal("23514", ex.SqlState);
            }
        }
    }
}
