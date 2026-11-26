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
    public class Stage2_4SnapshotAndLifecycleHardeningTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage2-4-test-{Guid.NewGuid():N}");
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

        private static readonly DateTime DefaultFinalizedAtUtc = new(2026, 3, 1, 10, 30, 0, DateTimeKind.Utc);

        private static readonly JsonSerializerOptions CamelCaseTestOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private static (string Json, string Sha256) BuildCanonicalSnapshotWithSha(
            Guid auditId,
            Guid finalizedByUserId,
            Guid? checklistId = null,
            string? checklistVersion = null,
            string reportNumber = "ZU-HC-2026-001",
            string? contentSha256 = null,
            DateTime? generatedAtUtc = null,
            bool uppercaseShaInSnap = false)
        {
            var dto = new OfficialAuditReportDto
            {
                ReportNumber = reportNumber,
                ReportStatus = "Finalized",
                GeneratedAtUtc = generatedAtUtc ?? new DateTime(2026, 3, 1, 10, 30, 0, DateTimeKind.Utc),
                Audit = new AuditDetailDto { Id = auditId, OrganizationalUnitCode = "HEALTH_CENTER", CurrentStatus = "ReadyForClosure" },
                SectionsCatalog = new[] { new ReportSectionDescriptor { SectionNumber = 1, Key = "s1", TitleAr = "معلومات", TitleEn = "Info" } },
                Section1GeneralInfo = new ReportSection1GeneralInfoDto
                {
                    ReportNumber = reportNumber,
                    AuditTypeCode = "Periodic",
                    AuditedEntityCode = "HEALTH_CENTER",
                    AuditedEntityAr = "المركز",
                    AuditedEntityEn = "HC",
                    AuditorNameAr = "المدقق",
                    CurrentAuditStatus = "ReadyForClosure"
                },
                Section2AuditScope = new ReportSection2AuditScopeDto
                {
                    ScopeNarrativeAr = "نطاق",
                    ScopeNarrativeEn = "Scope",
                    Requirements = new List<ReportScopeRequirementItemDto>
                    {
                        new() { ClauseNumber = "4.1", RequirementCode = "REQ-1", DescriptionAr = "وصف", DescriptionEn = "Desc", ApplicabilityStatus = "Applicable", NonApplicabilityJustification = null, EvidenceStateAr = "متوفر", EvidenceStateEn = "Available" }
                    }
                },
                Section3Methodology = new ReportSection3MethodologyDto
                {
                    ExecutionTraceSummaryAr = "منهجية",
                    ExecutionTraceSummaryEn = "Methodology",
                    WorkflowHistory = new List<AuditTransitionHistoryDto>
                    {
                        new() { Id = new Guid("11111111-1111-1111-1111-111111111111"), FromStatus = "None", ToStatus = "Draft", TriggeredByNameAr = "مدير الجودة", TransitionedAtUtc = new DateTime(2026, 2, 12, 0, 0, 0, DateTimeKind.Utc), Reason = "Init", IdempotencyKey = "k1" }
                    }
                },
                Section4Strengths = new List<ReportStrengthItemDto>
                {
                    new() { Index = 1, ClauseNumber = "4.1", RequirementCode = "REQ-1", DescriptionAr = "قوة", DescriptionEn = "Strength", EvidenceCitation = "EV-1" }
                },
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
                    Signatures = new List<ReportSignatureRowDto> { new() { RoleAr = "مدير الجودة", RoleEn = "QM", NameAr = "QM", NameEn = "QM", SignedAtUtc = null } }
                },
                ChecklistAppendix = checklistId.HasValue
                    ? new ReportChecklistAppendixDto
                    {
                        ChecklistId = checklistId.Value,
                        ChecklistVersion = checklistVersion ?? "1.0",
                        Items = new List<ReportChecklistAppendixItemDto>
                        {
                            new() { SequenceGlobal = 1, DomainCode = "D1", DomainScope = "Shared", DomainTitleAr = "مجال", DomainTitleEn = "Domain", QuestionCode = "Q1", QuestionTextAr = "سؤال", QuestionTextEn = "Question", AssessmentStatus = "Compliant", AuditorObservation = null, EvidenceSummary = "EV", FindingsSummary = "None" }
                        }
                    }
                    : null
            };
            var sha = contentSha256 ?? AuditReportService.ComputeCanonicalContentSha256(dto, finalizedByUserId);
            dto.Section10Approvals.ContentSha256 = uppercaseShaInSnap ? sha.ToUpperInvariant() : sha;
            return (JsonSerializer.Serialize(dto, CamelCaseTestOptions), sha);
        }

        private static string BuildCompleteReportSnapshotJson(
            Guid auditId,
            Guid? checklistId = null,
            string? checklistVersion = null,
            string reportNumber = "ZU-HC-2026-001",
            string? contentSha256 = null,
            DateTime? generatedAtUtc = null)
            => BuildCanonicalSnapshotWithSha(auditId, Guid.Empty, checklistId, checklistVersion, reportNumber, contentSha256, generatedAtUtc).Json;

        private async Task<(Guid userId, Guid unitId, Guid stdId, Guid chkId, Guid auditId)> SeedAuditAsync(
            ServiceProvider sp,
            string status = "ReadyForClosure",
            bool includeFinalizedReport = true,
            bool bindChecklist = true,
            DateTime? generatedAtUtc = null)
        {
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
            var userId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var chkId = Guid.NewGuid();
            var auditId = Guid.NewGuid();

            db.Users.Add(new User
            {
                Id = userId,
                Username = $"qm_{userId:N}".Substring(0, 16),
                Email = $"qm_{userId:N}@zu.edu.jo",
                FullNameAr = "مدير الجودة",
                FullNameEn = "Quality Manager",
                IsActive = true
            });
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                RoleName = "ROLE_QUALITY_MANAGER"
            });
            db.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = unitId,
                Code = "HEALTH_CENTER",
                NameAr = "المركز الطبي",
                NameEn = "Health Center",
                UnitType = "Unit",
                IsActive = true
            });
            db.IsoStandards.Add(new IsoStandard
            {
                Id = stdId,
                Code = $"ISO_{stdId:N}".Substring(0, 16),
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
                ChecklistCode = $"CHK_{chkId:N}".Substring(0, 16),
                Version = "1.0",
                TitleAr = "قائمة 1",
                TitleEn = "Checklist V1",
                Status = "Approved",
                IsActive = true
            });
            var audit = new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                InstitutionalChecklistId = bindChecklist ? chkId : null,
                CurrentStatus = "Ready",
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow,
                LeadAuditorUserId = userId
            };
            db.Audits.Add(audit);
            db.AuditAuthorizationGates.Add(MakeAuthorizedGate(auditId, userId));
            db.WorkflowTransitions.Add(new WorkflowTransition
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                FromStatus = "None",
                ToStatus = "Ready",
                TriggeredByUserId = userId,
                TransitionedAtUtc = new DateTime(2026, 2, 12, 0, 0, 0, DateTimeKind.Utc),
                Reason = "Initial transition",
                IdempotencyKey = $"init-{auditId:N}"
            });
            await db.SaveChangesAsync();

            if (!string.Equals(status, "Ready", StringComparison.Ordinal))
            {
                audit.CurrentStatus = status;
                await db.SaveChangesAsync();
            }

            if (includeFinalizedReport)
            {
                var (snapJson, sha) = BuildCanonicalSnapshotWithSha(
                    auditId,
                    userId,
                    bindChecklist ? chkId : null,
                    bindChecklist ? "1.0" : null,
                    "ZU-HC-2026-001",
                    generatedAtUtc: generatedAtUtc);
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
                    ChecklistId = bindChecklist ? chkId : null,
                    ChecklistVersion = bindChecklist ? "1.0" : null,
                    AuthorizationStatusSnapshot = "PendingCurrentAuthorization",
                    FinalizedByUserId = userId,
                    FinalizedAtUtc = DefaultFinalizedAtUtc,
                    ContentSha256 = sha,
                    SnapshotPayloadJson = snapJson
                });
            }

            await db.SaveChangesAsync();
            return (userId, unitId, stdId, chkId, auditId);
        }

        private static AuditReportService BuildReportService(JsonIsoDbContext db) =>
            new(db, new AuditService(db), null!, null!, null!);

        private static string MutateSnapshotJson(string baseJson, Action<JsonObject> mutator)
        {
            var node = JsonNode.Parse(baseJson)!.AsObject();
            mutator(node);
            return node.ToJsonString();
        }

        private static async Task RewriteReportOnDiskAsync(string root, Guid auditId, Action<OfficialAuditReport> mutateReport)
        {
            var path = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.OfficialAuditReports));
            var json = await File.ReadAllTextAsync(path);
            using var doc = JsonDocument.Parse(json);
            var reports = JsonSerializer.Deserialize<List<OfficialAuditReport>>(doc.RootElement.GetProperty("records").GetRawText(), JsonEntitySerializer.SerializerOptions)!;
            var target = reports.Single(r => r.AuditId == auditId);
            mutateReport(target);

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
        // Remediation A: Mandatory ContentSha256 Integrity
        // =====================================================================

        [Fact]
        public async Task RemediationA_ContentSha256_RejectsMissingNullEmptyWrongTypeMalformedAndMismatched()
        {
            var cases = new (Action<JsonObject> mutate, string expectedErrorCode)[]
            {
                (obj => obj["section10Approvals"]!.AsObject().Remove("contentSha256"), "FINALIZED_REPORT_SNAPSHOT_CORRUPT"),
                (obj => obj["section10Approvals"]!["contentSha256"] = null, "FINALIZED_REPORT_SNAPSHOT_CORRUPT"),
                (obj => obj["section10Approvals"]!["contentSha256"] = "", "FINALIZED_REPORT_SNAPSHOT_CORRUPT"),
                (obj => obj["section10Approvals"]!["contentSha256"] = 12345, "FINALIZED_REPORT_SNAPSHOT_CORRUPT"),
                (obj => obj["section10Approvals"]!["contentSha256"] = "not-a-valid-sha256", "FINALIZED_REPORT_SNAPSHOT_CORRUPT"),
                (obj => obj["section10Approvals"]!["contentSha256"] = new string('d', 64), "FINALIZED_REPORT_METADATA_MISMATCH")
            };

            foreach (var (mutate, expectedErrorCode) in cases)
            {
                var root = CreateTempRoot();
                Guid userId, chkId, auditId;
                using (var sp1 = BuildProvider(root))
                {
                    (userId, _, _, chkId, auditId) = await SeedAuditAsync(sp1);
                }

                var mutated = MutateSnapshotJson(BuildCanonicalSnapshotWithSha(auditId, userId, chkId, "1.0").Json, mutate);
                await RewriteReportOnDiskAsync(root, auditId, r => r.SnapshotPayloadJson = mutated);

                using var sp2 = BuildProvider(root);
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, userId));
                Assert.Equal(expectedErrorCode, ex.ErrorCode);
            }
        }

        [Fact]
        public async Task RemediationA_ContentSha256_RejectsMissingOrEmptyPersistedHash_AcceptsCaseInsensitiveMatch()
        {
            // 1. Missing/empty persisted OfficialAuditReport.ContentSha256 -> fails closed
            var rootBad = CreateTempRoot();
            Guid userIdBad, auditIdBad;
            using (var sp1 = BuildProvider(rootBad))
            {
                (userIdBad, _, _, _, auditIdBad) = await SeedAuditAsync(sp1);
            }
            await RewriteReportOnDiskAsync(rootBad, auditIdBad, r => r.ContentSha256 = "");

            using (var sp2 = BuildProvider(rootBad))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditIdBad, userIdBad));
                Assert.Equal("FINALIZED_REPORT_METADATA_MISMATCH", ex.ErrorCode);
            }

            // 2. Valid case-insensitive matching hash -> succeeds
            var rootGood = CreateTempRoot();
            Guid userIdGood, chkIdGood, auditIdGood;
            using (var sp1 = BuildProvider(rootGood))
            {
                (userIdGood, _, _, chkIdGood, auditIdGood) = await SeedAuditAsync(sp1);
            }
            var (upperSnap, expectedSha) = BuildCanonicalSnapshotWithSha(auditIdGood, userIdGood, chkIdGood, "1.0", uppercaseShaInSnap: true);
            await RewriteReportOnDiskAsync(rootGood, auditIdGood, r => r.SnapshotPayloadJson = upperSnap);

            using (var sp2 = BuildProvider(rootGood))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var dto = await svc.BuildOfficialReportAsync(auditIdGood, userIdGood);
                Assert.Equal(expectedSha.ToUpperInvariant(), dto.Section10Approvals.ContentSha256);
            }
        }

        // =====================================================================
        // Remediation B: Preserve Finalized GeneratedAtUtc
        // =====================================================================

        [Fact]
        public async Task RemediationB_GeneratedAtUtc_PreservedAcrossSeparateProviders_AndRejectsMissingOrCorrupt()
        {
            var expectedTimestamp = new DateTime(2025, 11, 15, 8, 45, 12, DateTimeKind.Utc);
            var root = CreateTempRoot();
            Guid userId, auditId;
            using (var sp1 = BuildProvider(root))
            {
                (userId, _, _, _, auditId) = await SeedAuditAsync(sp1, generatedAtUtc: expectedTimestamp);
            }

            // Read 1 from fresh provider
            using (var sp2 = BuildProvider(root))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var r1 = await svc.BuildOfficialReportAsync(auditId, userId);
                Assert.Equal(expectedTimestamp, r1.GeneratedAtUtc);
            }

            // Read 2 from another fresh provider
            using (var sp3 = BuildProvider(root))
            using (var scope = sp3.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var r2 = await svc.BuildOfficialReportAsync(auditId, userId);
                Assert.Equal(expectedTimestamp, r2.GeneratedAtUtc);
            }

            // Corrupt / missing / default generatedAtUtc cases -> rejected
            var badTimestamps = new Action<JsonObject>[]
            {
                obj => obj.Remove("generatedAtUtc"),
                obj => obj["generatedAtUtc"] = null,
                obj => obj["generatedAtUtc"] = "not-a-date",
                obj => obj["generatedAtUtc"] = "0001-01-01T00:00:00Z"
            };

            foreach (var mutate in badTimestamps)
            {
                var badRoot = CreateTempRoot();
                Guid badUserId, badChkId, badAuditId;
                using (var sp1 = BuildProvider(badRoot))
                {
                    (badUserId, _, _, badChkId, badAuditId) = await SeedAuditAsync(sp1);
                }
                var mutated = MutateSnapshotJson(BuildCompleteReportSnapshotJson(badAuditId, badChkId, "1.0"), mutate);
                await RewriteReportOnDiskAsync(badRoot, badAuditId, r => r.SnapshotPayloadJson = mutated);

                using var sp2 = BuildProvider(badRoot);
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(badAuditId, badUserId));
                Assert.Equal("FINALIZED_REPORT_SNAPSHOT_CORRUPT", ex.ErrorCode);
            }
        }

        // =====================================================================
        // Remediation C: Strict JSON Array Element Validation
        // =====================================================================

        [Fact]
        public async Task RemediationC_ArrayElementValidation_RejectsInvalidElementsBeforeExport_AllowsValidEmptyAndNullable()
        {
            var badArrayMutations = new Action<JsonObject>[]
            {
                obj => obj["section10Approvals"]!["signatures"] = new JsonArray((JsonNode?)null),
                obj => obj["section10Approvals"]!["signatures"] = new JsonArray("bad-string"),
                obj => obj["section10Approvals"]!["signatures"] = new JsonArray(new JsonObject()),
                obj => obj["section10Approvals"]!["signatures"]![0]!["signedAtUtc"] = 123,
                obj => obj["section4Strengths"] = new JsonArray((JsonNode?)null),
                obj => obj["section4Strengths"] = new JsonArray(42),
                obj => obj["section4Strengths"] = new JsonArray(new JsonObject()),
                obj => obj["section4Strengths"]![0]!["index"] = "not-a-number",
                obj => obj["section2AuditScope"]!["requirements"] = new JsonArray((JsonNode?)null),
                obj => obj["section2AuditScope"]!["requirements"] = new JsonArray(true),
                obj => obj["section3Methodology"]!["workflowHistory"] = new JsonArray((JsonNode?)null),
                obj => obj["checklistAppendix"]!["items"] = new JsonArray(new JsonObject())
            };

            foreach (var mutate in badArrayMutations)
            {
                var root = CreateTempRoot();
                Guid userId, chkId, auditId;
                using (var sp1 = BuildProvider(root))
                {
                    (userId, _, _, chkId, auditId) = await SeedAuditAsync(sp1);
                }
                var mutated = MutateSnapshotJson(BuildCanonicalSnapshotWithSha(auditId, userId, chkId, "1.0").Json, mutate);
                await RewriteReportOnDiskAsync(root, auditId, r => r.SnapshotPayloadJson = mutated);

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

            // Valid empty arrays + nullable properties -> succeeds cleanly
            var validRoot = CreateTempRoot();
            Guid validUserId, validChkId, validAuditId;
            using (var sp1 = BuildProvider(validRoot))
            {
                (validUserId, _, _, validChkId, validAuditId) = await SeedAuditAsync(sp1);
            }
            var validEmptyJson = MutateSnapshotJson(BuildCompleteReportSnapshotJson(validAuditId, validChkId, "1.0"), obj =>
            {
                obj["section4Strengths"] = new JsonArray();
                obj["section2AuditScope"]!["requirements"] = new JsonArray();
                obj["section3Methodology"]!["workflowHistory"] = new JsonArray();
                obj["checklistAppendix"]!["items"] = new JsonArray();
            });
            var validEmptyDto = JsonSerializer.Deserialize<OfficialAuditReportDto>(validEmptyJson, CamelCaseTestOptions)!;
            var validEmptySha = AuditReportService.ComputeCanonicalContentSha256(validEmptyDto, validUserId);
            validEmptyDto.Section10Approvals.ContentSha256 = validEmptySha;
            var finalEmptyJson = JsonSerializer.Serialize(validEmptyDto, CamelCaseTestOptions);
            await RewriteReportOnDiskAsync(validRoot, validAuditId, r =>
            {
                r.ContentSha256 = validEmptySha;
                r.SnapshotPayloadJson = finalEmptyJson;
            });

            using (var sp2 = BuildProvider(validRoot))
            using (var scope = sp2.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var dto = await svc.BuildOfficialReportAsync(validAuditId, validUserId);
                Assert.Empty(dto.Section4Strengths);
                Assert.Empty(dto.Section2AuditScope.Requirements);
                Assert.Empty(dto.Section3Methodology.WorkflowHistory);
                Assert.Empty(dto.ChecklistAppendix!.Items);
            }
        }

        // =====================================================================
        // Remediation D: Narrow WorkflowTransition Initial-Record Exception
        // =====================================================================

        [Fact]
        public async Task RemediationD_InitialAndClosureWorkflowTransitionRules_EnforcedStrictly()
        {
            var root = CreateTempRoot();
            Guid userId, unitId, stdId, chkId;
            using (var sp = BuildProvider(root))
            {
                (userId, unitId, stdId, chkId, _) = await SeedAuditAsync(sp, status: "Draft", includeFinalizedReport: false);

                // 1. Valid normal initial transition (None -> Draft)
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var id1 = Guid.NewGuid();
                    db.Audits.Add(new Audit { Id = id1, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id1, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init Draft" });
                    await db.SaveChangesAsync();
                }

                // 2. Valid normal initial transition (None -> Ready)
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var id2 = Guid.NewGuid();
                    db.Audits.Add(new Audit { Id = id2, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id2, FromStatus = "None", ToStatus = "Ready", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init Ready" });
                    await db.SaveChangesAsync();
                }

                // 3. Invalid initial transition with mismatched ToStatus (on finalized new audit) -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var id3 = Guid.NewGuid();
                    var sha = new string('c', 64);
                    db.Audits.Add(new Audit { Id = id3, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                    db.AuditAuthorizationGates.Add(MakeAuthorizedGate(id3, userId));
                    db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = id3, ReportNumber = "ZU-HC-2026-303", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = sha, SnapshotPayloadJson = BuildCompleteReportSnapshotJson(id3, chkId, "1.0", "ZU-HC-2026-303", sha) });
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id3, FromStatus = "None", ToStatus = "Ready", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Mismatched ToStatus" });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                    Assert.Equal("INVALID_INITIAL_WORKFLOW_TRANSITION", ex.ErrorCode);
                }

                // 4. More than one initial transition for same newly created audit (in finalizedAuditIds) -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var id4 = Guid.NewGuid();
                    var sha = new string('c', 64);
                    db.Audits.Add(new Audit { Id = id4, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                    db.AuditAuthorizationGates.Add(MakeAuthorizedGate(id4, userId));
                    db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = id4, ReportNumber = "ZU-HC-2026-404", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = sha, SnapshotPayloadJson = BuildCompleteReportSnapshotJson(id4, chkId, "1.0", "ZU-HC-2026-404", sha) });
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id4, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init 1" });
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id4, FromStatus = "None", ToStatus = "Draft", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Init 2" });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                    Assert.Equal("INVALID_INITIAL_WORKFLOW_TRANSITION", ex.ErrorCode);
                }

                // 5. New audit inserted directly as Closed -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var id5 = Guid.NewGuid();
                    db.Audits.Add(new Audit { Id = id5, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Closed", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                    Assert.Equal("DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE", ex.ErrorCode);
                }

                // 6. New Closed audit with arbitrary initial transition -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var id6 = Guid.NewGuid();
                    db.Audits.Add(new Audit { Id = id6, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Closed", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId });
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = id6, FromStatus = "None", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Bypass" });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                    Assert.Equal("DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE", ex.ErrorCode);
                }

                // 8. Existing audit closure without required authorized gate -> rejected
                Guid unauthAuditId = Guid.NewGuid();
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var ua = new Audit { Id = unauthAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId };
                    db.Audits.Add(ua);
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = unauthAuditId, FromStatus = "None", ToStatus = "Ready", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Seed" });
                    await db.SaveChangesAsync();
                    ua.CurrentStatus = "ReadyForClosure";
                    await db.SaveChangesAsync();
                }
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var a = await db.Audits.SingleAsync(x => x.Id == unauthAuditId);
                    a.CurrentStatus = "Closed";
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = unauthAuditId, FromStatus = "ReadyForClosure", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "No gate" });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                    Assert.Equal("DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE", ex.ErrorCode);
                }

                // 7, 9, 10. Existing authorized ReadyForClosure -> Closed: multiple rejected, single valid, post-Closed rejected
                Guid authAuditId = Guid.NewGuid();
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var aa = new Audit { Id = authAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Ready", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId };
                    db.Audits.Add(aa);
                    db.AuditAuthorizationGates.Add(MakeAuthorizedGate(authAuditId, userId));
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authAuditId, FromStatus = "None", ToStatus = "Ready", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Seed" });
                    await db.SaveChangesAsync();
                    aa.CurrentStatus = "ReadyForClosure";
                    await db.SaveChangesAsync();
                }
                // 9. Multiple closure transitions -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var a = await db.Audits.SingleAsync(x => x.Id == authAuditId);
                    a.CurrentStatus = "Closed";
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authAuditId, FromStatus = "ReadyForClosure", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "C1" });
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authAuditId, FromStatus = "ReadyForClosure", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "C2" });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                    Assert.Equal("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", ex.ErrorCode);
                }
                // 7. Single authorized ReadyForClosure -> Closed -> succeeds
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var a = await db.Audits.SingleAsync(x => x.Id == authAuditId);
                    a.CurrentStatus = "Closed";
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authAuditId, FromStatus = "ReadyForClosure", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Close" });
                    await db.SaveChangesAsync();
                }
                // 10. Transition added after Closed -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    db.WorkflowTransitions.Add(new WorkflowTransition { Id = Guid.NewGuid(), AuditId = authAuditId, FromStatus = "Closed", ToStatus = "Closed", TriggeredByUserId = userId, TransitionedAtUtc = DateTime.UtcNow, Reason = "Post-closed" });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                    Assert.Equal("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", ex.ErrorCode);
                }
            }
        }

        // =====================================================================
        // Remediation E: EvidenceDocument Reference-Path Tests
        // =====================================================================

        [Fact]
        public async Task RemediationE_EvidenceDocuments_ChecklistLinkAndRequirementMappingPaths_ProtectedOnDisk()
        {
            var root = CreateTempRoot();
            Guid chkLinkDocId, reqMapDocId, sharedDocId, openDocId, unrefDocId;

            using (var sp = BuildProvider(root))
            {
                var (userId, unitId, stdId, _, _) = await SeedAuditAsync(sp, status: "InProgress", includeFinalizedReport: false, bindChecklist: false);

                Guid finalizedAuditId = Guid.NewGuid();
                Guid openAuditId = Guid.NewGuid();
                Guid chk2Id = Guid.NewGuid();
                Guid reqItemId = Guid.NewGuid();
                Guid isoReqId = Guid.NewGuid();
                chkLinkDocId = Guid.NewGuid();
                reqMapDocId = Guid.NewGuid();
                sharedDocId = Guid.NewGuid();
                openDocId = Guid.NewGuid();
                unrefDocId = Guid.NewGuid();

                var chkLinkVerId = Guid.NewGuid();
                var reqMapVerId = Guid.NewGuid();
                var sharedVerId = Guid.NewGuid();
                var openVerId = Guid.NewGuid();

                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var isoClauseId = Guid.NewGuid();
                    var domainId = Guid.NewGuid();
                    db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chk2Id, ChecklistCode = $"CHK2_{chk2Id:N}".Substring(0, 16), Version = "1.0", TitleAr = "قائمة 2", TitleEn = "Checklist 2", Status = "Approved", IsActive = false });
                    db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = domainId, ChecklistId = chk2Id, DomainCode = "D1", TitleAr = "مجال", TitleEn = "Domain" });
                    db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = reqItemId, DomainId = domainId, EvidenceCode = "EV-ITEM-1", SequenceInDomain = 1, EvidenceNameAr = "دليل", EvidenceNameEn = "Evidence" });
                    db.Audits.AddRange(
                        new Audit { Id = finalizedAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chk2Id, CurrentStatus = "Ready", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId },
                        new Audit { Id = openAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chk2Id, CurrentStatus = "Ready", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), LeadAuditorUserId = userId }
                    );
                    db.AuditAuthorizationGates.Add(MakeAuthorizedGate(finalizedAuditId, userId));
                    db.IsoClauses.Add(new IsoClause { Id = isoClauseId, IsoStandardId = stdId, ClauseNumber = "4.1", TitleAr = "بند", TitleEn = "Clause" });
                    db.IsoRequirements.Add(new IsoRequirement { Id = isoReqId, IsoClauseId = isoClauseId, RequirementCode = "REQ-4.1", DescriptionAr = "متطلب", DescriptionEn = "Req" });

                    db.EvidenceDocuments.AddRange(
                        new EvidenceDocument { Id = chkLinkDocId, OrganizationalUnitId = unitId, DocumentCode = "DOC-CHK", Title = "Checklist Linked Doc", Category = "Policy", IsActive = true },
                        new EvidenceDocument { Id = reqMapDocId, OrganizationalUnitId = unitId, DocumentCode = "DOC-MAP", Title = "Mapping Linked Doc", Category = "SOP", IsActive = true },
                        new EvidenceDocument { Id = sharedDocId, OrganizationalUnitId = unitId, DocumentCode = "DOC-SHR", Title = "Shared Doc", Category = "Record", IsActive = true },
                        new EvidenceDocument { Id = openDocId, OrganizationalUnitId = unitId, DocumentCode = "DOC-OPN", Title = "Open Doc", Category = "Form", IsActive = true },
                        new EvidenceDocument { Id = unrefDocId, OrganizationalUnitId = unitId, DocumentCode = "DOC-UNR", Title = "Unref Doc", Category = "Guide", IsActive = true }
                    );

                    // Note: AuditId = null on EvidenceVersion so protection is proved strictly via AuditChecklistEvidenceLink / EvidenceRequirementMapping
                    db.EvidenceVersions.AddRange(
                        new EvidenceVersion { Id = chkLinkVerId, EvidenceDocumentId = chkLinkDocId, AuditId = null, VersionNumber = 1, StoragePath = "/chk.pdf", Sha256Hash = new string('1', 64), UploadedByUserId = userId, TechnicalValidationStatus = "Passed", FileSecurityScanStatus = "Passed", ScannerIdentity = "ClamAV-Test", ScannerName = "ClamAV", ScannerEngineVersion = "1.0.0", ScanReportCorrelationId = "scan-1", SecurityScannedAtUtc = DateTime.UtcNow, ScannedFileSha256 = new string('1', 64) },
                        new EvidenceVersion { Id = reqMapVerId, EvidenceDocumentId = reqMapDocId, AuditId = null, VersionNumber = 1, StoragePath = "/map.pdf", Sha256Hash = new string('2', 64), UploadedByUserId = userId, TechnicalValidationStatus = "Passed", FileSecurityScanStatus = "Passed", ScannerIdentity = "ClamAV-Test", ScannerName = "ClamAV", ScannerEngineVersion = "1.0.0", ScanReportCorrelationId = "scan-2", SecurityScannedAtUtc = DateTime.UtcNow, ScannedFileSha256 = new string('2', 64) },
                        new EvidenceVersion { Id = sharedVerId, EvidenceDocumentId = sharedDocId, AuditId = null, VersionNumber = 1, StoragePath = "/shr.pdf", Sha256Hash = new string('3', 64), UploadedByUserId = userId, TechnicalValidationStatus = "Passed", FileSecurityScanStatus = "Passed", ScannerIdentity = "ClamAV-Test", ScannerName = "ClamAV", ScannerEngineVersion = "1.0.0", ScanReportCorrelationId = "scan-3", SecurityScannedAtUtc = DateTime.UtcNow, ScannedFileSha256 = new string('3', 64) },
                        new EvidenceVersion { Id = openVerId, EvidenceDocumentId = openDocId, AuditId = openAuditId, VersionNumber = 1, StoragePath = "/opn.pdf", Sha256Hash = new string('4', 64), UploadedByUserId = userId, TechnicalValidationStatus = "Passed", FileSecurityScanStatus = "Passed", ScannerIdentity = "ClamAV-Test", ScannerName = "ClamAV", ScannerEngineVersion = "1.0.0", ScanReportCorrelationId = "scan-4", SecurityScannedAtUtc = DateTime.UtcNow, ScannedFileSha256 = new string('4', 64) }
                    );

                    db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = finalizedAuditId, RequiredEvidenceItemId = reqItemId, EvidenceDocumentId = chkLinkDocId, EvidenceVersionId = chkLinkVerId, IsActive = true });
                    db.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping { Id = Guid.NewGuid(), AuditId = finalizedAuditId, IsoRequirementId = isoReqId, EvidenceVersionId = reqMapVerId, IsActive = true });
                    db.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping { Id = Guid.NewGuid(), AuditId = finalizedAuditId, IsoRequirementId = isoReqId, EvidenceVersionId = sharedVerId, IsActive = true });
                    db.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping { Id = Guid.NewGuid(), AuditId = openAuditId, IsoRequirementId = isoReqId, EvidenceVersionId = sharedVerId, IsActive = true });

                    await db.SaveChangesAsync();

                    // Finalize finalizedAuditId
                    var finAudit = await db.Audits.SingleAsync(a => a.Id == finalizedAuditId);
                    finAudit.CurrentStatus = "ReadyForClosure";
                    var sha = new string('c', 64);
                    db.OfficialAuditReports.Add(new OfficialAuditReport
                    {
                        Id = Guid.NewGuid(),
                        AuditId = finalizedAuditId,
                        ReportNumber = "ZU-HC-2026-001",
                        ReportStatus = "Finalized",
                        ChecklistId = chk2Id,
                        ChecklistVersion = "1.0",
                        ContentSha256 = sha,
                        SnapshotPayloadJson = BuildCompleteReportSnapshotJson(finalizedAuditId, chk2Id, "1.0", "ZU-HC-2026-001", sha)
                    });
                    await db.SaveChangesAsync();
                }

                // A. AuditChecklistEvidenceLinks-only reference: update & delete rejected
                foreach (var targetId in new[] { chkLinkDocId, reqMapDocId, sharedDocId })
                {
                    using (var scope = sp.CreateScope())
                    {
                        var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                        var doc = await db.EvidenceDocuments.SingleAsync(d => d.Id == targetId);
                        doc.Title = "Tampered Title";
                        var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                        Assert.Equal("23514", ex.SqlState);
                        Assert.Equal("POST_FINALIZATION_CHECKLIST_IMMUTABLE", ex.ErrorCode);
                    }
                    using (var scope = sp.CreateScope())
                    {
                        var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                        var doc = await db.EvidenceDocuments.SingleAsync(d => d.Id == targetId);
                        db.EvidenceDocuments.Remove(doc);
                        var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                        Assert.Equal("23514", ex.SqlState);
                        Assert.Equal("POST_FINALIZATION_CHECKLIST_IMMUTABLE", ex.ErrorCode);
                    }
                }

                // D. Open-only and unreferenced documents remain mutable
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var openDoc = await db.EvidenceDocuments.SingleAsync(d => d.Id == openDocId);
                    var unrefDoc = await db.EvidenceDocuments.SingleAsync(d => d.Id == unrefDocId);
                    openDoc.Title = "Updated Open Doc";
                    unrefDoc.Title = "Updated Unref Doc";
                    await db.SaveChangesAsync();
                }
            }

            // Fresh provider verifies disk state unchanged for protected docs and updated for open/unreferenced docs
            using var freshSp = BuildProvider(root);
            using var freshScope = freshSp.CreateScope();
            var freshDb = freshScope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
            Assert.Equal("Checklist Linked Doc", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == chkLinkDocId)).Title);
            Assert.Equal("Mapping Linked Doc", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == reqMapDocId)).Title);
            Assert.Equal("Shared Doc", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == sharedDocId)).Title);
            Assert.Equal("Updated Open Doc", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == openDocId)).Title);
            Assert.Equal("Updated Unref Doc", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == unrefDocId)).Title);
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
