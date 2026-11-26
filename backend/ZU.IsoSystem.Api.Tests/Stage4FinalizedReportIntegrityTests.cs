using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Reporting;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class Stage4FinalizedReportIntegrityTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage4-test-{Guid.NewGuid():N}");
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

        private sealed class StubOfflineAiClient : IAiAnalysisClient
        {
            public Task<AiServiceStatusDto> GetHealthAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new AiServiceStatusDto { Enabled = true, IsOnline = false, AirGapped = true });

            public Task<FastApiAnalyzeAuditResponse?> AnalyzeAuditAsync(
                FastApiAnalyzeAuditRequest request, CancellationToken cancellationToken = default) =>
                Task.FromResult<FastApiAnalyzeAuditResponse?>(null);
        }

        private static string ExtractDocxDocumentXml(byte[] docxBytes)
        {
            using var ms = new MemoryStream(docxBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            var entry = zip.GetEntry("word/document.xml")
                ?? throw new InvalidOperationException("DOCX archive is missing word/document.xml.");
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }

        private static AuditReportService CreateInMemoryReportService(IsoDbContext db)
        {
            var tempPath = Path.GetTempPath();
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = tempPath }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var fileVal = new FileValidator(
                Options.Create(new EvidenceSettings { EvidenceRootPath = tempPath, MaxFileSizeBytes = 10 * 1024 * 1024 }),
                NullLogger<FileValidator>.Instance);
            var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
            var policySvc = new PolicyService(db, storage, fileVal, NullLogger<PolicyService>.Instance);
            var aiSvc = new AiAdvisoryService(db, new StubOfflineAiClient(), storage, policySvc, Options.Create(new V1WorkspaceSettings { StorageRootPath = tempPath }));
            return new AuditReportService(db, new AuditService(db, compliance), policySvc, aiSvc, compliance);
        }

        private static AuditReportService CreateReportService(JsonIsoDbContext db)
            => CreateInMemoryReportService(db);

        private static async Task MutatePersistedReportOnDiskAsync(string root, Guid auditId, Action<OfficialAuditReport> mutate)
        {
            var path = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.OfficialAuditReports));
            var json = await File.ReadAllTextAsync(path);
            using var doc = JsonDocument.Parse(json);
            var reports = JsonSerializer.Deserialize<List<OfficialAuditReport>>(
                doc.RootElement.GetProperty("records").GetRawText(),
                JsonEntitySerializer.SerializerOptions)!;
            var target = reports.Single(r => r.AuditId == auditId);
            mutate(target);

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

        private static async Task MutateAuthorizationGateOnDiskAsync(string root, Guid auditId, Action<AuditAuthorizationGate> mutate)
        {
            var path = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.AuditAuthorizationGates));
            var json = await File.ReadAllTextAsync(path);
            using var doc = JsonDocument.Parse(json);
            var gates = JsonSerializer.Deserialize<List<AuditAuthorizationGate>>(
                doc.RootElement.GetProperty("records").GetRawText(),
                JsonEntitySerializer.SerializerOptions)!;
            var target = gates.Single(g => g.AuditId == auditId);
            mutate(target);

            var recBytes = JsonSerializer.SerializeToUtf8Bytes(gates, JsonEntitySerializer.SerializerOptions);
            var env = new
            {
                schemaVersion = "1.0.0",
                collectionName = JsonCollectionNames.AuditAuthorizationGates,
                updatedAtUtc = DateTime.UtcNow,
                recordCount = gates.Count,
                recordsSha256 = JsonEntitySerializer.ComputeSha256Hex(recBytes),
                records = gates
            };
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(env, JsonEntitySerializer.SerializerOptions));
        }

        private async Task<(Guid qmId, Guid unitId, Guid stdId, Guid chkId, Guid auditId)> SeedAndFinalizeRealAuditAsync(string root)
        {
            Guid qmId = Guid.NewGuid();
            Guid unitId = Guid.NewGuid();
            Guid stdId = Guid.NewGuid();
            Guid chkId = Guid.NewGuid();
            Guid auditId = Guid.NewGuid();

            using var sp = BuildProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

            db.Users.Add(new User
            {
                Id = qmId,
                Username = "qm.stage4",
                Email = "qm.stage4@zu.edu.jo",
                FullNameAr = "مدير الجودة للاختبار",
                FullNameEn = "Stage4 Quality Manager",
                IsActive = true
            });
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = qmId,
                RoleName = "ROLE_QUALITY_MANAGER"
            });
            db.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = unitId,
                Code = "HEALTH_CENTER",
                NameAr = "المركز الصحي",
                NameEn = "Health Center",
                UnitType = "Unit",
                IsActive = true
            });
            db.IsoStandards.Add(new IsoStandard
            {
                Id = stdId,
                Code = "ISO_21001_2025",
                TitleAr = "آيزو 21001",
                TitleEn = "ISO 21001",
                VersionYear = 2025,
                IsActive = true
            });
            db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
            {
                ConfigKey = "ACTIVE_ACADEMIC_CYCLE",
                ConfigValue = "2026/2027",
                IsActive = true
            });
            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = chkId,
                ChecklistCode = "ZU_BOOK",
                Version = "1.0",
                TitleAr = "القائمة المؤسسية",
                TitleEn = "Institutional Checklist",
                Status = "Approved",
                IsActive = true
            });
            var audit = new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                InstitutionalChecklistId = chkId,
                CurrentStatus = "Draft",
                StartDate = DateTime.UtcNow.AddDays(-5),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = qmId
            };
            db.Audits.Add(audit);
            db.WorkflowTransitions.Add(new WorkflowTransition
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                FromStatus = "None",
                ToStatus = "Draft",
                TriggeredByUserId = qmId,
                TransitionedAtUtc = DateTime.UtcNow.AddDays(-5),
                Reason = "Init"
            });
            db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, qmId));
            await db.SaveChangesAsync();

            audit.CurrentStatus = "ReadyForClosure";
            db.WorkflowTransitions.Add(new WorkflowTransition
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                FromStatus = "Draft",
                ToStatus = "ReadyForClosure",
                TriggeredByUserId = qmId,
                TransitionedAtUtc = DateTime.UtcNow.AddDays(-1),
                Reason = "ReadyForClosure"
            });
            await db.SaveChangesAsync();

            var svc = CreateReportService(db);
            await svc.FinalizeOfficialReportAsync(auditId, new FinalizeOfficialReportRequest
            {
                EntityRepresentativeName = "ممثل المركز الصحي",
                ConclusionSummaryAr = "الخلاصة المعتمدة للتقرير",
                ConclusionSummaryEn = "Approved Report Conclusion"
            }, qmId);

            return (qmId, unitId, stdId, chkId, auditId);
        }

        private static async Task AssertAllReadAndExportPathsFailClosedAsync(
            AuditReportService svc,
            Guid auditId,
            Guid callerUserId,
            string expectedErrorCode)
        {
            var buildEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, callerUserId));
            Assert.Equal(expectedErrorCode, buildEx.ErrorCode);

            var previewEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.PreviewOfficialReportAsync(auditId, null, callerUserId));
            Assert.Equal(expectedErrorCode, previewEx.ErrorCode);

            var pdfEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, callerUserId));
            Assert.Equal(expectedErrorCode, pdfEx.ErrorCode);

            var docxEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.ExportOfficialReportAsync(auditId, "docx", ReportExportLanguage.En, callerUserId));
            Assert.Equal(expectedErrorCode, docxEx.ErrorCode);
        }

        public void Dispose()
        {
            foreach (var root in _tempRoots)
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            }
        }

        // Test A: Real FinalizeOfficialReportAsync -> Build, Preview, PDF, DOCX serve frozen snapshot even after live audit changes
        [Fact]
        public async Task TestA_RealFinalizedReport_ServesAndExportsExclusivelyFromVerifiedSnapshotAcrossProviders()
        {
            var root = CreateTempRoot();
            var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);

            // Close live audit & mutate live user name after finalization
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var audit = await db.Audits.SingleAsync(a => a.Id == auditId);
                audit.CurrentStatus = "Closed";
                var qm = await db.Users.SingleAsync(u => u.Id == qmId);
                qm.FullNameAr = "اسم معدل بعد الاعتماد";
                await db.SaveChangesAsync();
            }

            // Fresh provider verifies build, preview(null), PDF, and DOCX all succeed from frozen snapshot
            using (var sp2 = BuildProvider(root))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var persisted = await db.OfficialAuditReports.SingleAsync(r => r.AuditId == auditId);
                var svc = CreateReportService(db);

                var built = await svc.BuildOfficialReportAsync(auditId, qmId);
                var preview = await svc.PreviewOfficialReportAsync(auditId, null, qmId);
                var pdf = await svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, qmId);
                var docx = await svc.ExportOfficialReportAsync(auditId, "docx", ReportExportLanguage.En, qmId);

                Assert.Equal("Finalized", built.ReportStatus);
                Assert.Equal("ReadyForClosure", built.Audit.CurrentStatus);
                Assert.Equal("الخلاصة المعتمدة للتقرير", built.Section9Conclusion.ConclusionAr);
                Assert.Equal(persisted.ContentSha256, built.Section10Approvals.ContentSha256);
                Assert.Equal(AuditReportService.ComputeCanonicalContentSha256(built, qmId), persisted.ContentSha256);
                Assert.Equal(built.ReportNumber, preview.ReportNumber);
                Assert.NotEmpty(pdf.Content);
                Assert.NotEmpty(docx.Content);
            }
        }

        // Test B: Tampered snapshot body (non-metadata field) with unchanged ContentSha256 -> fails closed on build/preview/export
        [Fact]
        public async Task TestB_TamperedSnapshotContentWithoutHashUpdate_FailsClosedWithMetadataMismatch()
        {
            var root = CreateTempRoot();
            var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);

            await MutatePersistedReportOnDiskAsync(root, auditId, r =>
            {
                var node = JsonNode.Parse(r.SnapshotPayloadJson)!.AsObject();
                node["Section2AuditScope"]!["ScopeNarrativeAr"] = "نطاق مزور بعد الاعتماد";
                r.SnapshotPayloadJson = node.ToJsonString();
            });

            using var sp = BuildProvider(root);
            using var scope = sp.CreateScope();
            var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
            await AssertAllReadAndExportPathsFailClosedAsync(svc, auditId, qmId, "FINALIZED_REPORT_METADATA_MISMATCH");
        }

        // Test C: FinalizedByUserId & ContentSha256 verification (missing, wrong user, mismatched hash, case-insensitive hex)
        [Fact]
        public async Task TestC_CanonicalHashVerification_ValidatesFinalizedByUserIdAndCaseInsensitiveHex()
        {
            // 1. Missing FinalizedByUserId -> fail closed
            var rootNullUser = CreateTempRoot();
            var (qm1, _, _, _, audit1) = await SeedAndFinalizeRealAuditAsync(rootNullUser);
            await MutatePersistedReportOnDiskAsync(rootNullUser, audit1, r => r.FinalizedByUserId = null);
            using (var sp = BuildProvider(rootNullUser))
            using (var scope = sp.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, audit1, qm1, "FINALIZED_REPORT_METADATA_MISMATCH");
            }

            // 2. Wrong FinalizedByUserId -> fail closed
            var rootWrongUser = CreateTempRoot();
            var (qm2, _, _, _, audit2) = await SeedAndFinalizeRealAuditAsync(rootWrongUser);
            await MutatePersistedReportOnDiskAsync(rootWrongUser, audit2, r => r.FinalizedByUserId = Guid.NewGuid());
            using (var sp = BuildProvider(rootWrongUser))
            using (var scope = sp.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, audit2, qm2, "FINALIZED_REPORT_METADATA_MISMATCH");
            }

            // 3. Uppercase canonical hex in snapshot + persisted record -> succeeds
            var rootUpper = CreateTempRoot();
            var (qm3, _, _, _, audit3) = await SeedAndFinalizeRealAuditAsync(rootUpper);
            await MutatePersistedReportOnDiskAsync(rootUpper, audit3, r =>
            {
                var upper = r.ContentSha256.ToUpperInvariant();
                r.ContentSha256 = upper;
                var node = JsonNode.Parse(r.SnapshotPayloadJson)!.AsObject();
                node["Section10Approvals"]!["ContentSha256"] = upper;
                r.SnapshotPayloadJson = node.ToJsonString();
            });
            using (var sp = BuildProvider(rootUpper))
            using (var scope = sp.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                var built = await svc.BuildOfficialReportAsync(audit3, qm3);
                Assert.Equal("Finalized", built.ReportStatus);
            }
        }

        // Test D: Every duplicated persisted metadata field mismatch fails closed across build/preview/export
        [Fact]
        public async Task TestD_DuplicatedPersistedMetadataMismatch_FailsClosedAcrossAllReadAndExportPaths()
        {
            var tamperCases = new Action<OfficialAuditReport>[]
            {
                r => r.ReportNumber = "ZU-TAMPERED-999",
                r => r.AuditType = "Special",
                r => r.ComplianceLevelAr = "امتثال ضعيف مزور",
                r => r.ComplianceLevelEn = "Tampered Compliance",
                r => r.InstitutionalRatingAr = "ضعيف",
                r => r.InstitutionalRatingEn = "Weak",
                r => r.CompliancePercentage = 12.34,
                r => r.RiskLevelAr = "حرج",
                r => r.RiskLevelEn = "Critical",
                r => r.ConclusionSummaryAr = "خلاصة مزورة",
                r => r.ConclusionSummaryEn = "Tampered Conclusion",
                r => r.AuditorSignOffName = "مدقق مزور",
                r => r.TeamLeadSignOffName = "رئيس فريق مزور",
                r => r.FinalizedAtUtc = r.FinalizedAtUtc!.Value.AddSeconds(5)
            };

            foreach (var tamper in tamperCases)
            {
                var root = CreateTempRoot();
                var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);
                await MutatePersistedReportOnDiskAsync(root, auditId, tamper);

                using var sp = BuildProvider(root);
                using var scope = sp.CreateScope();
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditId, qmId, "FINALIZED_REPORT_METADATA_MISMATCH");
            }

            // ChecklistId & ChecklistVersion mismatches verified directly in AuditReportService (bypassing startup FK guard)
            foreach (var chkTamper in new Action<OfficialAuditReport>[]
            {
                r => r.ChecklistId = Guid.NewGuid(),
                r => r.ChecklistVersion = "9.9"
            })
            {
                var root = CreateTempRoot();
                var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);
                OfficialAuditReport? seededReport;
                Audit? seededAudit;
                User? seededUser;
                OrganizationalUnit? seededUnit;
                IsoStandard? seededStd;
                using (var sp = BuildProvider(root))
                using (var scope = sp.CreateScope())
                {
                    var jsonDb = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    seededReport = await jsonDb.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditId);
                    seededAudit = await jsonDb.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId);
                    seededUser = await jsonDb.Users.AsNoTracking().SingleAsync(u => u.Id == qmId);
                    seededUnit = await jsonDb.OrganizationalUnits.AsNoTracking().SingleAsync(u => u.Id == seededAudit.OrganizationalUnitId);
                    seededStd = await jsonDb.IsoStandards.AsNoTracking().SingleAsync(s => s.Id == seededAudit.IsoStandardId);
                }

                chkTamper(seededReport);
                using var memDb = new InMemoryIsoDbContext();
                memDb.Users.Add(seededUser);
                memDb.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
                memDb.OrganizationalUnits.Add(seededUnit);
                memDb.IsoStandards.Add(seededStd);
                memDb.Audits.Add(seededAudit);
                memDb.OfficialAuditReports.Add(seededReport);
                await memDb.SaveChangesAsync();

                var svc = CreateInMemoryReportService(memDb);
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditId, qmId, "FINALIZED_REPORT_METADATA_MISMATCH");
            }
        }

        // Test E: Nullable InstitutionalRatingAr/En when DTO rating is outside DB-allowed values
        [Fact]
        public async Task TestE_NullableInstitutionalRatingSemantics_AllowsNullDbColumnsAndRejectsTamperedNonNull()
        {
            var root = CreateTempRoot();
            Guid qmId = Guid.NewGuid(), unitId = Guid.NewGuid(), stdId = Guid.NewGuid(), chkId = Guid.NewGuid(), auditId = Guid.NewGuid();
            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.Users.Add(new User { Id = qmId, Username = "qm.nullr", Email = "qm.nullr@zu.edu.jo", FullNameAr = "مدير الجودة", FullNameEn = "QM", IsActive = true });
                db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "المركز", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آيزو", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "ق", TitleEn = "C", Status = "Approved", IsActive = true });
                var audit = new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow, LeadAuditorUserId = qmId };
                db.Audits.Add(audit);
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, qmId));
                await db.SaveChangesAsync();
                audit.CurrentStatus = "ReadyForClosure";
                await db.SaveChangesAsync();

                var svc = CreateReportService(db);
                // When InstitutionalRatingAr is outside the 5 DB-allowed values (e.g. "غير محدد"), DB InstitutionalRatingAr/En are stored as null
                await svc.FinalizeOfficialReportAsync(auditId, new FinalizeOfficialReportRequest
                {
                    ConclusionSummaryAr = "خلاصة"
                }, qmId);
            }

            using (var sp2 = BuildProvider(root))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var persisted = await db.OfficialAuditReports.SingleAsync(r => r.AuditId == auditId);
                Assert.Null(persisted.InstitutionalRatingAr);
                Assert.Null(persisted.InstitutionalRatingEn);

                var svc = CreateReportService(db);
                var built = await svc.BuildOfficialReportAsync(auditId, qmId);
                Assert.Equal("غير محدد", built.Section8OverallAssessment.InstitutionalRatingAr);
            }

            // Tampering DB InstitutionalRatingAr to non-null fails closed
            await MutatePersistedReportOnDiskAsync(root, auditId, r => r.InstitutionalRatingAr = "ممتاز");
            using (var sp3 = BuildProvider(root))
            using (var scope = sp3.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditId, qmId, "FINALIZED_REPORT_METADATA_MISMATCH");
            }
        }

        // Test F: Missing / empty / malformed SnapshotPayloadJson fails closed with FINALIZED_REPORT_SNAPSHOT_MISSING / FINALIZED_REPORT_SNAPSHOT_CORRUPT
        [Fact]
        public async Task TestF_MissingOrMalformedSnapshotPayload_FailsClosedWithoutLiveFallback()
        {
            var cases = new (string Payload, string ExpectedErrorCode)[]
            {
                ("", "FINALIZED_REPORT_SNAPSHOT_MISSING"),
                ("   ", "FINALIZED_REPORT_SNAPSHOT_MISSING"),
                ("{not-json", "FINALIZED_REPORT_SNAPSHOT_CORRUPT"),
                ("{}", "FINALIZED_REPORT_SNAPSHOT_CORRUPT")
            };

            foreach (var (badPayload, expectedCode) in cases)
            {
                using var memDb = new InMemoryIsoDbContext();
                var memQmId = Guid.NewGuid();
                var unitId = Guid.NewGuid();
                var stdId = Guid.NewGuid();
                var memAuditId = Guid.NewGuid();
                memDb.Users.Add(new User { Id = memQmId, Username = "qm.empty", Email = "qm.empty@zu.edu.jo", FullNameAr = "QM", FullNameEn = "QM", IsActive = true });
                memDb.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = memQmId, RoleName = "ROLE_QUALITY_MANAGER" });
                memDb.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "HC", NameEn = "HC", UnitType = "Unit", IsActive = true });
                memDb.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "ISO", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                memDb.Audits.Add(new Audit { Id = memAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow });
                memDb.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = memAuditId,
                    ReportNumber = "ZU-HC-2026-EMPTY",
                    ReportStatus = "Finalized",
                    FinalizedByUserId = memQmId,
                    FinalizedAtUtc = DateTime.UtcNow,
                    ContentSha256 = new string('a', 64),
                    SnapshotPayloadJson = badPayload
                });
                await memDb.SaveChangesAsync();

                var svc = CreateInMemoryReportService(memDb);
                await AssertAllReadAndExportPathsFailClosedAsync(svc, memAuditId, memQmId, expectedCode);
            }
        }

        // Test G: PreviewOfficialReportAsync with non-null overrides on finalized report fails closed with REPORT_ALREADY_FINALIZED
        [Fact]
        public async Task TestG_PreviewWithOverridesOnFinalizedReport_FailsClosedWithReportAlreadyFinalized()
        {
            var root = CreateTempRoot();
            var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);

            using var sp = BuildProvider(root);
            using var scope = sp.CreateScope();
            var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
            var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                svc.PreviewOfficialReportAsync(auditId, new FinalizeOfficialReportRequest { ConclusionSummaryAr = "تعديل" }, qmId));
            Assert.Equal("REPORT_ALREADY_FINALIZED", ex.ErrorCode);
        }

        // Test H: All 10 authorization metadata mappings (persisted tamper, snapshot tamper, Section1 vs Appendix disagreement, null/null, and read-only invariant)
        [Fact]
        public async Task TestH_AuthorizationMetadata_PersistedAndSnapshotAndCrossDtoTampers_FailClosed()
        {
            // 1. Every persisted authorization property tamper (including non-null -> null) fails with FINALIZED_REPORT_METADATA_MISMATCH
            var persistedTampers = new Action<OfficialAuditReport>[]
            {
                r => r.AuthorizationStatusSnapshot = "TamperedStatus",
                r => r.AuthorizationStatusSnapshot = null,
                r => r.AuthorizationRefSnapshot = "TAMPERED-REF",
                r => r.AuthorizationRefSnapshot = null,
                r => r.AuthorizationCycleSnapshot = "2099/2100",
                r => r.AuthorizationCycleSnapshot = null,
                r => r.AuthorizationUnitSnapshot = "OTHER_UNIT",
                r => r.AuthorizationUnitSnapshot = null,
                r => r.AuthorizationProvenanceSnapshot = "TamperedProvenance",
                r => r.AuthorizationProvenanceSnapshot = null,
                r => r.AuthorizationIssuingAuthoritySnapshot = "Tampered Authority",
                r => r.AuthorizationIssuingAuthoritySnapshot = null,
                r => r.AuthorizationDocTitleSnapshot = "Tampered Decree",
                r => r.AuthorizationDocTitleSnapshot = null,
                r => r.AuthorizationSourceDocIdSnapshot = "DOC-TAMPERED",
                r => r.AuthorizationSourceDocIdSnapshot = null,
                r => r.AuthorizationSourceSha256Snapshot = new string('9', 64),
                r => r.AuthorizationSourceSha256Snapshot = null,
                r => r.AuthorizationAttestedAtSnapshot = r.AuthorizationAttestedAtSnapshot!.Value.AddMinutes(5),
                r => r.AuthorizationAttestedAtSnapshot = null
            };

            foreach (var tamper in persistedTampers)
            {
                var root = CreateTempRoot();
                var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);
                await MutatePersistedReportOnDiskAsync(root, auditId, tamper);

                using var sp = BuildProvider(root);
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var beforeReport = await db.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditId);
                var beforeAudit = await db.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId);

                var svc = CreateReportService(db);
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditId, qmId, "FINALIZED_REPORT_METADATA_MISMATCH");

                var afterReport = await db.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditId);
                var afterAudit = await db.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId);
                Assert.Equal(beforeReport.SnapshotPayloadJson, afterReport.SnapshotPayloadJson);
                Assert.Equal(beforeAudit.InstitutionalChecklistId, afterAudit.InstitutionalChecklistId);
            }

            // 2. Snapshot-only tampers (with recomputed canonical SHA-256 so metadata check is isolated)
            //    Covers Section1-only tamper, Appendix-only tamper, and Section1 vs Appendix disagreement
            var snapshotTampers = new Action<OfficialAuditReportDto>[]
            {
                d => d.Section1GeneralInfo.AuthorizationGateStatus = "TamperedStatus",
                d => d.Section1GeneralInfo.AuthorizationProgrammeRef = "TAMPERED-REF",
                d => d.Section1GeneralInfo.AuthorizationProgrammeRef = null,
                d => d.Section1GeneralInfo.AuthorizationCycleLabel = "2099/2100",
                d => d.Section1GeneralInfo.AuthorizationProvenanceStatus = "TamperedProv",
                d => d.Section1GeneralInfo.AuthorizationIssuingAuthority = "TamperedAuth",
                d => d.Section1GeneralInfo.AuthorizationDocumentTitle = "TamperedTitle",
                d => d.Section1GeneralInfo.AuthorizationSourceDocumentId = "DOC-TAMPER",
                d => d.ChecklistAppendix!.AuthorizationGateStatus = "TamperedStatus",
                d => d.ChecklistAppendix!.AuthorizationProgrammeRef = "TAMPERED-REF",
                d => d.ChecklistAppendix!.AuthorizationCycleLabel = "2099/2100",
                d => d.ChecklistAppendix!.AuthorizationUnitCode = "OTHER_UNIT",
                d => d.ChecklistAppendix!.AuthorizationUnitCode = null,
                d => d.ChecklistAppendix!.AuthorizationProvenanceStatus = "TamperedProv",
                d => d.ChecklistAppendix!.AuthorizationIssuingAuthority = "TamperedAuth",
                d => d.ChecklistAppendix!.AuthorizationDocumentTitle = "TamperedTitle",
                d => d.ChecklistAppendix!.AuthorizationSourceDocumentId = "DOC-TAMPER",
                d => d.ChecklistAppendix!.AuthorizationSourceDocumentSha256 = new string('9', 64),
                d => d.ChecklistAppendix!.AuthorizationSourceDocumentSha256 = null,
                d => d.ChecklistAppendix!.AuthorizationAttestedAtUtc = d.ChecklistAppendix.AuthorizationAttestedAtUtc!.Value.AddSeconds(30),
                d => d.ChecklistAppendix!.AuthorizationAttestedAtUtc = null
            };

            foreach (var tamperDto in snapshotTampers)
            {
                var root = CreateTempRoot();
                var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);
                await MutatePersistedReportOnDiskAsync(root, auditId, r =>
                {
                    var dto = JsonSerializer.Deserialize<OfficialAuditReportDto>(
                        r.SnapshotPayloadJson,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                    tamperDto(dto);
                    var newSha = AuditReportService.ComputeCanonicalContentSha256(dto, r.FinalizedByUserId!.Value);
                    dto.Section10Approvals.ContentSha256 = newSha;
                    r.ContentSha256 = newSha;
                    r.SnapshotPayloadJson = JsonSerializer.Serialize(dto);
                });

                using var sp = BuildProvider(root);
                using var scope = sp.CreateScope();
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditId, qmId, "FINALIZED_REPORT_METADATA_MISMATCH");
            }

            // 3. Valid null/null nullable authorization properties remain accepted across Build, Preview(null), PDF, and DOCX
            var nullRoot = CreateTempRoot();
            var (nullQmId, _, _, _, nullAuditId) = await SeedAndFinalizeRealAuditAsync(nullRoot);
            await MutatePersistedReportOnDiskAsync(nullRoot, nullAuditId, r =>
            {
                r.AuthorizationRefSnapshot = null;
                r.AuthorizationIssuingAuthoritySnapshot = null;
                r.AuthorizationDocTitleSnapshot = null;
                r.AuthorizationSourceDocIdSnapshot = null;
                r.AuthorizationSourceSha256Snapshot = null;
                r.AuthorizationAttestedAtSnapshot = null;

                var dto = JsonSerializer.Deserialize<OfficialAuditReportDto>(
                    r.SnapshotPayloadJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                dto.Section1GeneralInfo.AuthorizationProgrammeRef = null;
                dto.Section1GeneralInfo.AuthorizationIssuingAuthority = null;
                dto.Section1GeneralInfo.AuthorizationDocumentTitle = null;
                dto.Section1GeneralInfo.AuthorizationSourceDocumentId = null;
                dto.ChecklistAppendix!.AuthorizationProgrammeRef = null;
                dto.ChecklistAppendix.AuthorizationIssuingAuthority = null;
                dto.ChecklistAppendix.AuthorizationDocumentTitle = null;
                dto.ChecklistAppendix.AuthorizationSourceDocumentId = null;
                dto.ChecklistAppendix.AuthorizationSourceDocumentSha256 = null;
                dto.ChecklistAppendix.AuthorizationAttestedAtUtc = null;

                var newSha = AuditReportService.ComputeCanonicalContentSha256(dto, r.FinalizedByUserId!.Value);
                dto.Section10Approvals.ContentSha256 = newSha;
                r.ContentSha256 = newSha;
                r.SnapshotPayloadJson = JsonSerializer.Serialize(dto);
            });

            using (var spNull = BuildProvider(nullRoot))
            using (var scope = spNull.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                var built = await svc.BuildOfficialReportAsync(nullAuditId, nullQmId);
                var preview = await svc.PreviewOfficialReportAsync(nullAuditId, null, nullQmId);
                var pdf = await svc.ExportOfficialReportAsync(nullAuditId, "pdf", ReportExportLanguage.Ar, nullQmId);
                var docx = await svc.ExportOfficialReportAsync(nullAuditId, "docx", ReportExportLanguage.En, nullQmId);

                Assert.Null(built.Section1GeneralInfo.AuthorizationProgrammeRef);
                Assert.Null(built.ChecklistAppendix!.AuthorizationAttestedAtUtc);
                Assert.Equal(built.ReportNumber, preview.ReportNumber);
                Assert.NotEmpty(pdf.Content);
                Assert.NotEmpty(docx.Content);
            }
        }

        // Test I: EntityRepresentativeSignOffName strict third-signature validation & null fallback preservation
        [Fact]
        public async Task TestI_EntityRepresentativeSignature_EnforcesThirdRowWhenNonNull_AndAllowsFallbackWhenNull()
        {
            // 1. Non-null persisted EntityRepresentativeSignOffName + different 3rd signature -> FINALIZED_REPORT_METADATA_MISMATCH
            var rootDiff = CreateTempRoot();
            var (qmDiff, _, _, _, auditDiff) = await SeedAndFinalizeRealAuditAsync(rootDiff);
            await MutatePersistedReportOnDiskAsync(rootDiff, auditDiff, r =>
            {
                var dto = JsonSerializer.Deserialize<OfficialAuditReportDto>(
                    r.SnapshotPayloadJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                dto.Section10Approvals.Signatures[2].NameAr = "ممثل آخر غير مطابق";
                var newSha = AuditReportService.ComputeCanonicalContentSha256(dto, r.FinalizedByUserId!.Value);
                dto.Section10Approvals.ContentSha256 = newSha;
                r.ContentSha256 = newSha;
                r.SnapshotPayloadJson = JsonSerializer.Serialize(dto);
            });
            using (var sp = BuildProvider(rootDiff))
            using (var scope = sp.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditDiff, qmDiff, "FINALIZED_REPORT_METADATA_MISMATCH");
            }

            // 2. Non-null persisted EntityRepresentativeSignOffName + only 2 signatures -> FINALIZED_REPORT_METADATA_MISMATCH
            var rootShort = CreateTempRoot();
            var (qmShort, _, _, _, auditShort) = await SeedAndFinalizeRealAuditAsync(rootShort);
            await MutatePersistedReportOnDiskAsync(rootShort, auditShort, r =>
            {
                var dto = JsonSerializer.Deserialize<OfficialAuditReportDto>(
                    r.SnapshotPayloadJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                dto.Section10Approvals.Signatures.RemoveAt(2);
                var newSha = AuditReportService.ComputeCanonicalContentSha256(dto, r.FinalizedByUserId!.Value);
                dto.Section10Approvals.ContentSha256 = newSha;
                r.ContentSha256 = newSha;
                r.SnapshotPayloadJson = JsonSerializer.Serialize(dto);
            });
            using (var sp = BuildProvider(rootShort))
            using (var scope = sp.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditShort, qmShort, "FINALIZED_REPORT_METADATA_MISMATCH");
            }

            // 3. Non-null persisted EntityRepresentativeSignOffName + invalid/missing nameAr in 3rd signature -> FINALIZED_REPORT_SNAPSHOT_CORRUPT
            var rootCorrupt = CreateTempRoot();
            var (qmCorrupt, _, _, _, auditCorrupt) = await SeedAndFinalizeRealAuditAsync(rootCorrupt);
            await MutatePersistedReportOnDiskAsync(rootCorrupt, auditCorrupt, r =>
            {
                var node = JsonNode.Parse(r.SnapshotPayloadJson)!.AsObject();
                node["Section10Approvals"]!["Signatures"]![2]!.AsObject().Remove("NameAr");
                r.SnapshotPayloadJson = node.ToJsonString();
            });
            using (var sp = BuildProvider(rootCorrupt))
            using (var scope = sp.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                await AssertAllReadAndExportPathsFailClosedAsync(svc, auditCorrupt, qmCorrupt, "FINALIZED_REPORT_SNAPSHOT_CORRUPT");
            }

            // 4. Null persisted EntityRepresentativeSignOffName + legitimate snapshot fallback display name -> succeeds
            var rootNullRep = CreateTempRoot();
            Guid qmNullRep = Guid.NewGuid(), unitId = Guid.NewGuid(), stdId = Guid.NewGuid(), chkId = Guid.NewGuid(), auditNullRep = Guid.NewGuid();
            using (var sp = BuildProvider(rootNullRep))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.Users.Add(new User { Id = qmNullRep, Username = "qm.nullrep", Email = "qm.nullrep@zu.edu.jo", FullNameAr = "مدير الجودة", FullNameEn = "QM", IsActive = true });
                db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmNullRep, RoleName = "ROLE_QUALITY_MANAGER" });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "المركز", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آيزو", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "ق", TitleEn = "C", Status = "Approved", IsActive = true });
                var audit = new Audit { Id = auditNullRep, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow, LeadAuditorUserId = qmNullRep };
                db.Audits.Add(audit);
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditNullRep, qmNullRep));
                await db.SaveChangesAsync();
                audit.CurrentStatus = "ReadyForClosure";
                await db.SaveChangesAsync();

                var svc = CreateReportService(db);
                await svc.FinalizeOfficialReportAsync(auditNullRep, new FinalizeOfficialReportRequest
                {
                    EntityRepresentativeName = null,
                    ConclusionSummaryAr = "خلاصة بدون ممثل"
                }, qmNullRep);
            }

            using (var sp2 = BuildProvider(rootNullRep))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var persisted = await db.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditNullRep);
                Assert.Null(persisted.EntityRepresentativeSignOffName);

                var svc = CreateReportService(db);
                var built = await svc.BuildOfficialReportAsync(auditNullRep, qmNullRep);
                var preview = await svc.PreviewOfficialReportAsync(auditNullRep, null, qmNullRep);
                var pdf = await svc.ExportOfficialReportAsync(auditNullRep, "pdf", ReportExportLanguage.Ar, qmNullRep);
                var docx = await svc.ExportOfficialReportAsync(auditNullRep, "docx", ReportExportLanguage.En, qmNullRep);

                Assert.Equal("غير محدد (الجهة الخاضعة للتدقيق)", built.Section10Approvals.Signatures[2].NameAr);
                Assert.Equal(built.ReportNumber, preview.ReportNumber);
                Assert.NotEmpty(pdf.Content);
                Assert.NotEmpty(docx.Content);
            }
        }

        // Test J: No-Checklist-Appendix Finalization Consistency (0 InstitutionalChecklist records -> Section1 populated from verifiedGate)
        [Fact]
        public async Task TestJ_NoChecklistAppendixFinalization_PopulatesSection1FromVerifiedGateAndReadsAcrossProviders()
        {
            var root = CreateTempRoot();
            Guid qmId = Guid.NewGuid(), unitId = Guid.NewGuid(), stdId = Guid.NewGuid(), auditId = Guid.NewGuid();
            AuditAuthorizationGate gate;

            using (var sp1 = BuildProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

                db.Users.Add(new User
                {
                    Id = qmId,
                    Username = "qm.nochk",
                    Email = "qm.nochk@zu.edu.jo",
                    FullNameAr = "مدير الجودة",
                    FullNameEn = "Quality Manager",
                    IsActive = true
                });
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = qmId,
                    RoleName = "ROLE_QUALITY_MANAGER"
                });
                db.OrganizationalUnits.Add(new OrganizationalUnit
                {
                    Id = unitId,
                    Code = "HEALTH_CENTER",
                    NameAr = "المركز الصحي",
                    NameEn = "Health Center",
                    UnitType = "Unit",
                    IsActive = true
                });
                db.IsoStandards.Add(new IsoStandard
                {
                    Id = stdId,
                    Code = "ISO_21001_2025",
                    TitleAr = "آيزو 21001",
                    TitleEn = "ISO 21001",
                    VersionYear = 2025,
                    IsActive = true
                });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
                {
                    ConfigKey = "ACTIVE_ACADEMIC_CYCLE",
                    ConfigValue = "2026/2027",
                    IsActive = true
                });

                // Deliberately zero InstitutionalChecklist records
                var audit = new Audit
                {
                    Id = auditId,
                    OrganizationalUnitId = unitId,
                    IsoStandardId = stdId,
                    InstitutionalChecklistId = null,
                    CurrentStatus = "Draft",
                    StartDate = DateTime.UtcNow.AddDays(-3),
                    EndDate = DateTime.UtcNow.AddDays(3),
                    LeadAuditorUserId = qmId
                };
                db.Audits.Add(audit);
                gate = MakeAuthorizedGate(auditId, qmId);
                db.AuditAuthorizationGates.Add(gate);
                await db.SaveChangesAsync();

                audit.CurrentStatus = "ReadyForClosure";
                await db.SaveChangesAsync();

                var svc = CreateReportService(db);
                var finalized = await svc.FinalizeOfficialReportAsync(auditId, new FinalizeOfficialReportRequest
                {
                    EntityRepresentativeName = "ممثل المركز الصحي",
                    ConclusionSummaryAr = "خلاصة التقرير بدون قائمة مؤسسية",
                    ConclusionSummaryEn = "No-appendix report conclusion"
                }, qmId);

                Assert.Null(finalized.ChecklistAppendix);
                Assert.Equal(gate.AuthorizationStatus, finalized.Section1GeneralInfo.AuthorizationGateStatus);
                Assert.Equal(gate.ProgrammeReferenceCode, finalized.Section1GeneralInfo.AuthorizationProgrammeRef);
                Assert.Equal(gate.CycleLabel, finalized.Section1GeneralInfo.AuthorizationCycleLabel);
                Assert.Equal(gate.ProvenanceStatus, finalized.Section1GeneralInfo.AuthorizationProvenanceStatus);
                Assert.Equal(gate.IssuingAuthority, finalized.Section1GeneralInfo.AuthorizationIssuingAuthority);
                Assert.Equal(gate.DocumentTitle, finalized.Section1GeneralInfo.AuthorizationDocumentTitle);
                Assert.Equal(gate.SourceDocumentId, finalized.Section1GeneralInfo.AuthorizationSourceDocumentId);
            }

            // Mutate live audit & gate after finalization to prove reads remain strictly snapshot-derived
            string? beforeSnapshotJson;
            string? beforeContentSha256;
            Guid? beforeAuditChkId;
            string? beforeGateStatus;
            using (var spMutate = BuildProvider(root))
            using (var scope = spMutate.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var persistedBefore = await db.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditId);
                beforeSnapshotJson = persistedBefore.SnapshotPayloadJson;
                beforeContentSha256 = persistedBefore.ContentSha256;
                Assert.Equal(gate.AuthorizationStatus, persistedBefore.AuthorizationStatusSnapshot);
                Assert.Equal(gate.ProgrammeReferenceCode, persistedBefore.AuthorizationRefSnapshot);
                Assert.Equal(gate.CycleLabel, persistedBefore.AuthorizationCycleSnapshot);
                Assert.Equal(gate.ProvenanceStatus, persistedBefore.AuthorizationProvenanceSnapshot);
                Assert.Equal(gate.IssuingAuthority, persistedBefore.AuthorizationIssuingAuthoritySnapshot);
                Assert.Equal(gate.DocumentTitle, persistedBefore.AuthorizationDocTitleSnapshot);
                Assert.Equal(gate.SourceDocumentId, persistedBefore.AuthorizationSourceDocIdSnapshot);

                var liveAudit = await db.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId);
                beforeAuditChkId = liveAudit.InstitutionalChecklistId;
            }

            await MutateAuthorizationGateOnDiskAsync(root, auditId, liveGate =>
            {
                liveGate.ProgrammeReferenceCode = "MUTATED-REF-999";
                liveGate.IssuingAuthority = "Mutated Authority";
                liveGate.DocumentTitle = "Mutated Title";
                liveGate.SourceDocumentId = "DOC-MUTATED-999";
            });
            beforeGateStatus = gate.AuthorizationStatus;

            // Fresh service provider verifies Build, Preview(null), PDF, and DOCX all succeed from frozen snapshot
            using (var sp2 = BuildProvider(root))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = CreateReportService(db);

                var built = await svc.BuildOfficialReportAsync(auditId, qmId);
                var preview = await svc.PreviewOfficialReportAsync(auditId, null, qmId);
                var pdf = await svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, qmId);
                var docx = await svc.ExportOfficialReportAsync(auditId, "docx", ReportExportLanguage.En, qmId);

                Assert.Null(built.ChecklistAppendix);
                Assert.Equal("ReadyForClosure", built.Audit.CurrentStatus);
                Assert.Equal(gate.AuthorizationStatus, built.Section1GeneralInfo.AuthorizationGateStatus);
                Assert.Equal(gate.ProgrammeReferenceCode, built.Section1GeneralInfo.AuthorizationProgrammeRef);
                Assert.Equal(gate.CycleLabel, built.Section1GeneralInfo.AuthorizationCycleLabel);
                Assert.Equal(gate.ProvenanceStatus, built.Section1GeneralInfo.AuthorizationProvenanceStatus);
                Assert.Equal(gate.IssuingAuthority, built.Section1GeneralInfo.AuthorizationIssuingAuthority);
                Assert.Equal(gate.DocumentTitle, built.Section1GeneralInfo.AuthorizationDocumentTitle);
                Assert.Equal(gate.SourceDocumentId, built.Section1GeneralInfo.AuthorizationSourceDocumentId);
                Assert.Equal(gate.AuthorizationStatus, preview.Section1GeneralInfo.AuthorizationGateStatus);
                Assert.Equal(gate.ProgrammeReferenceCode, preview.Section1GeneralInfo.AuthorizationProgrammeRef);
                Assert.Equal(gate.CycleLabel, preview.Section1GeneralInfo.AuthorizationCycleLabel);
                Assert.Equal(gate.ProvenanceStatus, preview.Section1GeneralInfo.AuthorizationProvenanceStatus);
                Assert.Equal(gate.IssuingAuthority, preview.Section1GeneralInfo.AuthorizationIssuingAuthority);
                Assert.Equal(gate.DocumentTitle, preview.Section1GeneralInfo.AuthorizationDocumentTitle);
                Assert.Equal(gate.SourceDocumentId, preview.Section1GeneralInfo.AuthorizationSourceDocumentId);
                Assert.Equal(built.ReportNumber, preview.ReportNumber);
                Assert.NotEmpty(pdf.Content);
                Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf.Content, 0, Math.Min(5, pdf.Content.Length)));
                Assert.NotEmpty(docx.Content);
                var docxXml = ExtractDocxDocumentXml(docx.Content);
                Assert.Contains(gate.AuthorizationStatus, docxXml, StringComparison.Ordinal);
                Assert.Contains(gate.ProgrammeReferenceCode!, docxXml, StringComparison.Ordinal);
                Assert.Contains(gate.CycleLabel!, docxXml, StringComparison.Ordinal);
                Assert.Contains(gate.ProvenanceStatus!, docxXml, StringComparison.Ordinal);
                Assert.Contains(gate.IssuingAuthority!, docxXml, StringComparison.Ordinal);
                Assert.Contains(gate.DocumentTitle!, docxXml, StringComparison.Ordinal);
                Assert.Contains(gate.SourceDocumentId!, docxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("MUTATED-REF-999", docxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("Mutated Authority", docxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("Mutated Title", docxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("DOC-MUTATED-999", docxXml, StringComparison.Ordinal);

                // Read-only invariant: report, hash, audit binding, and all 4 mutated live gate fields remain untouched by reads
                var afterReport = await db.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditId);
                var afterAudit = await db.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId);
                var afterGate = await db.AuditAuthorizationGates.AsNoTracking().SingleAsync(g => g.AuditId == auditId);
                Assert.Equal(beforeSnapshotJson, afterReport.SnapshotPayloadJson);
                Assert.Equal(beforeContentSha256, afterReport.ContentSha256);
                Assert.Equal(AuditReportService.ComputeCanonicalContentSha256(built, qmId), afterReport.ContentSha256);
                Assert.Equal(beforeAuditChkId, afterAudit.InstitutionalChecklistId);
                Assert.Equal(beforeGateStatus, afterGate.AuthorizationStatus);
                Assert.Equal("MUTATED-REF-999", afterGate.ProgrammeReferenceCode);
                Assert.Equal("Mutated Authority", afterGate.IssuingAuthority);
                Assert.Equal("Mutated Title", afterGate.DocumentTitle);
                Assert.Equal("DOC-MUTATED-999", afterGate.SourceDocumentId);
            }

            // Also verify all 7 live gate field mutations (including AuthorizationStatus, CycleLabel, ProvenanceStatus) in InMemoryIsoDbContext
            using (var spRead = BuildProvider(root))
            using (var scope = spRead.CreateScope())
            {
                var jsonDb = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                using var memDb = new InMemoryIsoDbContext();
                memDb.Users.Add(await jsonDb.Users.AsNoTracking().SingleAsync(u => u.Id == qmId));
                memDb.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
                memDb.OrganizationalUnits.Add(await jsonDb.OrganizationalUnits.AsNoTracking().SingleAsync(u => u.Id == unitId));
                memDb.IsoStandards.Add(await jsonDb.IsoStandards.AsNoTracking().SingleAsync(s => s.Id == stdId));
                memDb.Audits.Add(await jsonDb.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId));
                memDb.OfficialAuditReports.Add(await jsonDb.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditId));
                var memGate = await jsonDb.AuditAuthorizationGates.AsNoTracking().SingleAsync(g => g.AuditId == auditId);
                memGate.AuthorizationStatus = AuditAuthorizationGatePolicy.StatusPending;
                memGate.ProgrammeReferenceCode = "MEM-MUTATED-REF";
                memGate.CycleLabel = "2099/2100";
                memGate.ProvenanceStatus = AuditAuthorizationGatePolicy.ProvenanceUnverified;
                memGate.IssuingAuthority = "Mem Mutated Authority";
                memGate.DocumentTitle = "Mem Mutated Title";
                memGate.SourceDocumentId = "MEM-DOC-MUTATED";
                memDb.AuditAuthorizationGates.Add(memGate);
                await memDb.SaveChangesAsync();

                var memSvc = CreateInMemoryReportService(memDb);
                var memBuilt = await memSvc.BuildOfficialReportAsync(auditId, qmId);
                var memPreview = await memSvc.PreviewOfficialReportAsync(auditId, null, qmId);
                var memPdf = await memSvc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, qmId);
                var memDocx = await memSvc.ExportOfficialReportAsync(auditId, "docx", ReportExportLanguage.En, qmId);

                Assert.Equal(gate.AuthorizationStatus, memBuilt.Section1GeneralInfo.AuthorizationGateStatus);
                Assert.Equal(gate.ProgrammeReferenceCode, memBuilt.Section1GeneralInfo.AuthorizationProgrammeRef);
                Assert.Equal(gate.CycleLabel, memBuilt.Section1GeneralInfo.AuthorizationCycleLabel);
                Assert.Equal(gate.ProvenanceStatus, memBuilt.Section1GeneralInfo.AuthorizationProvenanceStatus);
                Assert.Equal(gate.IssuingAuthority, memBuilt.Section1GeneralInfo.AuthorizationIssuingAuthority);
                Assert.Equal(gate.DocumentTitle, memBuilt.Section1GeneralInfo.AuthorizationDocumentTitle);
                Assert.Equal(gate.SourceDocumentId, memBuilt.Section1GeneralInfo.AuthorizationSourceDocumentId);

                Assert.Equal(gate.AuthorizationStatus, memPreview.Section1GeneralInfo.AuthorizationGateStatus);
                Assert.Equal(gate.ProgrammeReferenceCode, memPreview.Section1GeneralInfo.AuthorizationProgrammeRef);
                Assert.Equal(gate.CycleLabel, memPreview.Section1GeneralInfo.AuthorizationCycleLabel);
                Assert.Equal(gate.ProvenanceStatus, memPreview.Section1GeneralInfo.AuthorizationProvenanceStatus);
                Assert.Equal(gate.IssuingAuthority, memPreview.Section1GeneralInfo.AuthorizationIssuingAuthority);
                Assert.Equal(gate.DocumentTitle, memPreview.Section1GeneralInfo.AuthorizationDocumentTitle);
                Assert.Equal(gate.SourceDocumentId, memPreview.Section1GeneralInfo.AuthorizationSourceDocumentId);

                Assert.NotEmpty(memPdf.Content);
                Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(memPdf.Content, 0, Math.Min(5, memPdf.Content.Length)));
                Assert.NotEmpty(memDocx.Content);
                var memDocxXml = ExtractDocxDocumentXml(memDocx.Content);
                Assert.Contains(gate.AuthorizationStatus, memDocxXml, StringComparison.Ordinal);
                Assert.Contains(gate.ProgrammeReferenceCode!, memDocxXml, StringComparison.Ordinal);
                Assert.Contains(gate.CycleLabel!, memDocxXml, StringComparison.Ordinal);
                Assert.Contains(gate.ProvenanceStatus!, memDocxXml, StringComparison.Ordinal);
                Assert.Contains(gate.IssuingAuthority!, memDocxXml, StringComparison.Ordinal);
                Assert.Contains(gate.DocumentTitle!, memDocxXml, StringComparison.Ordinal);
                Assert.Contains(gate.SourceDocumentId!, memDocxXml, StringComparison.Ordinal);
                Assert.DoesNotContain(AuditAuthorizationGatePolicy.StatusPending, memDocxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("MEM-MUTATED-REF", memDocxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("2099/2100", memDocxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("Mem Mutated Authority", memDocxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("Mem Mutated Title", memDocxXml, StringComparison.Ordinal);
                Assert.DoesNotContain("MEM-DOC-MUTATED", memDocxXml, StringComparison.Ordinal);

                var memAfterReport = await memDb.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == auditId);
                var memAfterAudit = await memDb.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId);
                var memAfterGate = await memDb.AuditAuthorizationGates.AsNoTracking().SingleAsync(g => g.AuditId == auditId);
                Assert.Equal(beforeSnapshotJson, memAfterReport.SnapshotPayloadJson);
                Assert.Equal(beforeContentSha256, memAfterReport.ContentSha256);
                Assert.Equal(AuditReportService.ComputeCanonicalContentSha256(memBuilt, qmId), memAfterReport.ContentSha256);
                Assert.Equal(beforeAuditChkId, memAfterAudit.InstitutionalChecklistId);
                Assert.Equal(AuditAuthorizationGatePolicy.StatusPending, memAfterGate.AuthorizationStatus);
                Assert.Equal("MEM-MUTATED-REF", memAfterGate.ProgrammeReferenceCode);
                Assert.Equal("2099/2100", memAfterGate.CycleLabel);
                Assert.Equal(AuditAuthorizationGatePolicy.ProvenanceUnverified, memAfterGate.ProvenanceStatus);
                Assert.Equal("Mem Mutated Authority", memAfterGate.IssuingAuthority);
                Assert.Equal("Mem Mutated Title", memAfterGate.DocumentTitle);
                Assert.Equal("MEM-DOC-MUTATED", memAfterGate.SourceDocumentId);
            }
        }

        // Test K: PDF Exporter Section 1 AuthorizationDocumentTitle sensitivity (and independence from AuthorizationSourceDocumentId)
        [Fact]
        public async Task TestK_PdfExport_ChangesOutputWhenOnlyAuthorizationDocumentTitleChanges()
        {
            var root = CreateTempRoot();
            var (qmId, _, _, _, auditId) = await SeedAndFinalizeRealAuditAsync(root);

            OfficialAuditReportDto baseDto;
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var svc = CreateReportService(scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                baseDto = await svc.BuildOfficialReportAsync(auditId, qmId);
            }

            var cloneJson = JsonSerializer.Serialize(baseDto);
            var modifiedDto = JsonSerializer.Deserialize<OfficialAuditReportDto>(cloneJson)!;
            modifiedDto.Section1GeneralInfo.AuthorizationDocumentTitle = "Different Authorization Decree 2027";

            foreach (var lang in new[] { ReportExportLanguage.En, ReportExportLanguage.Ar })
            {
                var pdf1 = OfficialAuditReportPdfExporter.Generate(baseDto, lang);
                var pdf2 = OfficialAuditReportPdfExporter.Generate(modifiedDto, lang);

                Assert.NotEmpty(pdf1);
                Assert.NotEmpty(pdf2);
                Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf1, 0, Math.Min(5, pdf1.Length)));
                Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf2, 0, Math.Min(5, pdf2.Length)));
                Assert.False(pdf1.AsSpan().SequenceEqual(pdf2));
            }

            // Also verify rendering is independent of AuthorizationSourceDocumentId / AuthorizationIssuingAuthority
            var noSrcDto1 = JsonSerializer.Deserialize<OfficialAuditReportDto>(cloneJson)!;
            noSrcDto1.Section1GeneralInfo.AuthorizationSourceDocumentId = null;
            noSrcDto1.Section1GeneralInfo.AuthorizationIssuingAuthority = null;
            noSrcDto1.Section1GeneralInfo.AuthorizationDocumentTitle = null;

            var noSrcDto2 = JsonSerializer.Deserialize<OfficialAuditReportDto>(cloneJson)!;
            noSrcDto2.Section1GeneralInfo.AuthorizationSourceDocumentId = null;
            noSrcDto2.Section1GeneralInfo.AuthorizationIssuingAuthority = null;
            noSrcDto2.Section1GeneralInfo.AuthorizationDocumentTitle = "Standalone Title Without Source Doc";

            var pdfFallback = OfficialAuditReportPdfExporter.Generate(noSrcDto1, ReportExportLanguage.En);
            var pdfWithTitle = OfficialAuditReportPdfExporter.Generate(noSrcDto2, ReportExportLanguage.En);
            Assert.NotEmpty(pdfFallback);
            Assert.NotEmpty(pdfWithTitle);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfFallback, 0, Math.Min(5, pdfFallback.Length)));
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfWithTitle, 0, Math.Min(5, pdfWithTitle.Length)));
            Assert.False(pdfFallback.AsSpan().SequenceEqual(pdfWithTitle));
        }
    }
}
