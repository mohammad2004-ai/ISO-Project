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
    public class Stage2_3RemainingReportFreezeAndSnapshotTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage2-3-test-{Guid.NewGuid():N}");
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
            string? contentSha256 = null)
        {
            var dto = new OfficialAuditReportDto
            {
                ReportNumber = reportNumber,
                ReportStatus = "Finalized",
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
                    FinalizedAtUtc = DefaultFinalizedAtUtc,
                    Signatures = new List<ReportSignatureRowDto> { new() { RoleAr = "مدير الجودة", RoleEn = "QM", NameAr = "QM", NameEn = "QM" } }
                },
                ChecklistAppendix = checklistId.HasValue
                    ? new ReportChecklistAppendixDto { ChecklistId = checklistId.Value, ChecklistVersion = checklistVersion ?? "1.0" }
                    : null
            };
            var sha = contentSha256 ?? AuditReportService.ComputeCanonicalContentSha256(dto, finalizedByUserId);
            dto.Section10Approvals.ContentSha256 = sha;
            return (JsonSerializer.Serialize(dto, CamelCaseTestOptions), sha);
        }

        private static string BuildCompleteReportSnapshotJson(Guid auditId, Guid? checklistId = null, string? checklistVersion = null, string reportNumber = "ZU-HC-2026-001", string? contentSha256 = null)
            => BuildCanonicalSnapshotWithSha(auditId, Guid.Empty, checklistId, checklistVersion, reportNumber, contentSha256).Json;

        private async Task<(Guid userId, Guid unitId, Guid stdId, Guid chkId, Guid auditId, Guid transitionId)> SeedAuditAsync(
            ServiceProvider sp,
            string status = "ReadyForClosure",
            bool includeFinalizedReport = true,
            bool bindChecklist = true)
        {
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
            var userId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var chkId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var transitionId = Guid.NewGuid();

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
                Id = transitionId,
                AuditId = auditId,
                FromStatus = "None",
                ToStatus = "Ready",
                TriggeredByUserId = userId,
                TransitionedAtUtc = new DateTime(2026, 2, 12, 0, 0, 0, DateTimeKind.Utc),
                Reason = "Initial transition",
                IdempotencyKey = $"init-{auditId:N}",
                Metadata = "{\"step\":1}"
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
                    "ZU-HC-2026-001");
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
            return (userId, unitId, stdId, chkId, auditId, transitionId);
        }

        private static AuditReportService BuildReportService(JsonIsoDbContext db) =>
            new(db, new AuditService(db), null!, null!, null!);

        private static string MutateSnapshotJson(string baseJson, Action<JsonObject> mutator)
        {
            var node = JsonNode.Parse(baseJson)!.AsObject();
            mutator(node);
            return node.ToJsonString();
        }

        private static async Task RewriteReportSnapshotOnDiskAsync(string root, Guid auditId, string snapshotJson)
        {
            var path = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.OfficialAuditReports));
            var json = await File.ReadAllTextAsync(path);
            using var doc = JsonDocument.Parse(json);
            var reports = JsonSerializer.Deserialize<List<OfficialAuditReport>>(doc.RootElement.GetProperty("records").GetRawText(), JsonEntitySerializer.SerializerOptions)!;
            var target = reports.Single(r => r.AuditId == auditId);
            target.SnapshotPayloadJson = snapshotJson;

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

        [Fact]
        public async Task SnapshotValidation_RejectsMissingNestedProperties()
        {
            var validMutations = new Action<JsonObject>[]
            {
                obj => obj["section1GeneralInfo"]!.AsObject().Remove("reportNumber"),
                obj => obj["section1GeneralInfo"]!.AsObject().Remove("auditedEntityCode"),
                obj => obj["section2AuditScope"]!.AsObject().Remove("scopeNarrativeAr"),
                obj => obj["section3Methodology"]!.AsObject().Remove("standardMethodologyAr"),
                obj => obj["section8OverallAssessment"]!.AsObject().Remove("complianceLevelAr"),
                obj => obj["section9Conclusion"]!.AsObject().Remove("conclusionAr"),
                obj => obj["section10Approvals"]!.AsObject().Remove("signatures")
            };

            foreach (var mutate in validMutations)
            {
                var root = CreateTempRoot();
                Guid userId, auditId, chkId;
                using (var sp1 = BuildProvider(root))
                {
                    (userId, _, _, chkId, auditId, _) = await SeedAuditAsync(sp1);
                }
                var mutatedJson = MutateSnapshotJson(BuildCompleteReportSnapshotJson(auditId, chkId, "1.0"), mutate);
                await RewriteReportSnapshotOnDiskAsync(root, auditId, mutatedJson);

                using var sp2 = BuildProvider(root);
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, userId));
                Assert.Contains(ex.ErrorCode, new[] { "FINALIZED_REPORT_SNAPSHOT_CORRUPT", "FINALIZED_REPORT_METADATA_MISMATCH" });
            }
        }

        [Fact]
        public async Task SnapshotValidation_RejectsInvalidNestedJsonKinds()
        {
            var mutations = new Action<JsonObject>[]
            {
                obj => obj["section4Strengths"] = 123,
                obj => obj["section10Approvals"]!["signatures"] = new JsonObject(),
                obj => obj["audit"]!["id"] = 42
            };

            foreach (var mutate in mutations)
            {
                var root = CreateTempRoot();
                Guid userId, auditId, chkId;
                using (var sp1 = BuildProvider(root))
                {
                    (userId, _, _, chkId, auditId, _) = await SeedAuditAsync(sp1);
                }
                var mutatedJson = MutateSnapshotJson(BuildCompleteReportSnapshotJson(auditId, chkId, "1.0"), mutate);
                await RewriteReportSnapshotOnDiskAsync(root, auditId, mutatedJson);

                using var sp2 = BuildProvider(root);
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, userId));
                Assert.Contains(ex.ErrorCode, new[] { "FINALIZED_REPORT_SNAPSHOT_CORRUPT", "FINALIZED_REPORT_METADATA_MISMATCH" });
            }
        }

        [Fact]
        public async Task SnapshotValidation_RejectsCrossFieldIdentityMismatches()
        {
            var mutations = new Action<JsonObject>[]
            {
                obj => obj["reportNumber"] = "ZU-HC-2026-999",
                obj => obj["section1GeneralInfo"]!["reportNumber"] = "ZU-HC-2026-999",
                obj => obj["audit"]!["id"] = Guid.NewGuid().ToString(),
                obj => obj["section10Approvals"]!["contentSha256"] = new string('d', 64)
            };

            foreach (var mutate in mutations)
            {
                var root = CreateTempRoot();
                Guid userId, auditId, chkId;
                using (var sp1 = BuildProvider(root))
                {
                    (userId, _, _, chkId, auditId, _) = await SeedAuditAsync(sp1);
                }
                var mutatedJson = MutateSnapshotJson(BuildCompleteReportSnapshotJson(auditId, chkId, "1.0"), mutate);
                await RewriteReportSnapshotOnDiskAsync(root, auditId, mutatedJson);

                using var sp2 = BuildProvider(root);
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var svc = BuildReportService(db);
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.BuildOfficialReportAsync(auditId, userId));
                Assert.Contains(ex.ErrorCode, new[] { "FINALIZED_REPORT_SNAPSHOT_CORRUPT", "FINALIZED_REPORT_METADATA_MISMATCH" });
            }
        }

        [Fact]
        public async Task SnapshotValidation_AcceptsValidEmptyArraysAndNullOptionalFields()
        {
            var root = CreateTempRoot();
            using var sp = BuildProvider(root);
            var (userId, _, _, _, auditId, _) = await SeedAuditAsync(sp, bindChecklist: false);

            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
            var svc = BuildReportService(db);
            var result = await svc.BuildOfficialReportAsync(auditId, userId);

            Assert.Equal("ZU-HC-2026-001", result.ReportNumber);
            Assert.Equal(auditId, result.Audit.Id);
            Assert.Empty(result.Section4Strengths);
            Assert.Empty(result.Section5NonConformities);
            Assert.Null(result.ChecklistAppendix);
        }

        [Fact]
        public async Task WorkflowTransitions_FinalizedAudit_RejectsUpdateDeleteReassignAndArbitraryInsert()
        {
            var root = CreateTempRoot();
            using var sp = BuildProvider(root);
            var (userId, unitId, stdId, chkId, auditId, transitionId) = await SeedAuditAsync(sp);

            Guid openAuditId;
            Guid openTransitionId;
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                openAuditId = Guid.NewGuid();
                openTransitionId = Guid.NewGuid();
                var openA = new Audit
                {
                    Id = openAuditId,
                    OrganizationalUnitId = unitId,
                    IsoStandardId = stdId,
                    InstitutionalChecklistId = chkId,
                    CurrentStatus = "Ready",
                    StartDate = DateTime.UtcNow.AddDays(-1),
                    EndDate = DateTime.UtcNow,
                    LeadAuditorUserId = userId
                };
                db.Audits.Add(openA);
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = openTransitionId,
                    AuditId = openAuditId,
                    FromStatus = "None",
                    ToStatus = "Ready",
                    TriggeredByUserId = userId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "Open transition"
                });
                await db.SaveChangesAsync();
                openA.CurrentStatus = "InProgress";
                await db.SaveChangesAsync();
            }

            // 1. Update scalar field on finalized audit transition -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var t = await db.WorkflowTransitions.SingleAsync(x => x.Id == transitionId);
                t.Reason = "Tampered reason";
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 2. Delete finalized audit transition -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var t = await db.WorkflowTransitions.SingleAsync(x => x.Id == transitionId);
                db.WorkflowTransitions.Remove(t);
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 3. Reassign finalized transition OUT to open audit -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var t = await db.WorkflowTransitions.SingleAsync(x => x.Id == transitionId);
                t.AuditId = openAuditId;
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 4. Reassign open transition IN to finalized audit -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var t = await db.WorkflowTransitions.SingleAsync(x => x.Id == openTransitionId);
                t.AuditId = auditId;
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 5. Insert arbitrary transition into finalized audit -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    FromStatus = "ReadyForClosure",
                    ToStatus = "InProgress",
                    TriggeredByUserId = userId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "Illegal reopen"
                });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 6. Open audit transition insert remains allowed
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = openAuditId,
                    FromStatus = "InProgress",
                    ToStatus = "InProgress",
                    TriggeredByUserId = userId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "Valid open audit note"
                });
                await db.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task WorkflowTransitions_AllowsLegitimateReadyForClosureToClosed_ThenFreezesClosedAudit()
        {
            var root = CreateTempRoot();
            Guid auditId;
            Guid userId;
            using (var sp = BuildProvider(root))
            {
                (userId, _, _, _, auditId, _) = await SeedAuditAsync(sp, status: "ReadyForClosure");

                // Attempt inserting 2 transitions during closure -> rejected
                using (var scope = sp.CreateScope())
                {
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
                        Reason = "Close 1"
                    });
                    db.WorkflowTransitions.Add(new WorkflowTransition
                    {
                        Id = Guid.NewGuid(),
                        AuditId = auditId,
                        FromStatus = "ReadyForClosure",
                        ToStatus = "Closed",
                        TriggeredByUserId = userId,
                        TransitionedAtUtc = DateTime.UtcNow,
                        Reason = "Close 2"
                    });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                }

                // Legitimate single ReadyForClosure -> Closed transition -> succeeds
                using (var scope = sp.CreateScope())
                {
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
                        Reason = "Official closure"
                    });
                    await db.SaveChangesAsync();
                }

                // Post-Closed append -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    db.WorkflowTransitions.Add(new WorkflowTransition
                    {
                        Id = Guid.NewGuid(),
                        AuditId = auditId,
                        FromStatus = "Closed",
                        ToStatus = "Closed",
                        TriggeredByUserId = userId,
                        TransitionedAtUtc = DateTime.UtcNow,
                        Reason = "Post-closed extra"
                    });
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                }
            }

            // Fresh ServiceProvider verifies persisted Closed state and 2 transitions from disk
            using var freshSp = BuildProvider(root);
            using var freshScope = freshSp.CreateScope();
            var freshDb = freshScope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
            var persistedAudit = await freshDb.Audits.SingleAsync(a => a.Id == auditId);
            var persistedTransitions = await freshDb.WorkflowTransitions.Where(t => t.AuditId == auditId).ToListAsync();
            Assert.Equal("Closed", persistedAudit.CurrentStatus);
            Assert.Equal(2, persistedTransitions.Count);
        }

        [Fact]
        public async Task EvidenceDocuments_ProtectedWhenReferencedByFinalizedAudit_MutableWhenOpenOnlyOrUnreferenced()
        {
            var root = CreateTempRoot();
            Guid protectedDocId;
            Guid sharedDocId;
            Guid openOnlyDocId;
            Guid unreferencedDocId;

            using (var sp = BuildProvider(root))
            {
                var (userId, unitId, stdId, chkId, finalizedAuditId, _) = await SeedAuditAsync(sp, status: "InProgress", includeFinalizedReport: false);

                Guid openAuditId;
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    openAuditId = Guid.NewGuid();
                    var openA2 = new Audit
                    {
                        Id = openAuditId,
                        OrganizationalUnitId = unitId,
                        IsoStandardId = stdId,
                        InstitutionalChecklistId = chkId,
                        CurrentStatus = "Ready",
                        StartDate = DateTime.UtcNow.AddDays(-1),
                        EndDate = DateTime.UtcNow,
                        LeadAuditorUserId = userId
                    };
                    db.Audits.Add(openA2);

                    protectedDocId = Guid.NewGuid();
                    sharedDocId = Guid.NewGuid();
                    openOnlyDocId = Guid.NewGuid();
                    unreferencedDocId = Guid.NewGuid();

                    db.EvidenceDocuments.AddRange(
                        new EvidenceDocument { Id = protectedDocId, OrganizationalUnitId = unitId, DocumentCode = "EV-PROT", Title = "Protected Doc", Category = "Policy", IsActive = true },
                        new EvidenceDocument { Id = sharedDocId, OrganizationalUnitId = unitId, DocumentCode = "EV-SHRD", Title = "Shared Doc", Category = "SOP", IsActive = true },
                        new EvidenceDocument { Id = openOnlyDocId, OrganizationalUnitId = unitId, DocumentCode = "EV-OPEN", Title = "Open Doc", Category = "Record", IsActive = true },
                        new EvidenceDocument { Id = unreferencedDocId, OrganizationalUnitId = unitId, DocumentCode = "EV-UNRF", Title = "Unref Doc", Category = "Guide", IsActive = true }
                    );

                    db.EvidenceVersions.AddRange(
                        new EvidenceVersion { Id = Guid.NewGuid(), EvidenceDocumentId = protectedDocId, AuditId = finalizedAuditId, VersionNumber = 1, StoragePath = "/p.pdf", Sha256Hash = new string('1', 64), UploadedByUserId = userId },
                        new EvidenceVersion { Id = Guid.NewGuid(), EvidenceDocumentId = sharedDocId, AuditId = finalizedAuditId, VersionNumber = 1, StoragePath = "/s1.pdf", Sha256Hash = new string('2', 64), UploadedByUserId = userId },
                        new EvidenceVersion { Id = Guid.NewGuid(), EvidenceDocumentId = sharedDocId, AuditId = openAuditId, VersionNumber = 2, StoragePath = "/s2.pdf", Sha256Hash = new string('3', 64), UploadedByUserId = userId },
                        new EvidenceVersion { Id = Guid.NewGuid(), EvidenceDocumentId = openOnlyDocId, AuditId = openAuditId, VersionNumber = 1, StoragePath = "/o.pdf", Sha256Hash = new string('4', 64), UploadedByUserId = userId }
                    );

                    await db.SaveChangesAsync();

                    // Now finalize finalizedAuditId
                    var finAudit = await db.Audits.SingleAsync(a => a.Id == finalizedAuditId);
                    finAudit.CurrentStatus = "ReadyForClosure";
                    var sha = new string('c', 64);
                    db.OfficialAuditReports.Add(new OfficialAuditReport
                    {
                        Id = Guid.NewGuid(),
                        AuditId = finalizedAuditId,
                        ReportNumber = "ZU-HC-2026-001",
                        ReportStatus = "Finalized",
                        ChecklistId = chkId,
                        ChecklistVersion = "1.0",
                        ContentSha256 = sha,
                        SnapshotPayloadJson = BuildCompleteReportSnapshotJson(finalizedAuditId, chkId, "1.0", "ZU-HC-2026-001", sha)
                    });
                    await db.SaveChangesAsync();
                }

                // Protected doc mutations (Title, IsActive, Delete) -> rejected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var doc = await db.EvidenceDocuments.SingleAsync(d => d.Id == protectedDocId);
                    doc.Title = "Tampered Title";
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                }

                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var doc = await db.EvidenceDocuments.SingleAsync(d => d.Id == protectedDocId);
                    doc.IsActive = false;
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                }

                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var doc = await db.EvidenceDocuments.SingleAsync(d => d.Id == protectedDocId);
                    db.EvidenceDocuments.Remove(doc);
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                }

                // Shared doc referenced by both open & finalized audits -> still protected
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var doc = await db.EvidenceDocuments.SingleAsync(d => d.Id == sharedDocId);
                    doc.DocumentCode = "EV-CHANGED";
                    var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23514", ex.SqlState);
                }

                // Open-only and unreferenced docs -> mutable
                using (var scope = sp.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                    var openDoc = await db.EvidenceDocuments.SingleAsync(d => d.Id == openOnlyDocId);
                    var unrefDoc = await db.EvidenceDocuments.SingleAsync(d => d.Id == unreferencedDocId);
                    openDoc.Title = "Updated Open Doc";
                    unrefDoc.Category = "Updated Guide";
                    await db.SaveChangesAsync();
                }
            }

            // Fresh provider verifies persisted updates on open-only/unreferenced and untouched protected doc
            using var freshSp = BuildProvider(root);
            using var freshScope = freshSp.CreateScope();
            var freshDb = freshScope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
            Assert.Equal("Protected Doc", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == protectedDocId)).Title);
            Assert.Equal("Updated Open Doc", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == openOnlyDocId)).Title);
            Assert.Equal("Updated Guide", (await freshDb.EvidenceDocuments.SingleAsync(d => d.Id == unreferencedDocId)).Category);
        }

        [Fact]
        public async Task AiDraftReviewDecisions_RejectsAppendOrReassignOnFinalizedAndClosedAudits_AllowsOpenAudits()
        {
            var root = CreateTempRoot();
            using var sp = BuildProvider(root);
            var (userId, unitId, stdId, chkId, finalizedAuditId, _) = await SeedAuditAsync(sp, status: "InProgress", includeFinalizedReport: false);

            Guid closedAuditId;
            Guid openAuditId;
            Guid openRunId;
            Guid openDraftId;
            Guid openDecisionId;
            Guid finalizedDraftId;
            Guid finalizedRunId;

            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                closedAuditId = Guid.NewGuid();
                openAuditId = Guid.NewGuid();

                    var clsA = new Audit
                    {
                        Id = closedAuditId,
                        OrganizationalUnitId = unitId,
                        IsoStandardId = stdId,
                        InstitutionalChecklistId = chkId,
                        CurrentStatus = "Ready",
                        StartDate = DateTime.UtcNow.AddDays(-5),
                        EndDate = DateTime.UtcNow.AddDays(-3),
                        LeadAuditorUserId = userId
                    };
                    var openA3 = new Audit
                    {
                        Id = openAuditId,
                        OrganizationalUnitId = unitId,
                        IsoStandardId = stdId,
                        InstitutionalChecklistId = chkId,
                        CurrentStatus = "Ready",
                        StartDate = DateTime.UtcNow.AddDays(-1),
                        EndDate = DateTime.UtcNow,
                        LeadAuditorUserId = userId
                    };
                    db.Audits.AddRange(clsA, openA3);
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(closedAuditId, userId));

                openRunId = Guid.NewGuid();
                finalizedRunId = Guid.NewGuid();
                db.AiAnalysisRuns.AddRange(
                    new AiAnalysisRun { Id = openRunId, AuditId = openAuditId, RunNumber = 1, SessionId = "s-open", CorrelationId = "c-open", RequestedByUserId = userId, ExecutionStatus = "COMPLETED_WITH_LLM" },
                    new AiAnalysisRun { Id = finalizedRunId, AuditId = finalizedAuditId, RunNumber = 1, SessionId = "s-fin", CorrelationId = "c-fin", RequestedByUserId = userId, ExecutionStatus = "COMPLETED_WITH_LLM" }
                );

                openDraftId = Guid.NewGuid();
                finalizedDraftId = Guid.NewGuid();
                db.AiFindingDrafts.AddRange(
                    new AiFindingDraft { Id = openDraftId, RunId = openRunId, AuditId = openAuditId, CriterionCode = "C1", ItemCode = "I1", ClauseNumber = "4.1", CriteriaText = "Text", AiConclusionCategory = "Minor", AiSummaryAr = "ملخص" },
                    new AiFindingDraft { Id = finalizedDraftId, RunId = finalizedRunId, AuditId = finalizedAuditId, CriterionCode = "C1", ItemCode = "I1", ClauseNumber = "4.1", CriteriaText = "Text", AiConclusionCategory = "Minor", AiSummaryAr = "ملخص" }
                );

                openDecisionId = Guid.NewGuid();
                db.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
                {
                    Id = openDecisionId,
                    DraftId = openDraftId,
                    RunId = openRunId,
                    AuditId = openAuditId,
                    SequenceNumber = 1,
                    DecisionAction = "Override",
                    PreviousReviewState = "ProposedByAi",
                    NewReviewState = "OverriddenByQualityManager",
                    AiOriginalCategory = "Minor",
                    QmSelectedCategory = "Major",
                    DecisionReason = "Initial override",
                    DecidedByUserId = userId
                });

                await db.SaveChangesAsync();

                // Now transition openAuditId/finalizedAuditId and close closedAuditId
                var finAudit = await db.Audits.SingleAsync(a => a.Id == finalizedAuditId);
                finAudit.CurrentStatus = "ReadyForClosure";
                var clsAudit = await db.Audits.SingleAsync(a => a.Id == closedAuditId);
                clsAudit.CurrentStatus = "Closed";
                var openAudit3 = await db.Audits.SingleAsync(a => a.Id == openAuditId);
                openAudit3.CurrentStatus = "InProgress";
                var sha = new string('c', 64);
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = finalizedAuditId,
                    ReportNumber = "ZU-HC-2026-001",
                    ReportStatus = "Finalized",
                    ChecklistId = chkId,
                    ChecklistVersion = "1.0",
                    ContentSha256 = sha,
                    SnapshotPayloadJson = BuildCompleteReportSnapshotJson(finalizedAuditId, chkId, "1.0", "ZU-HC-2026-001", sha)
                });
                await db.SaveChangesAsync();
            }

            // 1. Append new decision to finalized audit -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
                {
                    Id = Guid.NewGuid(),
                    DraftId = finalizedDraftId,
                    RunId = finalizedRunId,
                    AuditId = finalizedAuditId,
                    SequenceNumber = 1,
                    DecisionAction = "Reject",
                    PreviousReviewState = "AcceptedByQualityManager",
                    NewReviewState = "RejectedByQualityManager",
                    AiOriginalCategory = "Minor",
                    DecisionReason = "Post-finalization tamper",
                    DecidedByUserId = userId
                });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 2. Append new decision to closed audit -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
                {
                    Id = Guid.NewGuid(),
                    DraftId = finalizedDraftId,
                    RunId = finalizedRunId,
                    AuditId = closedAuditId,
                    SequenceNumber = 1,
                    DecisionAction = "Reject",
                    PreviousReviewState = "AcceptedByQualityManager",
                    NewReviewState = "RejectedByQualityManager",
                    AiOriginalCategory = "Minor",
                    DecisionReason = "Post-closure tamper",
                    DecidedByUserId = userId
                });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 3. Reassign existing open decision into finalized audit -> rejected
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var d = await db.AiDraftReviewDecisions.SingleAsync(x => x.Id == openDecisionId);
                d.AuditId = finalizedAuditId;
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 4. Append new decision to open audit -> succeeds
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
                {
                    Id = Guid.NewGuid(),
                    DraftId = openDraftId,
                    RunId = openRunId,
                    AuditId = openAuditId,
                    SequenceNumber = 2,
                    DecisionAction = "Accept",
                    PreviousReviewState = "OverriddenByQualityManager",
                    NewReviewState = "AcceptedByQualityManager",
                    AiOriginalCategory = "Minor",
                    DecisionReason = "Valid open review",
                    DecidedByUserId = userId
                });
                await db.SaveChangesAsync();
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
