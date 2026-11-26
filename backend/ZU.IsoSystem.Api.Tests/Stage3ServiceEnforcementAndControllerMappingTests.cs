using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Controllers;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class Stage3ServiceEnforcementAndControllerMappingTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage3-test-{Guid.NewGuid():N}");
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

        private sealed record DualCatalogSeed(
            Guid QmId,
            Guid UnitId,
            Guid StdId,
            Guid V1ChecklistId,
            Guid V1DomainId,
            Guid V1QuestionId,
            Guid V1EvidenceItemId,
            Guid V2ChecklistId,
            Guid V2DomainId,
            Guid V2QuestionId,
            Guid V2EvidenceItemId,
            Guid EvidenceDocumentId,
            Guid EvidenceVersionId);

        private static async Task<DualCatalogSeed> SeedDualCatalogScenarioAsync(
            ServiceProvider sp,
            bool v1Active = false,
            bool v2Active = true,
            bool includeV2 = true)
        {
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

            var qmId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var v1ChkId = Guid.NewGuid();
            var v1DomId = Guid.NewGuid();
            var v1QId = Guid.NewGuid();
            var v1EvId = Guid.NewGuid();
            var v2ChkId = Guid.NewGuid();
            var v2DomId = Guid.NewGuid();
            var v2QId = Guid.NewGuid();
            var v2EvId = Guid.NewGuid();
            var docId = Guid.NewGuid();
            var verId = Guid.NewGuid();

            db.Users.Add(new User { Id = qmId, Username = $"qm_{qmId:N}".Substring(0, 16), Email = $"qm_{qmId:N}@zu.edu.jo", FullNameAr = "مدير الجودة", FullNameEn = "Quality Manager", IsActive = true });
            db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = QualityManagerAuthorizationGuard.QualityManagerRole });
            db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "المركز الصحي", NameEn = "Health Center", UnitType = "Unit", IsActive = true });
            db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آيزو 21001", TitleEn = "ISO 21001", VersionYear = 2025, IsActive = true });
            db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });

            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = v1ChkId,
                ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK",
                Version = "1.0",
                TitleAr = "الكتاب الرسمي V1",
                TitleEn = "Official Book V1",
                SourceFormCode = "ZU-V1",
                Status = "Approved",
                IsActive = v1Active,
                PublishedAtUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
            db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
            {
                Id = v1DomId,
                ChecklistId = v1ChkId,
                DomainCode = "H01",
                DomainScope = "UnitSpecific",
                ApplicableUnitCode = "HEALTH_CENTER",
                SequenceOrder = 1,
                TitleAr = "مجال V1",
                TitleEn = "Domain V1"
            });
            db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
            {
                Id = v1QId,
                DomainId = v1DomId,
                QuestionCode = "V1-Q01",
                SequenceInDomain = 1,
                SequenceGlobal = 1,
                QuestionTextAr = "سؤال V1",
                QuestionTextEn = "Question V1"
            });
            db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem
            {
                Id = v1EvId,
                DomainId = v1DomId,
                EvidenceCode = "V1-EV01",
                SequenceInDomain = 1,
                EvidenceNameAr = "دليل V1",
                EvidenceNameEn = "Evidence V1"
            });
            db.InstitutionalQuestionRequiredEvidences.Add(new InstitutionalQuestionRequiredEvidence
            {
                Id = Guid.NewGuid(),
                QuestionId = v1QId,
                RequiredEvidenceItemId = v1EvId,
                DisplayOrder = 1
            });

            if (includeV2)
            {
                db.InstitutionalChecklists.Add(new InstitutionalChecklist
                {
                    Id = v2ChkId,
                    ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK",
                    Version = "2.0",
                    TitleAr = "الكتاب الرسمي V2",
                    TitleEn = "Official Book V2",
                    SourceFormCode = "ZU-V2",
                    Status = "Approved",
                    IsActive = v2Active,
                    PublishedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                });
                db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
                {
                    Id = v2DomId,
                    ChecklistId = v2ChkId,
                    DomainCode = "H01",
                    DomainScope = "UnitSpecific",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    SequenceOrder = 1,
                    TitleAr = "مجال V2",
                    TitleEn = "Domain V2"
                });
                db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
                {
                    Id = v2QId,
                    DomainId = v2DomId,
                    QuestionCode = "V2-Q01",
                    SequenceInDomain = 1,
                    SequenceGlobal = 1,
                    QuestionTextAr = "سؤال V2",
                    QuestionTextEn = "Question V2"
                });
                db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem
                {
                    Id = v2EvId,
                    DomainId = v2DomId,
                    EvidenceCode = "V2-EV01",
                    SequenceInDomain = 1,
                    EvidenceNameAr = "دليل V2",
                    EvidenceNameEn = "Evidence V2"
                });
                db.InstitutionalQuestionRequiredEvidences.Add(new InstitutionalQuestionRequiredEvidence
                {
                    Id = Guid.NewGuid(),
                    QuestionId = v2QId,
                    RequiredEvidenceItemId = v2EvId,
                    DisplayOrder = 1
                });
            }

            db.EvidenceDocuments.Add(new EvidenceDocument
            {
                Id = docId,
                OrganizationalUnitId = unitId,
                DocumentCode = "HC-DOC-01",
                Title = "Shared Evidence",
                Category = "ChecklistEvidence",
                IsActive = true
            });
            db.EvidenceVersions.Add(new EvidenceVersion
            {
                Id = verId,
                EvidenceDocumentId = docId,
                AuditId = null,
                VersionNumber = 1,
                StoragePath = "/hc_doc.pdf",
                MimeType = "application/pdf",
                FileSizeBytes = 1024,
                Sha256Hash = new string('a', 64),
                LifecycleStatus = "Active",
                TechnicalValidationStatus = "Passed",
                FileSecurityScanStatus = "Passed",
                ScannerIdentity = "ClamAV-Test",
                ScannerName = "ClamAV",
                ScannerEngineVersion = "1.0.0",
                ScanReportCorrelationId = "scan-1",
                SecurityScannedAtUtc = DateTime.UtcNow,
                ScannedFileSha256 = new string('a', 64),
                UploadedByUserId = qmId,
                UploadedAtUtc = DateTime.UtcNow,
                RevisionReason = "Seed"
            });

            await db.SaveChangesAsync();
            return new DualCatalogSeed(qmId, unitId, stdId, v1ChkId, v1DomId, v1QId, v1EvId, v2ChkId, v2DomId, v2QId, v2EvId, docId, verId);
        }

        private static Audit CreateReadyAudit(Guid unitId, Guid stdId, Guid? checklistId, Guid qmId) => new()
        {
            Id = Guid.NewGuid(),
            OrganizationalUnitId = unitId,
            IsoStandardId = stdId,
            InstitutionalChecklistId = checklistId,
            CurrentStatus = "Ready",
            StartDate = DateTime.UtcNow.AddDays(-2),
            EndDate = DateTime.UtcNow.AddDays(5),
            LeadAuditorUserId = qmId
        };

        private static AuditAuthorizationGate MakeAuthorizedGate(Guid auditId, Guid userId) => new()
        {
            Id = Guid.NewGuid(),
            AuditId = auditId,
            AuthorizationStatus = AuditAuthorizationGatePolicy.StatusAuthorized,
            ProvenanceStatus = AuditAuthorizationGatePolicy.ProvenanceQmAttestedWithSupportingDocument,
            CycleLabel = "2026/2027",
            ApplicableUnitCode = "HEALTH_CENTER",
            ProgrammeReferenceCode = "ZU-PRG-2026-STG3",
            HistoricalReferenceCode = "TOP-0365",
            AuthorizedByUserId = userId,
            AuthorizedAtUtc = new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc),
            IssuingAuthority = "Presidency",
            DocumentTitle = "Authorization Decree",
            IssueDate = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
            SourceDocumentId = "DOC-STG3-1",
            SourceDocumentSha256 = new string('f', 64),
            AttestedByUserId = userId,
            AttestedAtUtc = new DateTime(2026, 2, 11, 0, 0, 0, DateTimeKind.Utc),
            AttestationStatement = "Verified by QM",
            RevisionNumber = 1,
            UpdatedAtUtc = new DateTime(2026, 2, 11, 0, 0, 0, DateTimeKind.Utc)
        };

        private static string BuildCompleteReportSnapshotJson(Guid auditId, Guid checklistId, string checklistVersion)
        {
            var sha = new string('c', 64);
            var dto = new OfficialAuditReportDto
            {
                ReportNumber = "ZU-HC-2026-STG3",
                ReportStatus = "Finalized",
                GeneratedAtUtc = new DateTime(2026, 3, 1, 10, 30, 0, DateTimeKind.Utc),
                Audit = new AuditDetailDto { Id = auditId, OrganizationalUnitCode = "HEALTH_CENTER", CurrentStatus = "ReadyForClosure" },
                SectionsCatalog = new[] { new ReportSectionDescriptor { SectionNumber = 1, Key = "s1", TitleAr = "معلومات", TitleEn = "Info" } },
                Section1GeneralInfo = new ReportSection1GeneralInfoDto { ReportNumber = "ZU-HC-2026-STG3", AuditedEntityCode = "HEALTH_CENTER", AuditedEntityAr = "المركز", AuditedEntityEn = "HC", CurrentAuditStatus = "ReadyForClosure" },
                Section2AuditScope = new ReportSection2AuditScopeDto { ScopeNarrativeAr = "نطاق", ScopeNarrativeEn = "Scope" },
                Section3Methodology = new ReportSection3MethodologyDto { ExecutionTraceSummaryAr = "منهجية", ExecutionTraceSummaryEn = "Methodology" },
                Section8OverallAssessment = new ReportSection8OverallAssessmentDto { ComplianceLevelAr = "مقبول", ComplianceLevelEn = "Acceptable" },
                Section9Conclusion = new ReportSection9ConclusionDto { ConclusionAr = "خلاصة", ConclusionEn = "Conclusion" },
                Section10Approvals = new ReportSection10ApprovalsDto
                {
                    ContentSha256 = sha,
                    Signatures = new List<ReportSignatureRowDto> { new() { RoleAr = "مدير الجودة", RoleEn = "QM", NameAr = "QM", NameEn = "QM" } }
                },
                ChecklistAppendix = new ReportChecklistAppendixDto { ChecklistId = checklistId, ChecklistVersion = checklistVersion }
            };
            return JsonSerializer.Serialize(dto, JsonEntitySerializer.SerializerOptions);
        }

        // =====================================================================
        // Group A: Audit-Bound Checklist Resolution (13 cases)
        // =====================================================================

        [Fact]
        public async Task GroupA_BoundAndLegacyArtifactResolution_ReadOnlyAndRepeatable_InJsonStore()
        {
            var root = CreateTempRoot();
            DualCatalogSeed seed;
            Guid boundV1AuditId, assAuditId, obsAuditId, linkAuditId, fLinkAuditId, findingAuditId, finRptAuditId, zeroArtifactMultiAuditId;
            using (var sp = BuildProvider(root))
            {
                seed = await SeedDualCatalogScenarioAsync(sp, v1Active: false, v2Active: true, includeV2: true);
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

                // 1. Bound V1 while V2 is active (with DraftPreview report referencing nothing / or even if preview exists)
                var a1 = CreateReadyAudit(seed.UnitId, seed.StdId, seed.V1ChecklistId, seed.QmId);
                boundV1AuditId = a1.Id;
                db.Audits.Add(a1);
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = a1.Id,
                    ReportNumber = "PREV-1",
                    ReportStatus = "DraftPreview",
                    ChecklistId = seed.V2ChecklistId,
                    ChecklistVersion = "2.0",
                    ContentSha256 = new string('e', 64),
                    SnapshotPayloadJson = "{}"
                });

                // 2. Assessment-only legacy unbound audit
                var a2 = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                assAuditId = a2.Id;
                db.Audits.Add(a2);
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment
                {
                    Id = Guid.NewGuid(),
                    AuditId = a2.Id,
                    ChecklistId = seed.V1ChecklistId,
                    ChecklistVersion = "1.0",
                    QuestionId = seed.V1QuestionId,
                    AssessmentStatus = "مطابق"
                });

                // 3. Observation-only legacy unbound audit
                var a3 = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                obsAuditId = a3.Id;
                db.Audits.Add(a3);
                db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation
                {
                    Id = Guid.NewGuid(),
                    AuditId = a3.Id,
                    RequiredEvidenceItemId = seed.V1EvidenceItemId,
                    SlotCondition = "Verified",
                    UpdatedByUserId = seed.QmId,
                    UpdatedAtUtc = DateTime.UtcNow
                });

                // 4. Evidence-link-only legacy unbound audit
                var a4 = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                linkAuditId = a4.Id;
                db.Audits.Add(a4);
                db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink
                {
                    Id = Guid.NewGuid(),
                    AuditId = a4.Id,
                    RequiredEvidenceItemId = seed.V1EvidenceItemId,
                    EvidenceDocumentId = seed.EvidenceDocumentId,
                    EvidenceVersionId = seed.EvidenceVersionId,
                    IsActive = true,
                    LinkedByUserId = seed.QmId,
                    LinkedAtUtc = DateTime.UtcNow
                });

                // 5. Finding-link-only legacy unbound audit
                var a5 = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                fLinkAuditId = a5.Id;
                db.Audits.Add(a5);
                var f5 = new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = a5.Id,
                    IsoRequirementId = null,
                    ChecklistQuestionId = null,
                    FindingType = "Observation",
                    Description = "Finding linked via AuditChecklistFindingLink only.",
                    Status = "Open",
                    LoggedByUserId = seed.QmId,
                    LoggedAtUtc = DateTime.UtcNow,
                    ResponseDueDate = DateTime.UtcNow.AddDays(30)
                };
                db.AuditFindings.Add(f5);
                db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink
                {
                    Id = Guid.NewGuid(),
                    AuditId = a5.Id,
                    QuestionId = seed.V1QuestionId,
                    AuditFindingId = f5.Id,
                    LinkedByUserId = seed.QmId,
                    LinkedAtUtc = DateTime.UtcNow
                });

                // 6. AuditFinding.ChecklistQuestionId-only legacy unbound audit
                var a6 = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                findingAuditId = a6.Id;
                db.Audits.Add(a6);
                db.AuditFindings.Add(new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = a6.Id,
                    IsoRequirementId = null,
                    ChecklistQuestionId = seed.V1QuestionId,
                    FindingType = "NonConformance",
                    Description = "Finding linked directly via ChecklistQuestionId.",
                    Status = "Open",
                    LoggedByUserId = seed.QmId,
                    LoggedAtUtc = DateTime.UtcNow,
                    ResponseDueDate = DateTime.UtcNow.AddDays(30)
                });

                // 7. Finalized report metadata-only legacy unbound audit
                var a7 = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                finRptAuditId = a7.Id;
                db.Audits.Add(a7);
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(a7.Id, seed.QmId));

                // 12. Unbound zero-artifact audit in multi-catalogue store
                var a12 = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                zeroArtifactMultiAuditId = a12.Id;
                db.Audits.Add(a12);

                await db.SaveChangesAsync();

                a7.CurrentStatus = "ReadyForClosure";
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = a7.Id,
                    ReportNumber = "ZU-HC-2026-STG3",
                    ReportStatus = "Finalized",
                    ChecklistId = seed.V1ChecklistId,
                    ChecklistVersion = "1.0",
                    ContentSha256 = new string('c', 64),
                    SnapshotPayloadJson = BuildCompleteReportSnapshotJson(a7.Id, seed.V1ChecklistId, "1.0")
                });
                await db.SaveChangesAsync();
            }

            // Read & verify with fresh ServiceProvider (proves 1,2,3,4,5,6,7,12 & 13 zero writes + repeatable)
            using (var freshSp = BuildProvider(root))
            using (var scope = freshSp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(db);

                var ws1 = await svc.GetAuditChecklistWorkspaceAsync(boundV1AuditId);
                Assert.Equal(seed.V1ChecklistId, ws1.ChecklistId);
                Assert.Equal("1.0", ws1.ChecklistVersion);

                foreach (var legacyId in new[] { assAuditId, obsAuditId, linkAuditId, fLinkAuditId, findingAuditId, finRptAuditId })
                {
                    var res1 = await svc.EvaluateAuditChecklistResolutionAsync(legacyId);
                    var res2 = await svc.EvaluateAuditChecklistResolutionAsync(legacyId);
                    Assert.Equal(AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS, res1.Outcome);
                    Assert.Equal(res1.Checklist!.Id, res2.Checklist!.Id);
                    Assert.Equal(seed.V1ChecklistId, res1.Checklist.Id);

                    var ws = await svc.GetAuditChecklistWorkspaceAsync(legacyId);
                    Assert.Equal(seed.V1ChecklistId, ws.ChecklistId);

                    // Verify zero mutations (Audit.InstitutionalChecklistId remains null)
                    var persisted = await db.Audits.AsNoTracking().SingleAsync(a => a.Id == legacyId);
                    Assert.Null(persisted.InstitutionalChecklistId);
                }

                // Case 12: Multi-catalogue unbound zero-artifact fails closed
                var zeroRes = await svc.EvaluateAuditChecklistResolutionAsync(zeroArtifactMultiAuditId);
                Assert.Equal(AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED, zeroRes.Outcome);
                Assert.Equal("LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE", zeroRes.ErrorCode);

                var ex12 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.GetAuditChecklistWorkspaceAsync(zeroArtifactMultiAuditId));
                Assert.Equal("LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE", ex12.ErrorCode);
            }
        }

        [Fact]
        public async Task GroupA_SoleV1Rule_WorksForUnboundZeroArtifactAudit()
        {
            var root = CreateTempRoot();
            DualCatalogSeed seed;
            Guid auditId;
            using (var sp = BuildProvider(root))
            {
                seed = await SeedDualCatalogScenarioAsync(sp, v1Active: true, v2Active: false, includeV2: false);
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var a = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                auditId = a.Id;
                db.Audits.Add(a);
                await db.SaveChangesAsync();
            }

            using (var freshSp = BuildProvider(root))
            using (var freshScope = freshSp.CreateScope())
            {
                var freshDb = freshScope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(freshDb);

                var res = await svc.EvaluateAuditChecklistResolutionAsync(auditId);
                Assert.Equal(AuditChecklistResolutionOutcome.RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE, res.Outcome);
                Assert.Equal(seed.V1ChecklistId, res.Checklist!.Id);

                var ws = await svc.GetAuditChecklistWorkspaceAsync(auditId);
                Assert.Equal(seed.V1ChecklistId, ws.ChecklistId);
                Assert.Null((await freshDb.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId)).InstitutionalChecklistId);
            }
        }

        [Fact]
        public async Task GroupA_VersionMismatch_MissingChild_AndConflictingReferences_FailClosedInService()
        {
            // Uses InMemoryIsoDbContext to construct corrupted historical states bypassing commit-time validator
            // Case 8: Assessment version mismatch
            await using (var db = new InMemoryIsoDbContext())
            {
                var svc = new InstitutionalChecklistService(db);
                var qmId = Guid.NewGuid();
                var unitId = Guid.NewGuid();
                var chkId = Guid.NewGuid();
                var domId = Guid.NewGuid();
                var qId = Guid.NewGuid();
                var auditId = Guid.NewGuid();

                db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
                db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "C", Version = "1.0", Status = "Approved", IsActive = true });
                db.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = domId, ChecklistId = chkId, DomainCode = "D1", DomainScope = "Shared" });
                db.Store.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = qId, DomainId = domId, QuestionCode = "Q1" });
                db.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = null, CurrentStatus = "Ready", LeadAuditorUserId = qmId });
                db.Store.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = auditId, ChecklistId = chkId, ChecklistVersion = "2.0", QuestionId = qId, AssessmentStatus = "مطابق" });
                db.Store.FixupNavigations();

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.GetAuditChecklistWorkspaceAsync(auditId));
                Assert.Equal("CHECKLIST_VERSION_MISMATCH", ex.ErrorCode);
            }

            // Case 9: Missing child (question deleted/missing)
            await using (var db = new InMemoryIsoDbContext())
            {
                var svc = new InstitutionalChecklistService(db);
                var unitId = Guid.NewGuid();
                var chkId = Guid.NewGuid();
                var auditId = Guid.NewGuid();

                db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
                db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "C", Version = "1.0", Status = "Approved", IsActive = true });
                db.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready" });
                db.Store.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = auditId, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = Guid.NewGuid(), AssessmentStatus = "مطابق" });
                db.Store.FixupNavigations();

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.GetAuditChecklistWorkspaceAsync(auditId));
                Assert.Equal("CHECKLIST_CHILD_MISSING", ex.ErrorCode);
            }

            // Case 10: Multiple distinct checklist IDs conflict
            await using (var db = new InMemoryIsoDbContext())
            {
                var svc = new InstitutionalChecklistService(db);
                var unitId = Guid.NewGuid();
                var chk1Id = Guid.NewGuid();
                var chk2Id = Guid.NewGuid();
                var dom2Id = Guid.NewGuid();
                var ev2Id = Guid.NewGuid();
                var auditId = Guid.NewGuid();

                db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
                db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk1Id, ChecklistCode = "C1", Version = "1.0", Status = "Approved", IsActive = false });
                db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk2Id, ChecklistCode = "C2", Version = "2.0", Status = "Approved", IsActive = true });
                db.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom2Id, ChecklistId = chk2Id, DomainCode = "D2", DomainScope = "Shared" });
                db.Store.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = ev2Id, DomainId = dom2Id, EvidenceCode = "E2" });
                db.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = chk1Id, CurrentStatus = "Ready" });
                db.Store.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = auditId, RequiredEvidenceItemId = ev2Id, SlotCondition = "Verified" });
                db.Store.FixupNavigations();

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.GetAuditChecklistWorkspaceAsync(auditId));
                Assert.Equal("CHECKLIST_BINDING_CONFLICT", ex.ErrorCode);
            }
        }

        // =====================================================================
        // Group B: Six Checklist Write Paths + Recommendation Cross-Version Guards
        // =====================================================================

        [Fact]
        public async Task GroupB_AllWritePaths_RejectForeignVersionArtifacts_WithZeroPartialMutations()
        {
            var root = CreateTempRoot();
            DualCatalogSeed seed;
            Guid v1AuditId, existingFindingId;

            using (var sp = BuildProvider(root))
            {
                seed = await SeedDualCatalogScenarioAsync(sp, v1Active: false, v2Active: true, includeV2: true);
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var a = CreateReadyAudit(seed.UnitId, seed.StdId, seed.V1ChecklistId, seed.QmId);
                v1AuditId = a.Id;
                db.Audits.Add(a);
                var f = new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = v1AuditId,
                    IsoRequirementId = null,
                    ChecklistQuestionId = null,
                    FindingType = "Observation",
                    Description = "Standalone finding to test cross-version linking.",
                    Status = "Open",
                    LoggedByUserId = seed.QmId,
                    LoggedAtUtc = DateTime.UtcNow,
                    ResponseDueDate = DateTime.UtcNow.AddDays(30)
                };
                existingFindingId = f.Id;
                db.AuditFindings.Add(f);
                await db.SaveChangesAsync();
            }

            // Test 1, 2, 3, 5, 6, 7 against real JsonIsoDbContext
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(db);

                var ex1 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.UpdateQuestionAssessmentAsync(v1AuditId, seed.V2QuestionId, new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "مطابق" }, seed.QmId));
                Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", ex1.ErrorCode);

                var ex2 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.UpdateEvidenceSlotObservationAsync(v1AuditId, seed.V2EvidenceItemId, new UpdateChecklistEvidenceObservationRequest { SlotCondition = "Verified" }, seed.QmId));
                Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", ex2.ErrorCode);

                var ex3 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.LinkEvidenceToSlotAsync(v1AuditId, seed.V2EvidenceItemId, new LinkChecklistEvidenceRequest { EvidenceVersionId = seed.EvidenceVersionId }, seed.QmId));
                Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", ex3.ErrorCode);

                var ex5 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.CreateFindingForQuestionAsync(v1AuditId, seed.V2QuestionId, new CreateChecklistQuestionFindingRequest { FindingType = "Observation", Description = "Valid description length 12345." }, seed.QmId));
                Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", ex5.ErrorCode);

                var ex6 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.LinkExistingFindingToQuestionAsync(v1AuditId, seed.V2QuestionId, new LinkExistingFindingToChecklistQuestionRequest { FindingId = existingFindingId }, seed.QmId));
                Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", ex6.ErrorCode);

                var ex7 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.AddReportRecommendationAsync(v1AuditId, new CreateOfficialReportRecommendationRequest { ChecklistQuestionId = seed.V2QuestionId, RecommendationAr = "توصية عبر نسخة خاطئة." }, seed.QmId));
                Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", ex7.ErrorCode);
            }

            // Fresh provider confirms zero partial mutations on disk
            using (var freshSp = BuildProvider(root))
            using (var scope = freshSp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                Assert.Empty(await db.AuditChecklistAssessments.Where(x => x.AuditId == v1AuditId).ToListAsync());
                Assert.Empty(await db.AuditChecklistEvidenceSlotObservations.Where(x => x.AuditId == v1AuditId).ToListAsync());
                Assert.Empty(await db.AuditChecklistEvidenceLinks.Where(x => x.AuditId == v1AuditId).ToListAsync());
                Assert.Empty(await db.AuditChecklistFindingLinks.Where(x => x.AuditId == v1AuditId).ToListAsync());
                Assert.Empty(await db.OfficialAuditReportRecommendations.Where(x => x.AuditId == v1AuditId).ToListAsync());
                Assert.Single(await db.AuditFindings.Where(x => x.AuditId == v1AuditId).ToListAsync());
            }

            // Test 4: DeactivateEvidenceLinkAsync with foreign link belonging to V2 on a V1-bound audit
            await using (var memDb = new InMemoryIsoDbContext())
            {
                var svc = new InstitutionalChecklistService(memDb);
                var qmId = Guid.NewGuid();
                var unitId = Guid.NewGuid();
                var chk1Id = Guid.NewGuid();
                var chk2Id = Guid.NewGuid();
                var dom2Id = Guid.NewGuid();
                var ev2Id = Guid.NewGuid();
                var auditId = Guid.NewGuid();
                var foreignLinkId = Guid.NewGuid();

                memDb.Store.Users.Add(new User { Id = qmId, Username = "qm", Email = "qm@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
                memDb.Store.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = QualityManagerAuthorizationGuard.QualityManagerRole });
                memDb.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
                memDb.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk1Id, ChecklistCode = "C1", Version = "1.0", Status = "Approved", IsActive = false });
                memDb.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk2Id, ChecklistCode = "C2", Version = "2.0", Status = "Approved", IsActive = true });
                memDb.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom2Id, ChecklistId = chk2Id, DomainCode = "D2", DomainScope = "Shared" });
                memDb.Store.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = ev2Id, DomainId = dom2Id, EvidenceCode = "E2" });
                memDb.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = chk1Id, CurrentStatus = "Ready" });
                memDb.Store.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink
                {
                    Id = foreignLinkId,
                    AuditId = auditId,
                    RequiredEvidenceItemId = ev2Id,
                    EvidenceDocumentId = Guid.NewGuid(),
                    EvidenceVersionId = Guid.NewGuid(),
                    IsActive = true,
                    LinkedByUserId = qmId
                });
                memDb.Store.FixupNavigations();

                var ex4 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.DeactivateEvidenceLinkAsync(auditId, foreignLinkId, qmId));
                Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", ex4.ErrorCode);
                Assert.True(memDb.Store.AuditChecklistEvidenceLinks.Single(l => l.Id == foreignLinkId).IsActive);
            }
        }

        // =====================================================================
        // Group C: Finalized & Closed Lifecycle Freeze Across All 9 Write Methods
        // =====================================================================

        [Fact]
        public async Task GroupC_FinalizedAndClosedFreeze_BlocksAll9WriteMethods_PreservesReadsAndClosure()
        {
            var root = CreateTempRoot();
            using var sp = BuildProvider(root);
            var seed = await SeedDualCatalogScenarioAsync(sp, v1Active: false, v2Active: true, includeV2: true);

            Guid auditId, linkId, findingId, recId;
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(db);

                var audit = CreateReadyAudit(seed.UnitId, seed.StdId, seed.V1ChecklistId, seed.QmId);
                auditId = audit.Id;
                db.Audits.Add(audit);
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = auditId, FromStatus = "None", ToStatus = "Ready", TriggeredByUserId = seed.QmId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init" });
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, seed.QmId));

                var standaloneFinding = new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    IsoRequirementId = null,
                    ChecklistQuestionId = null,
                    FindingType = "Observation",
                    Description = "Pre-finalization finding for freeze tests.",
                    Status = "Open",
                    LoggedByUserId = seed.QmId,
                    LoggedAtUtc = DateTime.UtcNow,
                    ResponseDueDate = DateTime.UtcNow.AddDays(30)
                };
                findingId = standaloneFinding.Id;
                db.AuditFindings.Add(standaloneFinding);
                await db.SaveChangesAsync();

                var slot = await svc.LinkEvidenceToSlotAsync(auditId, seed.V1EvidenceItemId, new LinkChecklistEvidenceRequest { EvidenceVersionId = seed.EvidenceVersionId }, seed.QmId);
                linkId = slot.LinkedEvidence.Single().LinkId;
                var rec = await svc.AddReportRecommendationAsync(auditId, new CreateOfficialReportRecommendationRequest { RecommendationAr = "توصية أولية قبل الاعتماد.", ChecklistQuestionId = seed.V1QuestionId }, seed.QmId);
                recId = rec.RecommendationId!.Value;

                // Move audit to ReadyForClosure & Finalize report
                var persistedAudit = await db.Audits.SingleAsync(a => a.Id == auditId);
                persistedAudit.CurrentStatus = "ReadyForClosure";
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ReportNumber = "ZU-HC-2026-STG3",
                    ReportStatus = "Finalized",
                    ChecklistId = seed.V1ChecklistId,
                    ChecklistVersion = "1.0",
                    ContentSha256 = new string('c', 64),
                    SnapshotPayloadJson = BuildCompleteReportSnapshotJson(auditId, seed.V1ChecklistId, "1.0")
                });
                await db.SaveChangesAsync();
            }

            async Task AssertAll9WriteMethodsRejectedAsync(string expectedErrorCode)
            {
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(db);

                var e1 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.UpdateQuestionAssessmentAsync(auditId, seed.V1QuestionId, new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "غير مطابق" }, seed.QmId));
                Assert.Equal(expectedErrorCode, e1.ErrorCode);

                var e2 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.UpdateEvidenceSlotObservationAsync(auditId, seed.V1EvidenceItemId, new UpdateChecklistEvidenceObservationRequest { SlotCondition = "Missing" }, seed.QmId));
                Assert.Equal(expectedErrorCode, e2.ErrorCode);

                var e3 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.LinkEvidenceToSlotAsync(auditId, seed.V1EvidenceItemId, new LinkChecklistEvidenceRequest { EvidenceVersionId = seed.EvidenceVersionId }, seed.QmId));
                Assert.Equal(expectedErrorCode, e3.ErrorCode);

                var e4 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.DeactivateEvidenceLinkAsync(auditId, linkId, seed.QmId));
                Assert.Equal(expectedErrorCode, e4.ErrorCode);

                var e5 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.CreateFindingForQuestionAsync(auditId, seed.V1QuestionId, new CreateChecklistQuestionFindingRequest { FindingType = "Observation", Description = "Post-freeze finding attempt 123." }, seed.QmId));
                Assert.Equal(expectedErrorCode, e5.ErrorCode);

                var e6 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.LinkExistingFindingToQuestionAsync(auditId, seed.V1QuestionId, new LinkExistingFindingToChecklistQuestionRequest { FindingId = findingId }, seed.QmId));
                Assert.Equal(expectedErrorCode, e6.ErrorCode);

                var e7 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.UpdateAuthorizationGateAsync(auditId, new UpdateAuditAuthorizationGateRequest { AuthorizationStatus = "DiagnosticPreAuditOnly", Notes = "Tamper" }, seed.QmId));
                Assert.Equal(expectedErrorCode, e7.ErrorCode);

                var e8 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.AddReportRecommendationAsync(auditId, new CreateOfficialReportRecommendationRequest { RecommendationAr = "توصية جديدة بعد التثبيت." }, seed.QmId));
                Assert.Equal(expectedErrorCode, e8.ErrorCode);

                var e9 = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.DeactivateReportRecommendationAsync(auditId, recId, seed.QmId));
                Assert.Equal(expectedErrorCode, e9.ErrorCode);

                // Reads remain allowed
                var ws = await svc.GetAuditChecklistWorkspaceAsync(auditId);
                Assert.Equal(seed.V1ChecklistId, ws.ChecklistId);
                Assert.NotNull(await svc.GetAuthorizationGateHistoryAsync(auditId));
                Assert.Single(await svc.GetReportRecommendationsAsync(auditId));
                Assert.NotNull(await svc.BuildReportAppendixAsync(auditId));
            }

            // Phase 1: Report Finalized (Audit is ReadyForClosure, not yet Closed)
            await AssertAll9WriteMethodsRejectedAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE");

            // Legitimate ReadyForClosure -> Closed transition succeeds after report finalization
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
                var auditSvc = new AuditService(db, compliance);
                var closed = await auditSvc.TransitionAuditAsync(auditId, new TransitionAuditRequest
                {
                    ToStatus = "Closed",
                    ClosureSummary = "Final legitimate closure after report finalization.",
                    FinalComplianceRating = "Compliant",
                    IdempotencyKey = $"CLOSE-{auditId:N}"
                }, seed.QmId);
                Assert.Equal("Closed", closed.Audit.CurrentStatus);
            }

            // Phase 2: Audit Closed
            await AssertAll9WriteMethodsRejectedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE");
        }

        // =====================================================================
        // Group D: Report Appendix Resolution & Edge Cases
        // =====================================================================

        [Fact]
        public async Task GroupD_BuildReportAppendix_RespectsBoundInactiveChecklist_FailsOnConflict_ReturnsNullIfCatalogueFree()
        {
            // 1. Bound inactive V1 while V2 is active builds V1 appendix
            var root1 = CreateTempRoot();
            DualCatalogSeed seed1;
            Guid auditId1;
            using (var sp1 = BuildProvider(root1))
            {
                seed1 = await SeedDualCatalogScenarioAsync(sp1, v1Active: false, v2Active: true, includeV2: true);
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var a = CreateReadyAudit(seed1.UnitId, seed1.StdId, seed1.V1ChecklistId, seed1.QmId);
                auditId1 = a.Id;
                db.Audits.Add(a);
                await db.SaveChangesAsync();
            }

            using (var freshSp = BuildProvider(root1))
            using (var freshScope = freshSp.CreateScope())
            {
                var svc = new InstitutionalChecklistService(freshScope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                var appendix = await svc.BuildReportAppendixAsync(auditId1);
                Assert.NotNull(appendix);
                Assert.Equal(seed1.V1ChecklistId, appendix!.ChecklistId);
                Assert.Equal("1.0", appendix.ChecklistVersion);
            }

            // 2. Catalogue-free fixture returns null
            var root2 = CreateTempRoot();
            Guid auditId2;
            using (var sp2 = BuildProvider(root2))
            {
                await sp2.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                Guid unitId = Guid.NewGuid(), stdId = Guid.NewGuid(), qmId = Guid.NewGuid();
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.Users.Add(new User { Id = qmId, Username = "qm_empty", Email = "qme@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                var a = CreateReadyAudit(unitId, stdId, null, qmId);
                auditId2 = a.Id;
                db.Audits.Add(a);
                await db.SaveChangesAsync();
            }

            using (var freshSp = BuildProvider(root2))
            using (var freshScope = freshSp.CreateScope())
            {
                var svc = new InstitutionalChecklistService(freshScope.ServiceProvider.GetRequiredService<JsonIsoDbContext>());
                Assert.Null(await svc.BuildReportAppendixAsync(auditId2));
            }

            // 3. Conflicting/missing reference fails closed on BuildReportAppendixAsync
            await using (var memDb = new InMemoryIsoDbContext())
            {
                var svc = new InstitutionalChecklistService(memDb);
                var unitId = Guid.NewGuid();
                var chkId = Guid.NewGuid();
                var auditId = Guid.NewGuid();

                memDb.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
                memDb.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "C", Version = "1.0", Status = "Approved", IsActive = true });
                memDb.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready" });
                memDb.Store.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink { Id = Guid.NewGuid(), AuditId = auditId, QuestionId = Guid.NewGuid(), AuditFindingId = Guid.NewGuid() });
                memDb.Store.FixupNavigations();

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildReportAppendixAsync(auditId));
                Assert.Equal("CHECKLIST_CHILD_MISSING", ex.ErrorCode);
            }
        }

        // =====================================================================
        // Group E: Controller & HTTP Endpoint Error Mapping
        // =====================================================================

        private sealed class ThrowingChecklistServiceStub : IInstitutionalChecklistService
        {
            public Func<Exception> ExceptionFactory { get; set; } = () => new InvalidOperationException("default");

            public Task<InstitutionalChecklistCatalogDto> GetActiveCatalogAsync(string? unitCode = null) => throw ExceptionFactory();
            public Task<AuditChecklistWorkspaceDto> GetAuditChecklistWorkspaceAsync(Guid auditId) => throw ExceptionFactory();
            public Task<AuditChecklistQuestionStateDto> UpdateQuestionAssessmentAsync(Guid auditId, Guid questionId, UpdateChecklistQuestionAssessmentRequest request, Guid callerUserId) => throw ExceptionFactory();
            public Task<AuditChecklistRequiredEvidenceSlotDto> UpdateEvidenceSlotObservationAsync(Guid auditId, Guid requiredEvidenceItemId, UpdateChecklistEvidenceObservationRequest request, Guid callerUserId) => throw ExceptionFactory();
            public Task<AuditChecklistRequiredEvidenceSlotDto> LinkEvidenceToSlotAsync(Guid auditId, Guid requiredEvidenceItemId, LinkChecklistEvidenceRequest request, Guid callerUserId) => throw ExceptionFactory();
            public Task DeactivateEvidenceLinkAsync(Guid auditId, Guid linkId, Guid callerUserId) => throw ExceptionFactory();
            public Task<AuditChecklistLinkedFindingDto> CreateFindingForQuestionAsync(Guid auditId, Guid questionId, CreateChecklistQuestionFindingRequest request, Guid callerUserId) => throw ExceptionFactory();
            public Task<AuditChecklistLinkedFindingDto> LinkExistingFindingToQuestionAsync(Guid auditId, Guid questionId, LinkExistingFindingToChecklistQuestionRequest request, Guid callerUserId) => throw ExceptionFactory();
            public Task<AuditAuthorizationGateDto> UpdateAuthorizationGateAsync(Guid auditId, UpdateAuditAuthorizationGateRequest request, Guid callerUserId) => throw ExceptionFactory();
            public Task<List<AuditAuthorizationGateEventDto>> GetAuthorizationGateHistoryAsync(Guid auditId) => throw ExceptionFactory();
            public Task<List<ReportRecommendationItemDto>> GetReportRecommendationsAsync(Guid auditId) => throw ExceptionFactory();
            public Task<ReportRecommendationItemDto> AddReportRecommendationAsync(Guid auditId, CreateOfficialReportRecommendationRequest request, Guid callerUserId) => throw ExceptionFactory();
            public Task DeactivateReportRecommendationAsync(Guid auditId, Guid recommendationId, Guid callerUserId) => throw ExceptionFactory();
            public Task<ReportChecklistAppendixDto?> BuildReportAppendixAsync(Guid auditId) => throw ExceptionFactory();
        }

        private sealed class AllowAllQmAuthzStub : IResourceAuthorizationService
        {
            private readonly Guid _qmId;
            public AllowAllQmAuthzStub(Guid qmId) => _qmId = qmId;

            public Task<CallerAccessContext> GetCallerContextAsync(Guid callerUserId, CancellationToken ct = default)
                => Task.FromResult(new CallerAccessContext
                {
                    UserId = _qmId,
                    IsActiveUser = true,
                    ActiveRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { QualityManagerAuthorizationGuard.QualityManagerRole }
                });

            public async Task<AuditReadAuthorizationResult> AuthorizeAuditReadAsync(Guid callerUserId, Guid auditId, CancellationToken ct = default)
                => new()
                {
                    AuditExists = true,
                    IsAllowed = true,
                    Caller = await GetCallerContextAsync(callerUserId, ct)
                };

            public Task<(bool PolicyExists, bool IsAllowed, CallerAccessContext Caller)> AuthorizePolicyReadAsync(Guid callerUserId, Guid policyId, CancellationToken ct = default)
                => throw new NotImplementedException();
            public Task<IReadOnlySet<Guid>> GetAllowedUnitIdsAsync(CallerAccessContext caller, CancellationToken ct = default)
                => throw new NotImplementedException();
            public Task<IReadOnlySet<string>> GetAllowedUnitCodesAsync(CallerAccessContext caller, CancellationToken ct = default)
                => throw new NotImplementedException();
            public Task<bool> IsLeadAuditorAssignedToUnitAsync(Guid callerUserId, Guid organizationalUnitId, CancellationToken ct = default)
                => Task.FromResult(false);
            public async Task<(bool IsAllowed, CallerAccessContext Caller, Guid? HealthCenterUnitId)> AuthorizeHealthCenterSubmissionAsync(Guid callerUserId, bool allowQualityManager, bool allowHealthCenterRep, CancellationToken ct = default)
                => (true, await GetCallerContextAsync(callerUserId, ct), null);
            public async Task<(bool IsAllowed, CallerAccessContext Caller, Guid? ResolvedUnitId)> AuthorizeUnitSubmissionAsync(Guid callerUserId, Guid? targetUnitId, bool allowQualityManager, bool allowUnitRep, CancellationToken ct = default)
                => (true, await GetCallerContextAsync(callerUserId, ct), targetUnitId);
        }

        [Fact]
        public async Task GroupE_ControllerActions_MapAllIntegrityAndDomainExceptionsSafely()
        {
            var qmId = Guid.NewGuid();
            var stubSvc = new ThrowingChecklistServiceStub();
            var controller = new InstitutionalChecklistController(stubSvc, new AllowAllQmAuthzStub(qmId))
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                        {
                            new Claim(ClaimTypes.NameIdentifier, qmId.ToString()),
                            new Claim(ClaimTypes.Role, QualityManagerAuthorizationGuard.QualityManagerRole)
                        }, "TestAuth"))
                    }
                }
            };

            var auditId = Guid.NewGuid();
            var qId = Guid.NewGuid();

            // 1. TransitionValidationException -> 409 preserving ErrorCode (on both write and read endpoints)
            stubSvc.ExceptionFactory = () => new TransitionValidationException("CHECKLIST_CROSS_VERSION_ARTIFACT", "Cross-version");
            var rTrWrite = await controller.UpdateQuestionAssessment(auditId, qId, new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "مطابق" });
            var cTrWrite = Assert.IsType<ConflictObjectResult>(rTrWrite.Result);
            Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", Assert.IsType<ErrorResponseDto>(cTrWrite.Value).ErrorCode);

            stubSvc.ExceptionFactory = () => new TransitionValidationException("LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE", "Unbound");
            var rTrRead = await controller.GetAuditChecklist(auditId);
            var cTrRead = Assert.IsType<ConflictObjectResult>(rTrRead.Result);
            Assert.Equal("LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE", Assert.IsType<ErrorResponseDto>(cTrRead.Value).ErrorCode);

            // 2. JsonStorageConstraintException (23503, 23505, 23514) -> 409 with ErrorCode & non-sensitive message
            foreach (var (sqlState, code) in new[] { ("23503", "AUDIT_CHECKLIST_FK_MISSING"), ("23505", "DUPLICATE_COMPOSITE_KEY"), ("23514", "POST_FINALIZATION_CHECKLIST_IMMUTABLE") })
            {
                stubSvc.ExceptionFactory = () => new JsonStorageConstraintException(sqlState, code, @"C:\secret\path\raw.json leak");
                var r = await controller.DeactivateEvidenceLink(auditId, Guid.NewGuid());
                var conflict = Assert.IsType<ConflictObjectResult>(r);
                var body = Assert.IsType<ErrorResponseDto>(conflict.Value);
                Assert.Equal(code, body.ErrorCode);
                Assert.DoesNotContain(@"C:\secret", body.Message);
            }

            // 3. Unexpected SQLSTATE -> safe 500 without leaking paths or raw JSON
            stubSvc.ExceptionFactory = () => new JsonStorageConstraintException("XX000", "INTERNAL_PANIC", @"C:\internal\state\audits.json");
            var r500 = await controller.UpdateQuestionAssessment(auditId, qId, new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "مطابق" });
            var obj500 = Assert.IsType<ObjectResult>(r500.Result);
            Assert.Equal(500, obj500.StatusCode);
            var err500 = Assert.IsType<ErrorResponseDto>(obj500.Value);
            Assert.Equal("STORAGE_CONSTRAINT_ERROR", err500.ErrorCode);
            Assert.DoesNotContain(@"C:\internal", err500.Message);

            // 4. Known checklist InvalidOperationException -> 409 NO_CATALOGUE_APPLICABLE
            stubSvc.ExceptionFactory = () => new InvalidOperationException("لا توجد قائمة تدقيق مؤسسية معتمدة ونشطة في قاعدة البيانات");
            var rInv = await controller.GetCatalog("HEALTH_CENTER");
            var cInv = Assert.IsType<ConflictObjectResult>(rInv.Result);
            Assert.Equal("NO_CATALOGUE_APPLICABLE", Assert.IsType<ErrorResponseDto>(cInv.Value).ErrorCode);

            // Unrelated InvalidOperationException is NOT masked (still rethrown)
            stubSvc.ExceptionFactory = () => new InvalidOperationException("Unrelated programming bug");
            await Assert.ThrowsAsync<InvalidOperationException>(() => controller.GetAuditChecklist(auditId));

            // 5. Existing 400, 403, 404 mappings remain intact
            stubSvc.ExceptionFactory = () => new ArgumentException("Bad field");
            Assert.IsType<BadRequestObjectResult>((await controller.UpdateQuestionAssessment(auditId, qId, new UpdateChecklistQuestionAssessmentRequest())).Result);

            stubSvc.ExceptionFactory = () => new AuditScopeException("Wrong unit");
            var r403 = Assert.IsType<ObjectResult>((await controller.UpdateQuestionAssessment(auditId, qId, new UpdateChecklistQuestionAssessmentRequest())).Result);
            Assert.Equal(403, r403.StatusCode);

            stubSvc.ExceptionFactory = () => new AuditNotFoundException("Missing audit");
            Assert.IsType<NotFoundObjectResult>((await controller.GetRecommendations(auditId)).Result);

            stubSvc.ExceptionFactory = () => new KeyNotFoundException("Missing item");
            Assert.IsType<NotFoundObjectResult>((await controller.DeactivateRecommendation(auditId, Guid.NewGuid())));
        }

        [Fact]
        public async Task GroupE_HttpEndpoints_ReturnExpectedConflictAndSuccessResponsesEndToEnd()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var v2ChkId = Guid.NewGuid();
            var v2DomId = Guid.NewGuid();
            var v2QId = Guid.NewGuid();
            factory.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = v2ChkId, ChecklistCode = "ZU_BOOK_V2", Version = "2.0", TitleAr = "V2", TitleEn = "V2", Status = "Approved", IsActive = true });
            factory.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = v2DomId, ChecklistId = v2ChkId, DomainCode = "H99", DomainScope = "Shared", SequenceOrder = 99, TitleAr = "V2", TitleEn = "V2" });
            factory.Store.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = v2QId, DomainId = v2DomId, QuestionCode = "V2-Q1", SequenceInDomain = 1, SequenceGlobal = 99, QuestionTextAr = "V2", QuestionTextEn = "V2" });

            var boundV1AuditId = Guid.NewGuid();
            factory.Store.Audits.Add(new Audit
            {
                Id = boundV1AuditId,
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                InstitutionalChecklistId = InstitutionalChecklistCatalogSeed.OfficialBookChecklistId,
                CurrentStatus = "Ready",
                LeadAuditorUserId = qmId,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(5)
            });
            factory.Store.FixupNavigations();

            var client = factory.CreateClient();
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(InMemoryApiWebApplicationFactory.TestJwtSecret));
            var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
                issuer: "ZU.IsoSystem.Api",
                audience: "ZU.IsoSystem.Client",
                claims: new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, qmId.ToString()),
                    new Claim(ClaimTypes.Role, QualityManagerAuthorizationGuard.QualityManagerRole)
                },
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256)));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            // GET bound V1 workspace while V2 is active -> 200 OK with V1 checklist ID
            var getResp = await client.GetAsync($"/api/v1/audits/{boundV1AuditId}/checklist");
            Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
            var ws = await getResp.Content.ReadFromJsonAsync<AuditChecklistWorkspaceDto>();
            Assert.Equal(InstitutionalChecklistCatalogSeed.OfficialBookChecklistId, ws!.ChecklistId);

            // PUT cross-version V2 question -> 409 Conflict with CHECKLIST_CROSS_VERSION_ARTIFACT
            var putCrossResp = await client.PutAsJsonAsync(
                $"/api/v1/audits/{boundV1AuditId}/checklist/questions/{v2QId}/assessment",
                new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "مطابق" });
            Assert.Equal(HttpStatusCode.Conflict, putCrossResp.StatusCode);
            var err = await putCrossResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.Equal("CHECKLIST_CROSS_VERSION_ARTIFACT", err!.ErrorCode);
        }

        // =====================================================================
        // Stage 3.1: Resolution Edge Cases (Finalized Unbound & Inactive Recommendations)
        // =====================================================================

        [Fact]
        public async Task Stage3_1_FinalizedReportWithoutChecklistBinding_BlocksSoleV1Inference_InJsonStore()
        {
            var root = CreateTempRoot();
            DualCatalogSeed seed;
            Guid auditId;

            using (var sp = BuildProvider(root))
            {
                seed = await SeedDualCatalogScenarioAsync(sp, v1Active: true, v2Active: false, includeV2: false);
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

                var a = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                auditId = a.Id;
                db.Audits.Add(a);
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, seed.QmId));
                await db.SaveChangesAsync();

                a.CurrentStatus = "ReadyForClosure";
                var sha = new string('c', 64);
                var unboundSnap = JsonSerializer.Serialize(new OfficialAuditReportDto
                {
                    ReportNumber = "ZU-HC-2026-UNBOUND",
                    ReportStatus = "Finalized",
                    GeneratedAtUtc = new DateTime(2026, 3, 1, 10, 30, 0, DateTimeKind.Utc),
                    Audit = new AuditDetailDto { Id = auditId, OrganizationalUnitCode = "HEALTH_CENTER", CurrentStatus = "ReadyForClosure" },
                    SectionsCatalog = new[] { new ReportSectionDescriptor { SectionNumber = 1, Key = "s1", TitleAr = "معلومات", TitleEn = "Info" } },
                    Section1GeneralInfo = new ReportSection1GeneralInfoDto { ReportNumber = "ZU-HC-2026-UNBOUND", AuditedEntityCode = "HEALTH_CENTER", AuditedEntityAr = "المركز", AuditedEntityEn = "HC", CurrentAuditStatus = "ReadyForClosure" },
                    Section2AuditScope = new ReportSection2AuditScopeDto { ScopeNarrativeAr = "نطاق", ScopeNarrativeEn = "Scope" },
                    Section3Methodology = new ReportSection3MethodologyDto { ExecutionTraceSummaryAr = "منهجية", ExecutionTraceSummaryEn = "Methodology" },
                    Section8OverallAssessment = new ReportSection8OverallAssessmentDto { ComplianceLevelAr = "مقبول", ComplianceLevelEn = "Acceptable" },
                    Section9Conclusion = new ReportSection9ConclusionDto { ConclusionAr = "خلاصة", ConclusionEn = "Conclusion" },
                    Section10Approvals = new ReportSection10ApprovalsDto
                    {
                        ContentSha256 = sha,
                        Signatures = new List<ReportSignatureRowDto> { new() { RoleAr = "مدير الجودة", RoleEn = "QM", NameAr = "QM", NameEn = "QM" } }
                    },
                    ChecklistAppendix = null
                }, JsonEntitySerializer.SerializerOptions);

                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ReportNumber = "ZU-HC-2026-UNBOUND",
                    ReportStatus = "Finalized",
                    ChecklistId = null,
                    ChecklistVersion = null,
                    ContentSha256 = sha,
                    SnapshotPayloadJson = unboundSnap
                });
                await db.SaveChangesAsync();
            }

            using (var freshSp = BuildProvider(root))
            using (var scope = freshSp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(db);

                var res = await svc.EvaluateAuditChecklistResolutionAsync(auditId);
                Assert.Equal(AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED, res.Outcome);
                Assert.Equal("FINALIZED_REPORT_CHECKLIST_UNBOUND", res.ErrorCode);
                Assert.Null(res.Checklist);

                var wsEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.GetAuditChecklistWorkspaceAsync(auditId));
                Assert.Equal("FINALIZED_REPORT_CHECKLIST_UNBOUND", wsEx.ErrorCode);

                var persisted = await db.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId);
                Assert.Null(persisted.InstitutionalChecklistId);
            }
        }

        [Fact]
        public async Task Stage3_1_GetReportRecommendations_ValidatesInactiveLinkedRecommendations_AndExcludesInactiveFromDto()
        {
            // Negative case: inactive recommendation pointing to foreign V2 question on a V1-bound audit
            await using (var db = new InMemoryIsoDbContext())
            {
                var svc = new InstitutionalChecklistService(db);
                var unitId = Guid.NewGuid();
                var chk1Id = Guid.NewGuid();
                var chk2Id = Guid.NewGuid();
                var dom2Id = Guid.NewGuid();
                var q2Id = Guid.NewGuid();
                var auditId = Guid.NewGuid();
                var inactiveRecId = Guid.NewGuid();

                db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
                db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk1Id, ChecklistCode = "C1", Version = "1.0", Status = "Approved", IsActive = false });
                db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk2Id, ChecklistCode = "C2", Version = "2.0", Status = "Approved", IsActive = true });
                db.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom2Id, ChecklistId = chk2Id, DomainCode = "D2", DomainScope = "Shared" });
                db.Store.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = q2Id, DomainId = dom2Id, QuestionCode = "Q2" });
                db.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = chk1Id, CurrentStatus = "Ready" });
                db.Store.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation
                {
                    Id = inactiveRecId,
                    AuditId = auditId,
                    ChecklistQuestionId = q2Id,
                    RecommendationAr = "توصية ملغاة من نسخة أخرى",
                    IsActive = false,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.Store.FixupNavigations();

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.GetReportRecommendationsAsync(auditId));
                Assert.Equal("CHECKLIST_BINDING_CONFLICT", ex.ErrorCode);

                var persistedRec = db.Store.OfficialAuditReportRecommendations.Single(r => r.Id == inactiveRecId);
                Assert.False(persistedRec.IsActive);
                Assert.Equal(q2Id, persistedRec.ChecklistQuestionId);
            }

            // Positive case: valid inactive V1-linked recommendation passes validation and remains excluded from active DTO list
            await using (var db = new InMemoryIsoDbContext())
            {
                var svc = new InstitutionalChecklistService(db);
                var unitId = Guid.NewGuid();
                var chk1Id = Guid.NewGuid();
                var dom1Id = Guid.NewGuid();
                var q1Id = Guid.NewGuid();
                var auditId = Guid.NewGuid();

                db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
                db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk1Id, ChecklistCode = "C1", Version = "1.0", Status = "Approved", IsActive = true });
                db.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom1Id, ChecklistId = chk1Id, DomainCode = "D1", DomainScope = "Shared" });
                db.Store.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = q1Id, DomainId = dom1Id, QuestionCode = "Q1" });
                db.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = chk1Id, CurrentStatus = "Ready" });
                db.Store.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ChecklistQuestionId = q1Id,
                    RecommendationAr = "توصية ملغاة لنفس القائمة",
                    IsActive = false,
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-10)
                });
                db.Store.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ChecklistQuestionId = null,
                    RecommendationAr = "توصية نشطة مستقلة",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.Store.FixupNavigations();

                var activeRows = await svc.GetReportRecommendationsAsync(auditId);
                var single = Assert.Single(activeRows);
                Assert.Equal("توصية نشطة مستقلة", single.RecommendationAr);
            }
        }

        [Fact]
        public async Task Stage3_2_RecommendationOnlyLegacyAudit_InMultiCatalogueStore_RequiresManualReview()
        {
            var root = CreateTempRoot();
            DualCatalogSeed seed;
            Guid auditId;

            using (var sp = BuildProvider(root))
            {
                seed = await SeedDualCatalogScenarioAsync(sp, v1Active: false, v2Active: true, includeV2: true);
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

                var a = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                auditId = a.Id;
                db.Audits.Add(a);
                db.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ChecklistQuestionId = seed.V1QuestionId,
                    RecommendationAr = "توصية مرتبطة بسؤال من V1 دون مصدر استرداد معتمد",
                    Provenance = "ChecklistLinked",
                    IsActive = true,
                    CreatedByUserId = seed.QmId,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            using (var freshSp = BuildProvider(root))
            using (var scope = freshSp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(db);

                var res1 = await svc.EvaluateAuditChecklistResolutionAsync(auditId);
                var res2 = await svc.EvaluateAuditChecklistResolutionAsync(auditId);
                Assert.Equal(AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED, res1.Outcome);
                Assert.Equal(AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED, res2.Outcome);
                Assert.Equal("LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE", res1.ErrorCode);
                Assert.Null(res1.Checklist);

                var wsEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.GetAuditChecklistWorkspaceAsync(auditId));
                Assert.Equal("LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE", wsEx.ErrorCode);

                Assert.Null((await db.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId)).InstitutionalChecklistId);
            }
        }

        [Fact]
        public async Task Stage3_2_AuthoritativeAssessmentPlusMatchingRecommendation_ResolvesAndReadsCleanly()
        {
            var root = CreateTempRoot();
            DualCatalogSeed seed;
            Guid auditId;

            using (var sp = BuildProvider(root))
            {
                seed = await SeedDualCatalogScenarioAsync(sp, v1Active: false, v2Active: true, includeV2: true);
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

                var a = CreateReadyAudit(seed.UnitId, seed.StdId, null, seed.QmId);
                auditId = a.Id;
                db.Audits.Add(a);
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ChecklistId = seed.V1ChecklistId,
                    ChecklistVersion = "1.0",
                    QuestionId = seed.V1QuestionId,
                    AssessmentStatus = "مطابق"
                });
                db.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ChecklistQuestionId = seed.V1QuestionId,
                    RecommendationAr = "توصية متوافقة مع التقييم المرجعي V1",
                    Provenance = "ChecklistLinked",
                    IsActive = true,
                    CreatedByUserId = seed.QmId,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            using (var freshSp = BuildProvider(root))
            using (var scope = freshSp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = new InstitutionalChecklistService(db);

                var res = await svc.EvaluateAuditChecklistResolutionAsync(auditId);
                Assert.Equal(AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS, res.Outcome);
                Assert.Equal(seed.V1ChecklistId, res.Checklist!.Id);

                var recs = await svc.GetReportRecommendationsAsync(auditId);
                var rec = Assert.Single(recs);
                Assert.Equal("توصية متوافقة مع التقييم المرجعي V1", rec.RecommendationAr);
                Assert.Null((await db.Audits.AsNoTracking().SingleAsync(a => a.Id == auditId)).InstitutionalChecklistId);
            }
        }

        [Fact]
        public async Task Stage3_2_AuthoritativeBindingPlusForeignRecommendation_FailsWithConflict()
        {
            await using var db = new InMemoryIsoDbContext();
            var svc = new InstitutionalChecklistService(db);
            var unitId = Guid.NewGuid();
            var chk1Id = Guid.NewGuid();
            var dom1Id = Guid.NewGuid();
            var q1Id = Guid.NewGuid();
            var chk2Id = Guid.NewGuid();
            var dom2Id = Guid.NewGuid();
            var q2Id = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var recId = Guid.NewGuid();

            db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", IsActive = true });
            db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk1Id, ChecklistCode = "C1", Version = "1.0", Status = "Approved", IsActive = false });
            db.Store.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk2Id, ChecklistCode = "C2", Version = "2.0", Status = "Approved", IsActive = true });
            db.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom1Id, ChecklistId = chk1Id, DomainCode = "D1", DomainScope = "Shared" });
            db.Store.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom2Id, ChecklistId = chk2Id, DomainCode = "D2", DomainScope = "Shared" });
            db.Store.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = q1Id, DomainId = dom1Id, QuestionCode = "Q1" });
            db.Store.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = q2Id, DomainId = dom2Id, QuestionCode = "Q2" });
            db.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, InstitutionalChecklistId = null, CurrentStatus = "Ready" });
            db.Store.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = auditId, ChecklistId = chk1Id, ChecklistVersion = "1.0", QuestionId = q1Id, AssessmentStatus = "مطابق" });
            db.Store.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation
            {
                Id = recId,
                AuditId = auditId,
                ChecklistQuestionId = q2Id,
                RecommendationAr = "توصية مخالفة من V2",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.Store.FixupNavigations();

            var res = await svc.EvaluateAuditChecklistResolutionAsync(auditId);
            Assert.Equal(AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES, res.Outcome);
            Assert.Equal("CHECKLIST_BINDING_CONFLICT", res.ErrorCode);

            var wsEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.GetAuditChecklistWorkspaceAsync(auditId));
            Assert.Equal("CHECKLIST_BINDING_CONFLICT", wsEx.ErrorCode);

            var recEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.GetReportRecommendationsAsync(auditId));
            Assert.Equal("CHECKLIST_BINDING_CONFLICT", recEx.ErrorCode);

            var persistedRec = db.Store.OfficialAuditReportRecommendations.Single(r => r.Id == recId);
            Assert.True(persistedRec.IsActive);
            Assert.Equal(q2Id, persistedRec.ChecklistQuestionId);
        }

        public void Dispose()
        {
            foreach (var dir in _tempRoots)
            {
                try
                {
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, true);
                }
                catch
                {
                }
            }
        }
    }
}
