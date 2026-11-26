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
    public class Stage2_5InitialLifecycleAndRecursiveSnapshotTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage2-5-test-{Guid.NewGuid():N}");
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

        private static AiFindingDraftDto MakeValidAiDraft(Guid auditId, Guid? runId = null, Guid? decisionId = null, Guid? userId = null) => new()
        {
            DraftId = "DRAFT-1",
            RunId = runId ?? Guid.NewGuid(),
            AuditId = auditId,
            SessionId = "sess-1",
            CriterionId = "CRIT-1",
            IsoRequirementId = null,
            ItemCode = "ITEM-1",
            ClauseReference = "4.1",
            CriteriaText = "Criteria text",
            AiConclusionCategory = "Minor",
            SummaryAr = "ملخص",
            RationaleAr = null,
            CandidateSimilarityScore = 0.88,
            AdequacyStatus = "Partial",
            CriticVerdict = "PASS",
            CriticNotes = null,
            MatchedLocators = new List<AiMatchedLocatorDto>
            {
                new() { DocumentId = "DOC-1", OriginalFilename = "file.pdf", FileHashSha256 = null, PageNumber = 1, VerbatimText = "Sample text" }
            },
            AbsenceRationale = null,
            EpistemicBreakdown = new AiEpistemicBreakdownDto
            {
                VerifiedFacts = new List<string> { "Fact 1" },
                UnsupportedClaims = new List<string>(),
                Uncertainties = new List<string>(),
                AgentErrors = new List<string>()
            },
            ModelNames = new List<string> { "qwen2.5" },
            DegradedMode = false,
            AdvisoryOnly = true,
            GeneratedAtUtc = new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc),
            ReviewState = "AcceptedByQualityManager",
            QmDecisionStatus = "Accepted",
            DecisionHistory = new List<AiDraftReviewDecisionDto>
            {
                new()
                {
                    DecisionId = decisionId ?? Guid.NewGuid(),
                    SequenceNumber = 1,
                    DecisionAction = "Accept",
                    PreviousReviewState = "ProposedByAi",
                    NewReviewState = "AcceptedByQualityManager",
                    AiOriginalCategory = "Minor",
                    CorrelationId = "corr-1",
                    DecidedByUserId = userId ?? Guid.NewGuid(),
                    DecidedByNameAr = "مدير الجودة",
                    DecidedAtUtc = new DateTime(2026, 3, 1, 9, 5, 0, DateTimeKind.Utc)
                }
            }
        };

        private static PolicyDto MakeValidPolicy(Guid? policyId = null) => new()
        {
            Id = policyId ?? Guid.NewGuid(),
            PolicyCode = "POL-001",
            TitleAr = "سياسة الجودة",
            TitleEn = "Quality Policy",
            Category = "QualityPolicy",
            UnitCode = "HEALTH_CENTER",
            IsoClauseReference = "5.2",
            Version = "1.0",
            VersionNumber = 1,
            CurrentVersionId = null,
            Status = "Active",
            EffectiveDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            ReviewDueDate = null,
            OwnerNameAr = "عميد الجودة",
            OwnerNameEn = "Quality Dean",
            SummaryAr = "ملخص السياسة",
            SummaryEn = "Policy summary",
            DocumentReference = "REF-01",
            OriginalFileName = "policy.pdf",
            MimeType = "application/pdf",
            FileSizeBytes = 1024,
            Sha256Hash = new string('a', 64),
            VersionsCount = 1,
            LinkedRequirementsCount = 2,
            LinkedAuditsCount = 1,
            ArchivedAtUtc = null,
            ArchiveReason = null,
            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAtUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc)
        };

        private static readonly DateTime DefaultFinalizedAtUtc = new(2026, 3, 1, 10, 30, 0, DateTimeKind.Utc);

        private static readonly JsonSerializerOptions CamelCaseTestOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private static (string Json, string Sha256) BuildCanonicalSnapshotWithSha(
            Guid auditId,
            Guid finalizedByUserId,
            Guid chkId,
            bool includeAiDraft = true,
            bool includePolicy = true)
        {
            var dto = new OfficialAuditReportDto
            {
                ReportNumber = "ZU-HC-2026-001",
                ReportStatus = "Finalized",
                GeneratedAtUtc = new DateTime(2026, 3, 1, 10, 30, 0, DateTimeKind.Utc),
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
                ApplicablePolicies = includePolicy ? new List<PolicyDto> { MakeValidPolicy() } : new List<PolicyDto>(),
                ReviewedAiDrafts = includeAiDraft ? new List<AiFindingDraftDto> { MakeValidAiDraft(auditId) } : new List<AiFindingDraftDto>(),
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
                    FinalizedAtUtc = DefaultFinalizedAtUtc,
                    Signatures = new List<ReportSignatureRowDto> { new() { RoleAr = "مدير الجودة", RoleEn = "QM", NameAr = "QM", NameEn = "QM" } }
                },
                ChecklistAppendix = new ReportChecklistAppendixDto { ChecklistId = chkId, ChecklistVersion = "1.0" }
            };
            var sha = AuditReportService.ComputeCanonicalContentSha256(dto, finalizedByUserId);
            dto.Section10Approvals.ContentSha256 = sha;
            return (JsonSerializer.Serialize(dto, CamelCaseTestOptions), sha);
        }

        private static string BuildCompleteReportSnapshotJson(
            Guid auditId,
            Guid chkId,
            bool includeAiDraft = true,
            bool includePolicy = true)
            => BuildCanonicalSnapshotWithSha(auditId, Guid.Empty, chkId, includeAiDraft, includePolicy).Json;

        private async Task<(Guid userId, Guid unitId, Guid stdId, Guid chkId)> SeedBaseAsync(ServiceProvider sp)
        {
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
            var userId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var chkId = Guid.NewGuid();

            db.Users.Add(new User { Id = userId, Username = $"qm_{userId:N}".Substring(0, 16), Email = $"qm_{userId:N}@zu.edu.jo", FullNameAr = "مدير الجودة", FullNameEn = "QM", IsActive = true });
            db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = userId, RoleName = "ROLE_QUALITY_MANAGER" });
            db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "المركز", NameEn = "HC", UnitType = "Unit", IsActive = true });
            db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = $"ISO_{stdId:N}".Substring(0, 16), TitleAr = "آيزو", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
            db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = $"CHK_{chkId:N}".Substring(0, 16), Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });
            await db.SaveChangesAsync();
            return (userId, unitId, stdId, chkId);
        }

        private async Task<(Guid userId, Guid chkId, Guid auditId)> SeedFinalizedAuditAsync(ServiceProvider sp, string? snapshotJson = null)
        {
            var (userId, unitId, stdId, chkId) = await SeedBaseAsync(sp);
            var auditId = Guid.NewGuid();
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = auditId, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init" });
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, userId));
                await db.SaveChangesAsync();

                var a = await db.Audits.SingleAsync(x => x.Id == auditId);
                a.CurrentStatus = "ReadyForClosure";
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = auditId, FromStatus = "Draft", ToStatus = "ReadyForClosure", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "ReadyForClosure" });
                var (defaultSnap, defaultSha) = BuildCanonicalSnapshotWithSha(auditId, userId, chkId);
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
                    FinalizedByUserId = userId,
                    FinalizedAtUtc = DefaultFinalizedAtUtc,
                    ContentSha256 = defaultSha,
                    SnapshotPayloadJson = snapshotJson ?? defaultSnap
                });
                await db.SaveChangesAsync();
            }
            return (userId, chkId, auditId);
        }

        private static AuditReportService BuildReportService(JsonIsoDbContext db) =>
            new(db, new AuditService(db), null!, null!, null!);

        private static string MutateSnapshotJson(string baseJson, Action<JsonObject> mutator)
        {
            var node = JsonNode.Parse(baseJson)!.AsObject();
            mutator(node);
            return node.ToJsonString();
        }

        private static async Task RewriteReportSnapshotOnDiskAsync(string root, Guid auditId, string snapshotJson, string? contentSha256 = null)
        {
            var path = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.OfficialAuditReports));
            var json = await File.ReadAllTextAsync(path);
            using var doc = JsonDocument.Parse(json);
            var reports = JsonSerializer.Deserialize<List<OfficialAuditReport>>(doc.RootElement.GetProperty("records").GetRawText(), JsonEntitySerializer.SerializerOptions)!;
            var target = reports.Single(r => r.AuditId == auditId);
            target.SnapshotPayloadJson = snapshotJson;
            if (contentSha256 != null)
            {
                target.ContentSha256 = contentSha256;
            }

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

        // =====================================================================
        // Remediation A: Global Initial Audit Lifecycle Contract
        // =====================================================================

        [Fact]
        public async Task RemediationA_InitialAuditStatusesAndTransitions_EnforcedGlobally()
        {
            var root = CreateTempRoot();
            using var sp = BuildProvider(root);
            var (userId, unitId, stdId, chkId) = await SeedBaseAsync(sp);

            // 1. Valid Draft with None -> Draft
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init Draft" });
                await db.SaveChangesAsync();
            }

            // 2. Valid Ready with None -> Ready
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "None", ToStatus = "Ready", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init Ready" });
                await db.SaveChangesAsync();
            }

            // 3, 4, 5. Invalid initial statuses (ReadyForClosure, Assessment, QualityReview) -> INVALID_INITIAL_AUDIT_STATUS
            foreach (var badStatus in new[] { "ReadyForClosure", "Assessment", "QualityReview" })
            {
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = badStatus, StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("INVALID_INITIAL_AUDIT_STATUS", ex.ErrorCode);
            }

            // 6. Mismatched initial ToStatus -> INVALID_INITIAL_WORKFLOW_TRANSITION
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "None", ToStatus = "Ready", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Mismatch" });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("INVALID_INITIAL_WORKFLOW_TRANSITION", ex.ErrorCode);
            }

            // 7. FromStatus != None on new audit -> INVALID_INITIAL_WORKFLOW_TRANSITION
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "Ready", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Non-None FromStatus" });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("INVALID_INITIAL_WORKFLOW_TRANSITION", ex.ErrorCode);
            }

            // 8. Valid initial transition + additional transition -> INVALID_INITIAL_WORKFLOW_TRANSITION
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init" });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "Draft", ToStatus = "Ready", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Extra" });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("INVALID_INITIAL_WORKFLOW_TRANSITION", ex.ErrorCode);
            }

            // 9. Duplicate initial transitions -> INVALID_INITIAL_WORKFLOW_TRANSITION
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init 1" });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init 2" });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("INVALID_INITIAL_WORKFLOW_TRANSITION", ex.ErrorCode);
            }

            // 10. Direct new Closed Audit -> DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var id = Guid.NewGuid();
                db.Audits.Add(new Audit { Id = id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Closed", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE", ex.ErrorCode);
            }

            // 11-14. Existing audit closure rules: unauthorized rejected, multiple closure rejected, authorized ReadyForClosure -> Closed accepted, post-closure rejected
            Guid unauthId = Guid.NewGuid();
            Guid authId = Guid.NewGuid();
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.Audits.AddRange(
                    new Audit { Id = unauthId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId },
                    new Audit { Id = authId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId }
                );
                db.WorkflowTransitions.AddRange(
                    new WorkflowTransition { Id = Guid.NewGuid(), AuditId = unauthId, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init" },
                    new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authId, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init" }
                );
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(authId, userId));
                await db.SaveChangesAsync();

                (await db.Audits.SingleAsync(a => a.Id == unauthId)).CurrentStatus = "ReadyForClosure";
                (await db.Audits.SingleAsync(a => a.Id == authId)).CurrentStatus = "ReadyForClosure";
                await db.SaveChangesAsync();
            }

            // 12. Existing unauthorized closure -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                (await db.Audits.SingleAsync(a => a.Id == unauthId)).CurrentStatus = "Closed";
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE", ex.ErrorCode);
            }

            // 13. Multiple closure transitions -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                (await db.Audits.SingleAsync(a => a.Id == authId)).CurrentStatus = "Closed";
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authId, FromStatus = "ReadyForClosure", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "C1" });
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authId, FromStatus = "ReadyForClosure", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "C2" });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", ex.ErrorCode);
            }

            // 11. Authorized ReadyForClosure -> Closed -> accepted
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                (await db.Audits.SingleAsync(a => a.Id == authId)).CurrentStatus = "Closed";
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authId, FromStatus = "ReadyForClosure", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Close" });
                await db.SaveChangesAsync();
            }

            // 14. Post-closure transition -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authId, FromStatus = "Closed", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Post" });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", ex.ErrorCode);
            }
        }

        // =====================================================================
        // Remediation B & C: Adversarial Recursive Snapshot DTO Validation
        // =====================================================================

        [Fact]
        public async Task RemediationB_And_C_RecursiveAiAndPolicyValidation_RejectsAllMalformedCasesBeforeExport()
        {
            var negativeCases = new Action<JsonObject>[]
            {
                obj => obj["reviewedAiDrafts"]![0]!.AsObject().Remove("criteriaText"),
                obj => obj["reviewedAiDrafts"]![0]!.AsObject().Remove("generatedAtUtc"),
                obj => obj["reviewedAiDrafts"]![0]!.AsObject().Remove("matchedLocators"),
                obj => obj["reviewedAiDrafts"]![0]!["matchedLocators"] = null,
                obj => obj["reviewedAiDrafts"]![0]!["matchedLocators"] = new JsonArray((JsonNode?)null),
                obj => obj["reviewedAiDrafts"]![0]!["matchedLocators"] = new JsonArray("bad-locator"),
                obj => obj["reviewedAiDrafts"]![0]!.AsObject().Remove("modelNames"),
                obj => obj["reviewedAiDrafts"]![0]!["modelNames"] = new JsonArray(123),
                obj => obj["reviewedAiDrafts"]![0]!.AsObject().Remove("decisionHistory"),
                obj => obj["reviewedAiDrafts"]![0]!["decisionHistory"] = new JsonArray((JsonNode?)null),
                obj => obj["reviewedAiDrafts"]![0]!["decisionHistory"] = new JsonArray(42),
                obj => obj["reviewedAiDrafts"]![0]!["decisionHistory"] = new JsonArray(new JsonObject()),
                obj => obj["reviewedAiDrafts"]![0]!["epistemicBreakdown"] = new JsonObject(),
                obj => obj["reviewedAiDrafts"]![0]!["advisoryOnly"] = "true",
                obj => obj["reviewedAiDrafts"]![0]!["runId"] = Guid.Empty.ToString(),
                obj => obj["applicablePolicies"]![0]!.AsObject().Remove("ownerNameAr"),
                obj => obj["applicablePolicies"]![0]!.AsObject().Remove("versionsCount"),
                obj => obj["applicablePolicies"]![0]!.AsObject().Remove("createdAtUtc"),
                obj => obj["applicablePolicies"]![0]!["fileSizeBytes"] = "not-a-number",
                obj => obj["applicablePolicies"]![0]!["id"] = Guid.Empty.ToString()
            };

            foreach (var mutate in negativeCases)
            {
                var root = CreateTempRoot();
                Guid userId, chkId, auditId;
                using (var sp1 = BuildProvider(root))
                {
                    (userId, chkId, auditId) = await SeedFinalizedAuditAsync(sp1);
                }

                var mutated = MutateSnapshotJson(BuildCompleteReportSnapshotJson(auditId, chkId), mutate);
                await RewriteReportSnapshotOnDiskAsync(root, auditId, mutated);

                using var sp2 = BuildProvider(root);
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);

                var buildEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, userId));
                Assert.Equal("FINALIZED_REPORT_SNAPSHOT_CORRUPT", buildEx.ErrorCode);

                var exportEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, userId));
                Assert.Equal("FINALIZED_REPORT_SNAPSHOT_CORRUPT", exportEx.ErrorCode);
            }
        }

        [Fact]
        public async Task RemediationB_And_C_ValidCompleteAndNullableSnapshots_BuildAndExportCleanly()
        {
            // 1. Valid complete AI draft + PolicyDto
            var root1 = CreateTempRoot();
            Guid userId1, auditId1;
            using (var sp1 = BuildProvider(root1))
            {
                (userId1, _, auditId1) = await SeedFinalizedAuditAsync(sp1);
            }
            using (var sp2 = BuildProvider(root1))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var dto = await svc.BuildOfficialReportAsync(auditId1, userId1);
                Assert.Single(dto.ReviewedAiDrafts);
                Assert.Single(dto.ApplicablePolicies);
                var export = await svc.ExportOfficialReportAsync(auditId1, "pdf", ReportExportLanguage.Ar, userId1);
                Assert.NotEmpty(export.Content);
            }

            // 2. Valid nullable AI properties = null + empty nested arrays + empty root collections
            var root2 = CreateTempRoot();
            Guid userId2, chkId2, auditId2;
            using (var sp1 = BuildProvider(root2))
            {
                (userId2, chkId2, auditId2) = await SeedFinalizedAuditAsync(sp1);
            }
            var nullableJson = MutateSnapshotJson(BuildCompleteReportSnapshotJson(auditId2, chkId2), obj =>
            {
                var d = obj["reviewedAiDrafts"]![0]!.AsObject();
                d["epistemicBreakdown"] = null;
                d["candidateSimilarityScore"] = null;
                d["matchedLocators"] = new JsonArray();
                d["modelNames"] = new JsonArray();
                d["decisionHistory"] = new JsonArray();
                obj["applicablePolicies"] = new JsonArray();
            });
            var nullableDto = JsonSerializer.Deserialize<OfficialAuditReportDto>(nullableJson, JsonEntitySerializer.SerializerOptions)!;
            var nullableSha = AuditReportService.ComputeCanonicalContentSha256(nullableDto, userId2);
            nullableDto.Section10Approvals.ContentSha256 = nullableSha;
            await RewriteReportSnapshotOnDiskAsync(root2, auditId2, JsonSerializer.Serialize(nullableDto, CamelCaseTestOptions), nullableSha);

            using (var sp2 = BuildProvider(root2))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var dto = await svc.BuildOfficialReportAsync(auditId2, userId2);
                Assert.Null(dto.ReviewedAiDrafts[0].EpistemicBreakdown);
                Assert.Empty(dto.ReviewedAiDrafts[0].MatchedLocators);
                Assert.Empty(dto.ReviewedAiDrafts[0].ModelNames);
                Assert.Empty(dto.ReviewedAiDrafts[0].DecisionHistory);
                Assert.Empty(dto.ApplicablePolicies);
            }
        }

        // =====================================================================
        // Stage 2.5.1: Cross-Field Identity Consistency
        // =====================================================================

        [Fact]
        public async Task Stage2_5_1_CrossFieldIdentityMismatches_RejectsBuildPdfAndDocxBeforeExport()
        {
            var mismatches = new Action<JsonObject>[]
            {
                // 1. AI draft has a valid non-empty auditId belonging to another audit
                obj => obj["reviewedAiDrafts"]![0]!["auditId"] = Guid.NewGuid().ToString(),
                // 2. Section 1 auditedEntityCode differs from root audit organizationalUnitCode
                obj => obj["section1GeneralInfo"]!["auditedEntityCode"] = "OTHER_UNIT",
                // 3. Section 1 currentAuditStatus differs from root audit currentStatus
                obj => obj["section1GeneralInfo"]!["currentAuditStatus"] = "Closed"
            };

            foreach (var mutate in mismatches)
            {
                var root = CreateTempRoot();
                Guid userId, chkId, auditId;
                using (var sp1 = BuildProvider(root))
                {
                    (userId, chkId, auditId) = await SeedFinalizedAuditAsync(sp1);
                }

                var mutated = MutateSnapshotJson(BuildCompleteReportSnapshotJson(auditId, chkId), mutate);
                await RewriteReportSnapshotOnDiskAsync(root, auditId, mutated);

                using var sp2 = BuildProvider(root);
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);

                var buildEx = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, userId));
                Assert.Equal("FINALIZED_REPORT_SNAPSHOT_CORRUPT", buildEx.ErrorCode);

                var pdfEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, userId));
                Assert.Equal("FINALIZED_REPORT_SNAPSHOT_CORRUPT", pdfEx.ErrorCode);

                var docxEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    svc.ExportOfficialReportAsync(auditId, "docx", ReportExportLanguage.En, userId));
                Assert.Equal("FINALIZED_REPORT_SNAPSHOT_CORRUPT", docxEx.ErrorCode);
            }
        }

        [Fact]
        public async Task Stage2_5_1_CrossFieldIdentityConsistent_RemainsValidAfterSubsequentAuditClosure()
        {
            var root = CreateTempRoot();
            Guid userId, auditId;
            using (var sp1 = BuildProvider(root))
            {
                (userId, _, auditId) = await SeedFinalizedAuditAsync(sp1);

                // Transition live audit ReadyForClosure -> Closed after report finalization
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var audit = await db.Audits.SingleAsync(a => a.Id == auditId);
                audit.CurrentStatus = "Closed";
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    FromStatus = "ReadyForClosure",
                    ToStatus = "Closed",
                    TriggeredByUserId = userId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "Legitimate closure after finalization"
                });
                await db.SaveChangesAsync();
            }

            // Fresh provider verifies frozen snapshot (ReadyForClosure == ReadyForClosure) remains valid even though live audit is Closed
            using (var sp2 = BuildProvider(root))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var dto = await svc.BuildOfficialReportAsync(auditId, userId);
                Assert.Equal(auditId, dto.ReviewedAiDrafts[0].AuditId);
                Assert.Equal("HEALTH_CENTER", dto.Audit.OrganizationalUnitCode);
                Assert.Equal("HEALTH_CENTER", dto.Section1GeneralInfo.AuditedEntityCode);
                Assert.Equal("ReadyForClosure", dto.Audit.CurrentStatus);
                Assert.Equal("ReadyForClosure", dto.Section1GeneralInfo.CurrentAuditStatus);

                var pdf = await svc.ExportOfficialReportAsync(auditId, "pdf", ReportExportLanguage.Ar, userId);
                var docx = await svc.ExportOfficialReportAsync(auditId, "docx", ReportExportLanguage.En, userId);
                Assert.NotEmpty(pdf.Content);
                Assert.NotEmpty(docx.Content);
            }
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
