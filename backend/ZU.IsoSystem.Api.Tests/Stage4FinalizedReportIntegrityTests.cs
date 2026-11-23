using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    }
}
