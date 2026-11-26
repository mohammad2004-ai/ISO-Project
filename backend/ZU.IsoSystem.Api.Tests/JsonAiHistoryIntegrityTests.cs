using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;

namespace ZU.IsoSystem.Api.Tests
{
    public class JsonAiHistoryIntegrityTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-ai-hist-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            _tempRoots.Add(path);
            return path;
        }

        public void Dispose()
        {
            foreach (var root in _tempRoots)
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
                }
            }
        }

        private static ServiceProvider BuildIsolatedStorageProvider(string rootPath)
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

        private sealed class FixtureIds
        {
            public Guid UnitId { get; } = Guid.NewGuid();
            public Guid UserId { get; } = Guid.NewGuid();
            public Guid OtherUserId { get; } = Guid.NewGuid();
            public Guid StandardId { get; } = Guid.NewGuid();
            public Guid ClauseId { get; } = Guid.NewGuid();
            public Guid RequirementId { get; } = Guid.NewGuid();
            public Guid CycleId { get; } = Guid.NewGuid();
            public Guid AuditId { get; } = Guid.NewGuid();
            public Guid DocId { get; } = Guid.NewGuid();
            public Guid VerId { get; } = Guid.NewGuid();
            public Guid FindingId { get; } = Guid.NewGuid();
            public Guid RunId { get; } = Guid.NewGuid();
            public Guid RunEvId { get; } = Guid.NewGuid();
            public Guid DraftId { get; } = Guid.NewGuid();
            public Guid TraceId { get; } = Guid.NewGuid();
            public Guid DecisionId { get; } = Guid.NewGuid();
        }

        private static JsonIsoStateSnapshot CreateValidBaseSnapshot(out FixtureIds ids)
        {
            ids = new FixtureIds();
            var shaA = new string('a', 64);
            var shaB = new string('b', 64);

            var snap = new JsonIsoStateSnapshot();
            snap.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = ids.UnitId,
                Code = "HEALTH_CENTER",
                NameAr = "المركز الصحي",
                NameEn = "Health Center",
                UnitType = "Center",
                IsActive = true
            });
            snap.Users.Add(new User
            {
                Id = ids.UserId,
                EmployeeNumber = "10001",
                Username = "qm_test",
                PasswordHash = "hash",
                FullNameAr = "مدير الجودة",
                FullNameEn = "Quality Manager",
                Email = "qm@zu.edu.jo",
                IsActive = true
            });
            snap.Users.Add(new User
            {
                Id = ids.OtherUserId,
                EmployeeNumber = "10002",
                Username = "qm_test2",
                PasswordHash = "hash",
                FullNameAr = "مدير الجودة 2",
                FullNameEn = "Quality Manager 2",
                Email = "qm2@zu.edu.jo",
                IsActive = true
            });
            snap.IsoStandards.Add(new IsoStandard
            {
                Id = ids.StandardId,
                Code = "ISO21001:2025",
                TitleAr = "آيزو 21001",
                TitleEn = "ISO 21001",
                VersionYear = 2025,
                IsActive = true
            });
            snap.IsoClauses.Add(new IsoClause
            {
                Id = ids.ClauseId,
                IsoStandardId = ids.StandardId,
                ClauseNumber = "8.5.1",
                TitleAr = "ضبط العمليات",
                TitleEn = "Control of Production"
            });
            snap.IsoRequirements.Add(new IsoRequirement
            {
                Id = ids.RequirementId,
                IsoClauseId = ids.ClauseId,
                RequirementCode = "REQ-8.5.1",
                DescriptionAr = "توثيق الإجراء",
                DescriptionEn = "Procedure Documentation",
                IsMandatory = true
            });
            snap.AuditCycles.Add(new AuditCycle
            {
                Id = ids.CycleId,
                Code = "CYC-2026",
                NameAr = "دورة 2026",
                NameEn = "Cycle 2026",
                StartDate = DateTime.UtcNow.AddDays(-30),
                EndDate = DateTime.UtcNow.AddDays(30),
                IsActive = true
            });
            snap.Audits.Add(new Audit
            {
                Id = ids.AuditId,
                OrganizationalUnitId = ids.UnitId,
                IsoStandardId = ids.StandardId,
                AuditCycleId = ids.CycleId,
                CurrentStatus = "Assessment",
                StartDate = DateTime.UtcNow.AddDays(-5),
                EndDate = DateTime.UtcNow.AddDays(5)
            });
            snap.EvidenceDocuments.Add(new EvidenceDocument
            {
                Id = ids.DocId,
                OrganizationalUnitId = ids.UnitId,
                DocumentCode = "HC-DOC-01",
                Title = "Health Protocol",
                Category = "Protocol",
                IsActive = true
            });
            snap.EvidenceVersions.Add(new EvidenceVersion
            {
                Id = ids.VerId,
                EvidenceDocumentId = ids.DocId,
                AuditId = ids.AuditId,
                VersionNumber = 1,
                Sha256Hash = shaA,
                StoragePath = "ev/hc.pdf",
                FileSizeBytes = 1024,
                MimeType = "application/pdf",
                UploadedByUserId = ids.UserId,
                FileSecurityScanStatus = "Passed",
                ScannerIdentity = "clamav-test",
                ScannerName = "ClamAV",
                ScannerEngineVersion = "1.0.0",
                ScanReportCorrelationId = "SCAN-CORR-001",
                SecurityScannedAtUtc = new DateTime(2026, 11, 1, 9, 55, 0, DateTimeKind.Utc),
                ScannedFileSha256 = shaA,
                LifecycleStatus = "Active"
            });
            snap.AuditFindings.Add(new AuditFinding
            {
                Id = ids.FindingId,
                AuditId = ids.AuditId,
                IsoRequirementId = ids.RequirementId,
                LoggedByUserId = ids.UserId,
                FindingType = "Conformity",
                Description = "وصف رسمي",
                Status = "Open"
            });
            snap.AiAnalysisRuns.Add(new AiAnalysisRun
            {
                Id = ids.RunId,
                AuditId = ids.AuditId,
                RunNumber = 1,
                SessionId = "SESS-VALID-001",
                CorrelationId = "CORR-001",
                RequestedByUserId = ids.UserId,
                ExecutionStatus = "DEGRADED_NO_LLM",
                AdvisoryOnly = true,
                ScopeSnapshotSha256 = shaB,
                AgentErrorsCount = 0,
                FindingsCount = 1,
                TracesCount = 1,
                DurationMs = 120.5,
                PythonServiceUrl = "http://127.0.0.1:8001"
            });
            snap.AiAnalysisRunEvidenceVersions.Add(new AiAnalysisRunEvidenceVersion
            {
                Id = ids.RunEvId,
                RunId = ids.RunId,
                EvidenceVersionId = ids.VerId,
                EvidenceDocumentId = ids.DocId,
                VersionNumber = 1,
                DocumentCode = "HC-DOC-01",
                OriginalFileName = "hc.pdf",
                Sha256Hash = shaA,
                TransmissionMode = "Base64File",
                CreatedAtUtc = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc)
            });
            snap.AiFindingDrafts.Add(new AiFindingDraft
            {
                Id = ids.DraftId,
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                IsoRequirementId = ids.RequirementId,
                CriterionCode = "CRIT-8.5.1",
                ItemCode = "8.5.1",
                ClauseNumber = "8.5.1",
                CriteriaText = "ضبط العمليات",
                AdvisoryOnly = true,
                AiConclusionCategory = "REQUIRES_HUMAN_REVIEW",
                AiSummaryAr = "ملخص الذكاء الاصطناعي الأصلي",
                AiRationaleAr = "تبرير الذكاء الاصطناعي الأصلي",
                AdequacyStatus = "PARTIAL",
                CandidateSimilarityScore = 0.72,
                CriticVerdict = "PASS",
                CriticNotes = "ملاحظة الناقد",
                CitedLocatorsJson = "[{\"doc\":\"HC-DOC-01\"}]",
                AbsenceProvenanceJson = "{\"absent\":false}",
                EpistemicBreakdownJson = "{\"verified_facts\":[]}",
                UsedModelNamesJson = "[\"RULE_GUARD\"]",
                ReviewState = "ProposedByAi",
                CreatedAtUtc = new DateTime(2026, 11, 1, 10, 0, 1, DateTimeKind.Utc)
            });
            snap.AiAgentTraces.Add(new AiAgentTrace
            {
                Id = ids.TraceId,
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                SequenceNumber = 1,
                TraceId = "TRC-SHARED-001",
                CriterionId = "CRIT-8.5.1",
                AgentRole = "LEAD_ORCHESTRATOR",
                AgentStatus = "SUCCESS",
                ModelName = "RULE_GUARD",
                ExecutionTimeMs = 15.0,
                InputSummary = "in",
                OutputSummary = "out",
                CriticVerdict = "PASS",
                CriticNotes = "ok",
                CreatedAtUtc = new DateTime(2026, 11, 1, 10, 0, 1, DateTimeKind.Utc)
            });
            snap.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
            {
                Id = ids.DecisionId,
                DraftId = ids.DraftId,
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                SequenceNumber = 1,
                DecisionAction = "Accept",
                PreviousReviewState = "ProposedByAi",
                NewReviewState = "AcceptedByQualityManager",
                AiOriginalCategory = "REQUIRES_HUMAN_REVIEW",
                DecisionReason = null,
                DecidedByUserId = ids.UserId,
                CorrelationId = "CORR-DEC-1",
                DecidedAtUtc = new DateTime(2026, 11, 1, 10, 5, 0, DateTimeKind.Utc)
            });

            return snap;
        }

        private static JsonIsoStateSnapshot CloneSnapshot(JsonIsoStateSnapshot src)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(src);
            return System.Text.Json.JsonSerializer.Deserialize<JsonIsoStateSnapshot>(json)!;
        }

        // =====================================================================
        // A. AI Analysis Run Protections
        // =====================================================================

        [Fact]
        public void AiAnalysisRun_PreventsDeletion_AllowsLegitimateUpdate_AndEnforcesCheckAndUnique()
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out var ids);
            validator.ValidateCommit(null, prev);

            // Legitimate update (completing a RUNNING run) must succeed
            var legitimateUpdate = CloneSnapshot(prev);
            legitimateUpdate.AiAnalysisRuns[0].ExecutionStatus = "COMPLETED_WITH_LLM";
            legitimateUpdate.AiAnalysisRuns[0].DurationMs = 250.0;
            validator.ValidateCommit(prev, legitimateUpdate);

            // Deletion forbidden (23514)
            var deleted = CloneSnapshot(prev);
            deleted.AiAnalysisRunEvidenceVersions.Clear();
            deleted.AiDraftReviewDecisions.Clear();
            deleted.AiAgentTraces.Clear();
            deleted.AiFindingDrafts.Clear();
            deleted.AiAnalysisRuns.Clear();
            var delEx = Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, deleted));
            Assert.Equal("23514", delEx.SqlState);
            Assert.Equal("AI_RUN_DELETE_FORBIDDEN", delEx.ErrorCode);

            // Duplicate SessionId (23505)
            var dupSession = CloneSnapshot(prev);
            dupSession.AiAnalysisRuns.Add(new AiAnalysisRun
            {
                Id = Guid.NewGuid(),
                AuditId = ids.AuditId,
                RunNumber = 2,
                SessionId = "SESS-VALID-001",
                RequestedByUserId = ids.UserId,
                ExecutionStatus = "RUNNING",
                AdvisoryOnly = true
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dupSession)).SqlState);

            // Duplicate (AuditId, RunNumber) (23505)
            var dupRunNum = CloneSnapshot(prev);
            dupRunNum.AiAnalysisRuns.Add(new AiAnalysisRun
            {
                Id = Guid.NewGuid(),
                AuditId = ids.AuditId,
                RunNumber = 1,
                SessionId = "SESS-OTHER-002",
                RequestedByUserId = ids.UserId,
                ExecutionStatus = "RUNNING",
                AdvisoryOnly = true
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dupRunNum)).SqlState);

            // CHECK failures (23514)
            var badRunNum = CloneSnapshot(prev);
            badRunNum.AiAnalysisRuns[0].RunNumber = 0;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badRunNum)).SqlState);

            var badAdv = CloneSnapshot(prev);
            badAdv.AiAnalysisRuns[0].AdvisoryOnly = false;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badAdv)).SqlState);

            var badStatus = CloneSnapshot(prev);
            badStatus.AiAnalysisRuns[0].ExecutionStatus = "UNKNOWN_STATUS";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badStatus)).SqlState);

            var badNegCount = CloneSnapshot(prev);
            badNegCount.AiAnalysisRuns[0].FindingsCount = -1;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badNegCount)).SqlState);

            var badNegDuration = CloneSnapshot(prev);
            badNegDuration.AiAnalysisRuns[0].DurationMs = -0.5;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badNegDuration)).SqlState);

            var badScopeSha = CloneSnapshot(prev);
            badScopeSha.AiAnalysisRuns[0].ScopeSnapshotSha256 = "not-a-sha256";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badScopeSha)).SqlState);
        }

        // =====================================================================
        // B. AI Run Evidence Version Protections
        // =====================================================================

        [Fact]
        public void AiRunEvidenceVersion_EnforcesAppendOnly_Unique_AndChecks()
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out var ids);

            // Insert new evidence version for another version succeeds
            var newVerId = Guid.NewGuid();
            var withNew = CloneSnapshot(prev);
            withNew.EvidenceVersions.Add(new EvidenceVersion
            {
                Id = newVerId,
                EvidenceDocumentId = ids.DocId,
                AuditId = ids.AuditId,
                VersionNumber = 2,
                Sha256Hash = new string('c', 64),
                StoragePath = "ev/hc2.pdf",
                FileSizeBytes = 2048,
                MimeType = "application/pdf",
                UploadedByUserId = ids.UserId,
                FileSecurityScanStatus = "Passed",
                ScannerIdentity = "clamav-test",
                ScannerName = "ClamAV",
                ScannerEngineVersion = "1.0.0",
                ScanReportCorrelationId = "SCAN-CORR-001",
                SecurityScannedAtUtc = new DateTime(2026, 11, 1, 9, 55, 0, DateTimeKind.Utc),
                ScannedFileSha256 = new string('c', 64),
                LifecycleStatus = "Active"
            });
            withNew.AiAnalysisRunEvidenceVersions.Add(new AiAnalysisRunEvidenceVersion
            {
                Id = Guid.NewGuid(),
                RunId = ids.RunId,
                EvidenceVersionId = newVerId,
                EvidenceDocumentId = ids.DocId,
                VersionNumber = 2,
                DocumentCode = "HC-DOC-01",
                OriginalFileName = "hc2.pdf",
                Sha256Hash = new string('c', 64),
                TransmissionMode = "Utf8Text"
            });
            validator.ValidateCommit(prev, withNew);

            // Update forbidden (23514)
            var updated = CloneSnapshot(prev);
            updated.AiAnalysisRunEvidenceVersions[0].TransmissionMode = "Skipped";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, updated)).SqlState);

            // Delete forbidden (23514)
            var deleted = CloneSnapshot(prev);
            deleted.AiAnalysisRunEvidenceVersions.Clear();
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, deleted)).SqlState);

            // Duplicate (RunId, EvidenceVersionId) (23505)
            var dup = CloneSnapshot(prev);
            dup.AiAnalysisRunEvidenceVersions.Add(new AiAnalysisRunEvidenceVersion
            {
                Id = Guid.NewGuid(),
                RunId = ids.RunId,
                EvidenceVersionId = ids.VerId,
                EvidenceDocumentId = ids.DocId,
                VersionNumber = 1,
                Sha256Hash = new string('a', 64),
                TransmissionMode = "Base64File"
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dup)).SqlState);

            // Invalid VersionNumber, Sha256Hash, TransmissionMode (23514)
            var badVer = CloneSnapshot(prev);
            badVer.AiAnalysisRunEvidenceVersions[0].VersionNumber = 0;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badVer)).SqlState);

            var badSha = CloneSnapshot(prev);
            badSha.AiAnalysisRunEvidenceVersions[0].Sha256Hash = "INVALID";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badSha)).SqlState);

            var badMode = CloneSnapshot(prev);
            badMode.AiAnalysisRunEvidenceVersions[0].TransmissionMode = "DirectDiskBypass";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badMode)).SqlState);
        }

        // =====================================================================
        // C. AI Finding Draft Protections (All 21 Immutable Fields + QM Review)
        // =====================================================================

        [Theory]
        [InlineData("Id")]
        [InlineData("RunId")]
        [InlineData("AuditId")]
        [InlineData("IsoRequirementId")]
        [InlineData("CriterionCode")]
        [InlineData("ItemCode")]
        [InlineData("ClauseNumber")]
        [InlineData("CriteriaText")]
        [InlineData("AdvisoryOnly")]
        [InlineData("AiConclusionCategory")]
        [InlineData("AiSummaryAr")]
        [InlineData("AiRationaleAr")]
        [InlineData("AdequacyStatus")]
        [InlineData("CandidateSimilarityScore")]
        [InlineData("CriticVerdict")]
        [InlineData("CriticNotes")]
        [InlineData("CitedLocatorsJson")]
        [InlineData("AbsenceProvenanceJson")]
        [InlineData("EpistemicBreakdownJson")]
        [InlineData("UsedModelNamesJson")]
        [InlineData("CreatedAtUtc")]
        public void AiFindingDraft_RejectsMutationOfEveryImmutableAiOriginField(string fieldName)
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out var ids);
            var mutated = CloneSnapshot(prev);
            var d = mutated.AiFindingDrafts[0];

            switch (fieldName)
            {
                case "Id": d.Id = Guid.NewGuid(); break;
                case "RunId":
                    var otherRunId = Guid.NewGuid();
                    mutated.AiAnalysisRuns.Add(new AiAnalysisRun
                    {
                        Id = otherRunId, AuditId = ids.AuditId, RunNumber = 2, SessionId = "S2",
                        RequestedByUserId = ids.UserId, ExecutionStatus = "RUNNING", AdvisoryOnly = true
                    });
                    d.RunId = otherRunId;
                    break;
                case "AuditId":
                    var otherAuditId = Guid.NewGuid();
                    mutated.Audits.Add(new Audit
                    {
                        Id = otherAuditId, OrganizationalUnitId = ids.UnitId,
                        IsoStandardId = ids.StandardId, AuditCycleId = ids.CycleId, CurrentStatus = "Assessment"
                    });
                    d.AuditId = otherAuditId;
                    break;
                case "IsoRequirementId": d.IsoRequirementId = null; break;
                case "CriterionCode": d.CriterionCode = "CRIT-MUTATED"; break;
                case "ItemCode": d.ItemCode = "9.9.9"; break;
                case "ClauseNumber": d.ClauseNumber = "9.9.9"; break;
                case "CriteriaText": d.CriteriaText = "Tampered criteria"; break;
                case "AdvisoryOnly": d.AdvisoryOnly = false; break;
                case "AiConclusionCategory": d.AiConclusionCategory = "CONFORMING"; break;
                case "AiSummaryAr": d.AiSummaryAr = "Tampered summary"; break;
                case "AiRationaleAr": d.AiRationaleAr = "Tampered rationale"; break;
                case "AdequacyStatus": d.AdequacyStatus = "SUFFICIENT"; break;
                case "CandidateSimilarityScore": d.CandidateSimilarityScore = 0.99; break;
                case "CriticVerdict": d.CriticVerdict = "FAIL"; break;
                case "CriticNotes": d.CriticNotes = "Tampered critic note"; break;
                case "CitedLocatorsJson": d.CitedLocatorsJson = "[]"; break;
                case "AbsenceProvenanceJson": d.AbsenceProvenanceJson = null; break;
                case "EpistemicBreakdownJson": d.EpistemicBreakdownJson = "{}"; break;
                case "UsedModelNamesJson": d.UsedModelNamesJson = "[\"FAKE\"]"; break;
                case "CreatedAtUtc": d.CreatedAtUtc = d.CreatedAtUtc.AddMinutes(1); break;
                default: throw new ArgumentOutOfRangeException(nameof(fieldName));
            }

            var ex = Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, mutated));
            Assert.Equal("23514", ex.SqlState);
        }

        [Fact]
        public void AiFindingDraft_AllowsQmReviewFields_BlocksDelete_AndEnforcesUniqueAndChecks()
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out var ids);

            // Legitimate QM review update + new immutable decision record succeeds
            var reviewed = CloneSnapshot(prev);
            var draft = reviewed.AiFindingDrafts[0];
            draft.ReviewState = "EditedAndAcceptedByQualityManager";
            draft.QmFinalCategory = "OBSERVATION";
            draft.QmEditedSummaryAr = "ملخص معتمد من مدير الجودة";
            draft.QmDecisionReason = "مراجعة ميدانية";
            draft.QmDecidedByUserId = ids.UserId;
            draft.QmDecidedAtUtc = DateTime.UtcNow;
            draft.PromotedFindingId = ids.FindingId;
            draft.PromotedAtUtc = DateTime.UtcNow;
            reviewed.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
            {
                Id = Guid.NewGuid(),
                DraftId = ids.DraftId,
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                SequenceNumber = 2,
                DecisionAction = "EditAndAccept",
                PreviousReviewState = "ProposedByAi",
                NewReviewState = "EditedAndAcceptedByQualityManager",
                AiOriginalCategory = "REQUIRES_HUMAN_REVIEW",
                QmSelectedCategory = "OBSERVATION",
                EditedSummaryAr = "ملخص معتمد من مدير الجودة",
                DecisionReason = "مراجعة ميدانية",
                PromotedFindingId = ids.FindingId,
                DecidedByUserId = ids.UserId,
                CorrelationId = "CORR-DEC-2"
            });
            validator.ValidateCommit(prev, reviewed);

            // Deletion forbidden (23514)
            var deleted = CloneSnapshot(prev);
            deleted.AiDraftReviewDecisions.Clear();
            deleted.AiFindingDrafts.Clear();
            var delEx = Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, deleted));
            Assert.Equal("23514", delEx.SqlState);
            Assert.Equal("AI_DRAFT_DELETE_FORBIDDEN", delEx.ErrorCode);

            // Duplicate (RunId, CriterionCode) (23505)
            var dup = CloneSnapshot(prev);
            dup.AiFindingDrafts.Add(new AiFindingDraft
            {
                Id = Guid.NewGuid(),
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                CriterionCode = "CRIT-8.5.1",
                AdvisoryOnly = true,
                ReviewState = "ProposedByAi"
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dup)).SqlState);

            // Invalid ReviewState & AdvisoryOnly = false (23514)
            var badState = CloneSnapshot(prev);
            badState.AiFindingDrafts[0].ReviewState = "AutoApprovedByAi";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badState)).SqlState);

            var badAdv = CloneSnapshot(prev);
            badAdv.AiFindingDrafts[0].AdvisoryOnly = false;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badAdv)).SqlState);
        }

        // =====================================================================
        // D. AI Agent Trace Protections
        // =====================================================================

        [Fact]
        public void AiAgentTrace_EnforcesAppendOnly_UniqueRunSeq_AndChecks_WithoutUniqueTraceId()
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out var ids);

            // Inserting a second trace with same TraceId on different SequenceNumber is allowed per DEV06
            var withSecond = CloneSnapshot(prev);
            withSecond.AiAgentTraces.Add(new AiAgentTrace
            {
                Id = Guid.NewGuid(),
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                SequenceNumber = 2,
                TraceId = "TRC-SHARED-001",
                CriterionId = "CRIT-8.5.1",
                AgentRole = "COMPLIANCE",
                AgentStatus = "SUCCESS",
                ExecutionTimeMs = 0.0
            });
            validator.ValidateCommit(prev, withSecond);

            // Update forbidden (23514)
            var updated = CloneSnapshot(prev);
            updated.AiAgentTraces[0].OutputSummary = "tampered";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, updated)).SqlState);

            // Delete forbidden (23514)
            var deleted = CloneSnapshot(prev);
            deleted.AiAgentTraces.Clear();
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, deleted)).SqlState);

            // Duplicate (RunId, SequenceNumber) (23505)
            var dup = CloneSnapshot(prev);
            dup.AiAgentTraces.Add(new AiAgentTrace
            {
                Id = Guid.NewGuid(),
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                SequenceNumber = 1,
                TraceId = "TRC-DIFF",
                ExecutionTimeMs = 1.0
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dup)).SqlState);

            // SequenceNumber < 1 and negative ExecutionTimeMs (23514)
            var badSeq = CloneSnapshot(prev);
            badSeq.AiAgentTraces[0].SequenceNumber = 0;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badSeq)).SqlState);

            var badTime = CloneSnapshot(prev);
            badTime.AiAgentTraces[0].ExecutionTimeMs = -1.0;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badTime)).SqlState);
        }

        // =====================================================================
        // E. Quality Manager Decision History Protections
        // =====================================================================

        [Fact]
        public void AiDraftReviewDecision_EnforcesAppendOnly_UniqueDraftSeq_AndActionChecks()
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out var ids);

            // Update forbidden (23514)
            var updated = CloneSnapshot(prev);
            updated.AiDraftReviewDecisions[0].DecisionReason = "retroactive edit";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, updated)).SqlState);

            // Delete forbidden (23514)
            var deleted = CloneSnapshot(prev);
            deleted.AiDraftReviewDecisions.Clear();
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(prev, deleted)).SqlState);

            // Duplicate (DraftId, SequenceNumber) (23505)
            var dup = CloneSnapshot(prev);
            dup.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
            {
                Id = Guid.NewGuid(),
                DraftId = ids.DraftId,
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                SequenceNumber = 1,
                DecisionAction = "Accept",
                DecidedByUserId = ids.UserId
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dup)).SqlState);

            // Unsupported DecisionAction (23514)
            var badAction = CloneSnapshot(prev);
            badAction.AiDraftReviewDecisions[0].DecisionAction = "AutoPromote";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badAction)).SqlState);

            // Missing DecisionReason on Reject (23514)
            var rejectNoReason = CloneSnapshot(prev);
            rejectNoReason.AiDraftReviewDecisions[0].DecisionAction = "Reject";
            rejectNoReason.AiDraftReviewDecisions[0].DecisionReason = "   ";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, rejectNoReason)).SqlState);

            // Override without QmSelectedCategory (23514)
            var overrideNoCat = CloneSnapshot(prev);
            overrideNoCat.AiDraftReviewDecisions[0].DecisionAction = "Override";
            overrideNoCat.AiDraftReviewDecisions[0].DecisionReason = "Valid reason";
            overrideNoCat.AiDraftReviewDecisions[0].QmSelectedCategory = null;
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, overrideNoCat)).SqlState);

            // EditAndAccept without EditedSummaryAr (23514)
            var editNoSummary = CloneSnapshot(prev);
            editNoSummary.AiDraftReviewDecisions[0].DecisionAction = "EditAndAccept";
            editNoSummary.AiDraftReviewDecisions[0].DecisionReason = "Valid reason";
            editNoSummary.AiDraftReviewDecisions[0].EditedSummaryAr = "";
            Assert.Equal("23514", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, editNoSummary)).SqlState);
        }

        // =====================================================================
        // F. Foreign-Key Protections (Including Nullable Fields)
        // =====================================================================

        [Fact]
        public void AiCollections_EnforceAllForeignKeysIncludingNullableReferences()
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out _);
            var missingId = Guid.NewGuid();

            // Run FK: AuditId & RequestedByUserId
            var badRunAudit = CloneSnapshot(prev);
            badRunAudit.AiAnalysisRuns[0].AuditId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badRunAudit)).SqlState);

            var badRunUser = CloneSnapshot(prev);
            badRunUser.AiAnalysisRuns[0].RequestedByUserId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badRunUser)).SqlState);

            // RunEvidenceVersion FK: RunId, EvidenceVersionId, EvidenceDocumentId
            var badEvVer = CloneSnapshot(prev);
            badEvVer.AiAnalysisRunEvidenceVersions[0].EvidenceVersionId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badEvVer)).SqlState);

            var badEvDoc = CloneSnapshot(prev);
            badEvDoc.AiAnalysisRunEvidenceVersions[0].EvidenceDocumentId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badEvDoc)).SqlState);

            // Draft nullable FKs: IsoRequirementId, QmDecidedByUserId, PromotedFindingId
            var badDraftReq = CloneSnapshot(prev);
            badDraftReq.AiFindingDrafts[0].IsoRequirementId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badDraftReq)).SqlState);

            var badDraftDecider = CloneSnapshot(prev);
            badDraftDecider.AiFindingDrafts[0].QmDecidedByUserId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badDraftDecider)).SqlState);

            var badDraftFinding = CloneSnapshot(prev);
            badDraftFinding.AiFindingDrafts[0].PromotedFindingId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badDraftFinding)).SqlState);

            // Trace FK: RunId & AuditId
            var badTraceAudit = CloneSnapshot(prev);
            badTraceAudit.AiAgentTraces[0].AuditId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badTraceAudit)).SqlState);

            // Decision FK: DecidedByUserId & nullable PromotedFindingId
            var badDecUser = CloneSnapshot(prev);
            badDecUser.AiDraftReviewDecisions[0].DecidedByUserId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badDecUser)).SqlState);

            var badDecFinding = CloneSnapshot(prev);
            badDecFinding.AiDraftReviewDecisions[0].PromotedFindingId = missingId;
            Assert.Equal("23503", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, badDecFinding)).SqlState);
        }

        [Theory]
        [InlineData("RunEvidence.RunId")]
        [InlineData("Draft.RunId")]
        [InlineData("Draft.AuditId")]
        [InlineData("Trace.RunId")]
        [InlineData("Decision.DraftId")]
        [InlineData("Decision.RunId")]
        [InlineData("Decision.AuditId")]
        public void AiCollections_EnforceRemainingNonNullableForeignKeys_Independently(string targetCase)
        {
            var validator = new JsonIntegrityValidator();
            var proposed = CreateValidBaseSnapshot(out _);
            var missingId = Guid.NewGuid();

            switch (targetCase)
            {
                case "RunEvidence.RunId":
                    proposed.AiAnalysisRunEvidenceVersions[0].RunId = missingId;
                    break;
                case "Draft.RunId":
                    proposed.AiFindingDrafts[0].RunId = missingId;
                    break;
                case "Draft.AuditId":
                    proposed.AiFindingDrafts[0].AuditId = missingId;
                    break;
                case "Trace.RunId":
                    proposed.AiAgentTraces[0].RunId = missingId;
                    break;
                case "Decision.DraftId":
                    proposed.AiDraftReviewDecisions[0].DraftId = missingId;
                    break;
                case "Decision.RunId":
                    proposed.AiDraftReviewDecisions[0].RunId = missingId;
                    break;
                case "Decision.AuditId":
                    proposed.AiDraftReviewDecisions[0].AuditId = missingId;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(targetCase));
            }

            var ex = Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, proposed));
            Assert.Equal("23503", ex.SqlState);
        }

        [Fact]
        public void AiRunsAndDrafts_EnforceNotNullAndUniqueWithoutExtraNonEmptyCheck()
        {
            var validator = new JsonIntegrityValidator();
            var prev = CreateValidBaseSnapshot(out var ids);

            // 1. Single empty (non-null) SessionId is allowed by DEV06 SQL contract
            var oneEmptySession = CloneSnapshot(prev);
            oneEmptySession.AiAnalysisRuns[0].SessionId = string.Empty;
            validator.ValidateCommit(null, oneEmptySession);

            // 2. Duplicate empty SessionId is rejected by UNIQUE (23505)
            var dupEmptySession = CloneSnapshot(oneEmptySession);
            dupEmptySession.AiAnalysisRuns.Add(new AiAnalysisRun
            {
                Id = Guid.NewGuid(),
                AuditId = ids.AuditId,
                RunNumber = 2,
                SessionId = string.Empty,
                CorrelationId = "CORR-EMPTY-2",
                RequestedByUserId = ids.UserId,
                ExecutionStatus = "DEGRADED_NO_LLM",
                AdvisoryOnly = true
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dupEmptySession)).SqlState);

            // 3. Null SessionId is rejected by NOT NULL (23502)
            var nullSession = CloneSnapshot(prev);
            nullSession.AiAnalysisRuns[0].SessionId = null!;
            Assert.Equal("23502", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, nullSession)).SqlState);

            // 4. Single empty (non-null) CriterionCode is allowed by DEV06 SQL contract
            var oneEmptyCriterion = CloneSnapshot(prev);
            oneEmptyCriterion.AiFindingDrafts[0].CriterionCode = string.Empty;
            validator.ValidateCommit(null, oneEmptyCriterion);

            // 5. Duplicate (RunId, empty CriterionCode) is rejected by UNIQUE (23505)
            var dupEmptyCriterion = CloneSnapshot(oneEmptyCriterion);
            dupEmptyCriterion.AiFindingDrafts.Add(new AiFindingDraft
            {
                Id = Guid.NewGuid(),
                RunId = ids.RunId,
                AuditId = ids.AuditId,
                CriterionCode = string.Empty,
                AdvisoryOnly = true,
                ReviewState = "ProposedByAi"
            });
            Assert.Equal("23505", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, dupEmptyCriterion)).SqlState);

            // 6. Null CriterionCode is rejected by NOT NULL (23502)
            var nullCriterion = CloneSnapshot(prev);
            nullCriterion.AiFindingDrafts[0].CriterionCode = null!;
            Assert.Equal("23502", Assert.Throws<JsonStorageConstraintException>(() => validator.ValidateCommit(null, nullCriterion)).SqlState);
        }

        // =====================================================================
        // G. Real JSON Transaction & SaveChangesAsync Integration + Rollback
        // =====================================================================

        [Fact]
        public async Task RealJsonCommitPath_RejectsForbiddenMutations_RollsBackCleanly_AndAllowsRecordQmDecision()
        {
            var root = CreateTempRoot();
            using var provider = BuildIsolatedStorageProvider(root);
            var snap = CreateValidBaseSnapshot(out var ids);

            // 1. Persist valid synthetic AI history via real JsonIsoDbContext + JsonTransactionManager
            using (var scope1 = provider.CreateScope())
            {
                var db = scope1.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.OrganizationalUnits.AddRange(snap.OrganizationalUnits);
                db.Users.AddRange(snap.Users);
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = ids.UserId,
                    RoleName = "ROLE_QUALITY_MANAGER"
                });
                db.IsoStandards.AddRange(snap.IsoStandards);
                db.IsoClauses.AddRange(snap.IsoClauses);
                db.IsoRequirements.AddRange(snap.IsoRequirements);
                db.AuditCycles.AddRange(snap.AuditCycles);
                var originalAuditStatuses = snap.Audits.ToDictionary(a => a.Id, a => a.CurrentStatus);
                foreach (var a in snap.Audits) a.CurrentStatus = "Ready";
                db.Audits.AddRange(snap.Audits);
                db.EvidenceDocuments.AddRange(snap.EvidenceDocuments);
                db.EvidenceVersions.AddRange(snap.EvidenceVersions);
                db.AuditFindings.AddRange(snap.AuditFindings);
                db.AiAnalysisRuns.AddRange(snap.AiAnalysisRuns);
                db.AiAnalysisRunEvidenceVersions.AddRange(snap.AiAnalysisRunEvidenceVersions);
                db.AiFindingDrafts.AddRange(snap.AiFindingDrafts);
                db.AiAgentTraces.AddRange(snap.AiAgentTraces);
                await db.SaveChangesAsync();

                foreach (var a in snap.Audits) a.CurrentStatus = originalAuditStatuses[a.Id];
                await db.SaveChangesAsync();
            }

            // 2. Attempt forbidden AI-origin mutation via real SaveChangesAsync -> must throw & roll back
            using (var scope2 = provider.CreateScope())
            {
                var db = scope2.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var draft = await db.AiFindingDrafts.FirstAsync(d => d.Id == ids.DraftId);
                draft.AiSummaryAr = "تلاعب غير مشروع بملخص الذكاء الاصطناعي";

                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("AI_DRAFT_ORIGIN_IMMUTABLE", ex.ErrorCode);
            }

            // 3. Attempt forbidden deletion on append-only AiAgentTrace -> must throw & roll back
            using (var scope3 = provider.CreateScope())
            {
                var db = scope3.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var trace = await db.AiAgentTraces.FirstAsync(t => t.Id == ids.TraceId);
                db.AiAgentTraces.Remove(trace);

                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Equal("AI_TRACE_APPEND_ONLY_IMMUTABLE", ex.ErrorCode);
            }

            // 4. Verify committed state remains unchanged and original records remain readable
            using (var scope4 = provider.CreateScope())
            {
                var db = scope4.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var persistedDraft = await db.AiFindingDrafts.AsNoTracking().FirstAsync(d => d.Id == ids.DraftId);
                Assert.Equal("ملخص الذكاء الاصطناعي الأصلي", persistedDraft.AiSummaryAr);
                Assert.Equal(1, await db.AiAgentTraces.CountAsync());
            }

            // 5. Verify legitimate Quality Manager decision workflow succeeds via AiAdvisoryService.RecordQmDecisionAsync
            using (var scope5 = provider.CreateScope())
            {
                var db = scope5.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var storage = new LocalFileSystemStorageProvider(
                    Options.Create(new EvidenceSettings { EvidenceRootPath = root }),
                    NullLogger<LocalFileSystemStorageProvider>.Instance);
                var validator = new FileValidator(
                    Options.Create(new EvidenceSettings { EvidenceRootPath = root }),
                    NullLogger<FileValidator>.Instance);
                var policySvc = new PolicyService(db, storage, validator, NullLogger<PolicyService>.Instance);
                var aiClient = new AiAnalysisClient(
                    new System.Net.Http.HttpClient(),
                    Options.Create(new AiServiceSettings { Enabled = false }),
                    NullLogger<AiAnalysisClient>.Instance);
                var aiSvc = new AiAdvisoryService(
                    db,
                    aiClient,
                    storage,
                    policySvc,
                    Options.Create(new V1WorkspaceSettings { StorageRootPath = root }),
                    Options.Create(new AiServiceSettings { Enabled = false }),
                    NullLogger<AiAdvisoryService>.Instance);

                var updated = await aiSvc.RecordQmDecisionAsync(
                    ids.AuditId,
                    ids.DraftId.ToString("D"),
                    new QmDraftDecisionRequest
                    {
                        Decision = "EditAndAccept",
                        EditedSummaryAr = "ملخص مراجع ومعتمد من مدير الجودة",
                        OverrideReason = "تحقق ميداني مكتمل"
                    },
                    ids.UserId);

                Assert.Equal("EditedAndAcceptedByQualityManager", updated.ReviewState);
                Assert.Equal("ملخص مراجع ومعتمد من مدير الجودة", updated.QmEditedSummaryAr);
            }

            // 6. Verify persisted decision history and preserved original AI fields in a fresh context
            using (var scope6 = provider.CreateScope())
            {
                var db = scope6.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var finalDraft = await db.AiFindingDrafts.AsNoTracking().FirstAsync(d => d.Id == ids.DraftId);
                Assert.Equal("ملخص الذكاء الاصطناعي الأصلي", finalDraft.AiSummaryAr);
                Assert.Equal("EditedAndAcceptedByQualityManager", finalDraft.ReviewState);
                Assert.Equal(1, await db.AiDraftReviewDecisions.CountAsync(d => d.DraftId == ids.DraftId));
            }
        }
    }
}
