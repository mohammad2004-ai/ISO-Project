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

namespace ZU.IsoSystem.Api.Tests
{
    public class Stage6V2CatalogueImportAndActivationTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage6-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            _tempRoots.Add(path);
            return path;
        }

        private static ServiceProvider BuildProvider(string rootPath, Action<JsonStorageOptions>? configure = null)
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
                configure?.Invoke(opts);
            });

            services.AddSingleton<IJsonConcurrencyManager, JsonConcurrencyManager>();
            services.AddSingleton<IJsonIntegrityValidator, JsonIntegrityValidator>();
            services.AddSingleton<IJsonRecoveryService, JsonRecoveryService>();
            services.AddSingleton<IJsonStore, FileSystemJsonStore>();
            services.AddSingleton<IJsonTransactionManager, JsonTransactionManager>();
            services.AddSingleton<IJsonBackupService, JsonBackupService>();

            services.AddScoped<JsonIsoDbContext>();
            services.AddScoped<IsoDbContext>(sp => sp.GetRequiredService<JsonIsoDbContext>());
            services.AddScoped<ILegacyAuditChecklistBackfillService, LegacyAuditChecklistBackfillService>();
            services.AddScoped<IV2CatalogueImportService, V2CatalogueImportService>();
            return services.BuildServiceProvider();
        }

        private static Dictionary<string, byte[]> CaptureStoreBytes(string root)
        {
            var map = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(root, file)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/');
                map[rel] = File.ReadAllBytes(file);
            }
            return map;
        }

        private static async Task<(Guid qmId, Guid unitId, Guid stdId, Guid v1ChkId, Guid v1DomId, Guid v1QId, Guid v1EvId, Guid auditId)> SeedV1BaselineAsync(
            ServiceProvider sp,
            bool bindAudit = true,
            bool includeFinalizedReport = true)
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
            var auditId = Guid.NewGuid();

            db.Users.Add(new User { Id = qmId, Username = "qm.s6", Email = "qm.s6@zu.edu.jo", FullNameAr = "مدير الجودة", FullNameEn = "Quality Manager", IsActive = true });
            db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = "ROLE_QUALITY_MANAGER" });
            db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "المركز الصحي", NameEn = "Health Center", UnitType = "Unit", IsActive = true });
            db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آيزو", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });

            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = v1ChkId,
                ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK",
                Version = "1.0",
                TitleAr = "قائمة V1",
                TitleEn = "V1 Book",
                SourceDocumentName = "v1.pdf",
                SourceFormCode = "TOP-0365",
                SourceSha256 = new string('1', 64),
                Status = "Approved",
                IsActive = true
            });
            db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
            {
                Id = v1DomId,
                ChecklistId = v1ChkId,
                DomainCode = "HC-V1-01",
                DomainScope = "UnitSpecific",
                ApplicableUnitCode = "HEALTH_CENTER",
                SequenceOrder = 1,
                TitleAr = "مجال V1",
                TitleEn = "V1 Domain"
            });
            db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
            {
                Id = v1QId,
                DomainId = v1DomId,
                QuestionCode = "HC-V1-Q01",
                SequenceInDomain = 1,
                SequenceGlobal = 1,
                QuestionTextAr = "سؤال V1",
                QuestionTextEn = "V1 Question",
                IsoClauseHint = "4.1"
            });
            db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem
            {
                Id = v1EvId,
                DomainId = v1DomId,
                EvidenceCode = "HC-V1-E01",
                SequenceInDomain = 1,
                EvidenceNameAr = "دليل V1",
                EvidenceNameEn = "V1 Evidence",
                IsoClauseHint = "4.1"
            });
            db.InstitutionalQuestionRequiredEvidences.Add(new InstitutionalQuestionRequiredEvidence
            {
                Id = Guid.NewGuid(),
                QuestionId = v1QId,
                RequiredEvidenceItemId = v1EvId
            });

            var audit = new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                InstitutionalChecklistId = bindAudit ? v1ChkId : null,
                CurrentStatus = "Draft",
                StartDate = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                EndDate = new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc),
                LeadAuditorUserId = qmId
            };
            db.Audits.Add(audit);
            db.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                AuthorizationStatus = AuditAuthorizationGatePolicy.StatusAuthorized,
                ProvenanceStatus = AuditAuthorizationGatePolicy.ProvenanceQmAttestedWithSupportingDocument,
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                ProgrammeReferenceCode = "TOP-2026-S6",
                HistoricalReferenceCode = "TOP-0365",
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                IssuingAuthority = "Presidency",
                DocumentTitle = "Decree",
                IssueDate = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc),
                SourceDocumentId = "DOC-S6",
                SourceDocumentSha256 = new string('f', 64),
                AttestedByUserId = qmId,
                AttestedAtUtc = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc),
                AttestationStatement = "Verified",
                RevisionNumber = 1,
                UpdatedAtUtc = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc)
            });

            if (includeFinalizedReport && bindAudit)
            {
                var snapDto = new OfficialAuditReportDto
                {
                    ReportNumber = "ZU-HC-2026-S6",
                    ReportStatus = "Finalized",
                    Audit = new AuditDetailDto { Id = auditId, OrganizationalUnitCode = "HEALTH_CENTER", CurrentStatus = "ReadyForClosure" },
                    Section1GeneralInfo = new ReportSection1GeneralInfoDto { ReportNumber = "ZU-HC-2026-S6", AuditedEntityCode = "HEALTH_CENTER", CurrentAuditStatus = "ReadyForClosure" },
                    Section8OverallAssessment = new ReportSection8OverallAssessmentDto { ComplianceLevelAr = "مقبول", ComplianceLevelEn = "Acceptable" },
                    Section9Conclusion = new ReportSection9ConclusionDto { ConclusionAr = "خلاصة", ConclusionEn = "Conclusion" },
                    Section10Approvals = new ReportSection10ApprovalsDto { ContentSha256 = new string('a', 64) },
                    ChecklistAppendix = new ReportChecklistAppendixDto { ChecklistId = v1ChkId, ChecklistVersion = "1.0" }
                };
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ReportNumber = "ZU-HC-2026-S6",
                    ReportStatus = "Finalized",
                    ChecklistId = v1ChkId,
                    ChecklistVersion = "1.0",
                    FinalizedByUserId = qmId,
                    FinalizedAtUtc = new DateTime(2026, 2, 9, 0, 0, 0, DateTimeKind.Utc),
                    ContentSha256 = new string('a', 64),
                    SnapshotPayloadJson = JsonSerializer.Serialize(snapDto)
                });
            }

            await db.SaveChangesAsync();
            return (qmId, unitId, stdId, v1ChkId, v1DomId, v1QId, v1EvId, auditId);
        }

        public void Dispose()
        {
            foreach (var root in _tempRoots)
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            }
        }

        // Scenarios 1-13: Source validation, 39/72/83 counts, 8 profiles, translations, IsoClauseHint, Library anomaly, Health Center 13/31/36, Dry-Run zero-write
        [Fact]
        public async Task Scenarios_01_To_13_DryRunValidatesSourceInventoryDeterministically_WithZeroWrites()
        {
            var root = CreateTempRoot();
            using (var spSeed = BuildProvider(root))
            {
                await SeedV1BaselineAsync(spSeed);
            }

            var bytesBefore = CaptureStoreBytes(root);
            V2CatalogueImportDryRunReport dry1, dry2;
            using (var sp1 = BuildProvider(root))
            using (var scope = sp1.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                dry1 = await importer.RunDryRunAsync();
                dry2 = await importer.RunDryRunAsync();
            }
            var bytesAfter = CaptureStoreBytes(root);

            // 13. Zero-write proof
            Assert.Equal(bytesBefore.Keys, bytesAfter.Keys);
            foreach (var kv in bytesBefore)
            {
                Assert.Equal(kv.Value, bytesAfter[kv.Key]);
            }

            // 1 & 7. Deterministic fingerprint & 39/72/83 counts
            Assert.Equal(dry1.DryRunFingerprint, dry2.DryRunFingerprint);
            Assert.True(dry1.SourceValidationPassed);
            Assert.Empty(dry1.ValidationErrors);
            Assert.Equal(V2CatalogueImportService.ExpectedPdfSha256, dry1.SourcePdfSha256);
            Assert.Equal(V2CatalogueImportService.ExpectedSourceJsonSha256, dry1.SourceJsonSha256);
            Assert.Equal(9, dry1.CommonDomainsCount);
            Assert.Equal(24, dry1.CommonQuestionsCount);
            Assert.Equal(28, dry1.CommonEvidenceItemsCount);
            Assert.Equal(30, dry1.EntitySpecificDomainsCount);
            Assert.Equal(48, dry1.EntitySpecificQuestionsCount);
            Assert.Equal(55, dry1.EntitySpecificEvidenceItemsCount);
            Assert.Equal(39, dry1.UniqueDomainsCount);
            Assert.Equal(72, dry1.UniqueQuestionsCount);
            Assert.Equal(83, dry1.UniqueEvidenceItemsCount);

            // 2. All 8 entity profile counts
            Assert.Equal(8, dry1.EntityProfileSummaries.Count);
            Assert.Equal(("COLLEGES", 4, 8, 8), (dry1.EntityProfileSummaries[0].UnitCode, dry1.EntityProfileSummaries[0].DomainCount, dry1.EntityProfileSummaries[0].QuestionCount, dry1.EntityProfileSummaries[0].EvidenceItemCount));
            Assert.Equal(("LIBRARY", 4, 7, 7), (dry1.EntityProfileSummaries[1].UnitCode, dry1.EntityProfileSummaries[1].DomainCount, dry1.EntityProfileSummaries[1].QuestionCount, dry1.EntityProfileSummaries[1].EvidenceItemCount));
            Assert.Equal(("COMPUTER_CENTER", 3, 6, 6), (dry1.EntityProfileSummaries[2].UnitCode, dry1.EntityProfileSummaries[2].DomainCount, dry1.EntityProfileSummaries[2].QuestionCount, dry1.EntityProfileSummaries[2].EvidenceItemCount));
            Assert.Equal(("HEALTH_CENTER", 4, 7, 8), (dry1.EntityProfileSummaries[3].UnitCode, dry1.EntityProfileSummaries[3].DomainCount, dry1.EntityProfileSummaries[3].QuestionCount, dry1.EntityProfileSummaries[3].EvidenceItemCount));
            Assert.Equal(("ADMISSIONS_REGISTRATION", 4, 6, 8), (dry1.EntityProfileSummaries[4].UnitCode, dry1.EntityProfileSummaries[4].DomainCount, dry1.EntityProfileSummaries[4].QuestionCount, dry1.EntityProfileSummaries[4].EvidenceItemCount));
            Assert.Equal(("PROCUREMENT", 4, 6, 8), (dry1.EntityProfileSummaries[5].UnitCode, dry1.EntityProfileSummaries[5].DomainCount, dry1.EntityProfileSummaries[5].QuestionCount, dry1.EntityProfileSummaries[5].EvidenceItemCount));
            Assert.Equal(("SCIENTIFIC_RESEARCH", 4, 5, 6), (dry1.EntityProfileSummaries[6].UnitCode, dry1.EntityProfileSummaries[6].DomainCount, dry1.EntityProfileSummaries[6].QuestionCount, dry1.EntityProfileSummaries[6].EvidenceItemCount));
            Assert.Equal(("PRESIDENCY_DIWAN", 3, 3, 4), (dry1.EntityProfileSummaries[7].UnitCode, dry1.EntityProfileSummaries[7].DomainCount, dry1.EntityProfileSummaries[7].QuestionCount, dry1.EntityProfileSummaries[7].EvidenceItemCount));

            // 5, 6, 8, 9, 10, 11. Translations, IsoClauseHint, inferred links, Library anomaly, College UI status, Health Center 13/31/36
            Assert.Equal(0, dry1.QuestionsWithMissingEnTranslation);
            Assert.Equal(0, dry1.EvidenceItemsWithMissingEnTranslation);
            Assert.Equal("PROJECT_PRODUCED_UNRATIFIED", dry1.ImportManifest.EnglishTranslationStatus);
            Assert.True(dry1.AllIsoClauseHintsNull);
            Assert.True(dry1.LibraryAnomalyPreserved);
            Assert.Equal(0, dry1.InferredQuestionEvidenceLinksCount);
            Assert.Equal("REQUIRED_PER_SUPERVISOR_DIRECTION", dry1.ImportManifest.CollegeUxDecisionStatus);
            Assert.NotEqual("DEFERRED_PENDING_PROJECT_OWNER_COLLEGE_UX_DECISION", dry1.ImportManifest.CollegeUxDecisionStatus);
            Assert.Equal("DEFERRED_PENDING_PROJECT_OWNER_COLLEGE_UX_DECISION", dry1.ImportManifest.SourceHistoricalCollegeUiStatus);
            Assert.Equal(13, dry1.CollegesV2Projection.DomainCount);
            Assert.Equal(32, dry1.CollegesV2Projection.QuestionCount);
            Assert.Equal(36, dry1.CollegesV2Projection.EvidenceItemCount);
            Assert.Equal("PROJECT_OWNER_SELECTED", dry1.ImportManifest.SourceSelectionStatus);
            Assert.Null(dry1.ImportManifest.InstitutionalRatificationReference);
            Assert.Equal(13, dry1.HealthCenterV2Projection.DomainCount);
            Assert.Equal(31, dry1.HealthCenterV2Projection.QuestionCount);
            Assert.Equal(36, dry1.HealthCenterV2Projection.EvidenceItemCount);
            Assert.True(dry1.ActivationGatePassed);
        }

        // Scenarios 14-17: Gate blocks non-ALREADY_BOUND outcomes, missing/conflicting/manual-review audits, and fingerprint mismatch
        [Fact]
        public async Task Scenarios_14_To_17_ActivationGateBlocksExceptionalOrUnboundAudits_AndStaleFingerprint()
        {
            // 1. Unbound audit (even if RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE) blocks V2 activation!
            var rootUnbound = CreateTempRoot();
            Guid qmUnbound;
            using (var sp = BuildProvider(rootUnbound))
            {
                (qmUnbound, _, _, _, _, _, _, _) = await SeedV1BaselineAsync(sp, bindAudit: false);
            }
            using (var sp = BuildProvider(rootUnbound))
            using (var scope = sp.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var dry = await importer.RunDryRunAsync();
                Assert.False(dry.ActivationGatePassed);
                Assert.Contains(dry.ActivationGateBlockingReasons, r => r.Contains("AUDIT_GATE_NOT_ALL_ALREADY_BOUND"));

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => importer.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dry.DryRunFingerprint,
                    ApprovingUserId = qmUnbound
                }));
                Assert.Equal("V2_ACTIVATION_GATE_BLOCKED", ex.ErrorCode);
            }

            // 2. Bound audit with conflicting artifact (gate checks ALL audits, not only unbound!) blocks activation
            using (var dbConflict = new ZU.IsoSystem.Api.Tests.Infrastructure.InMemoryIsoDbContext())
            {
                dbConflict.Store.InstitutionalChecklists.Clear();
                dbConflict.Store.InstitutionalAuditDomains.Clear();
                dbConflict.Store.InstitutionalChecklistQuestions.Clear();
                dbConflict.Store.InstitutionalRequiredEvidenceItems.Clear();
                dbConflict.Store.InstitutionalQuestionRequiredEvidences.Clear();
                dbConflict.Store.InstitutionalHistoricalRecords.Clear();

                var unitId = Guid.NewGuid();
                var stdId = Guid.NewGuid();
                var v1ChkId = Guid.NewGuid();
                var otherChkId = Guid.NewGuid();
                var otherDomId = Guid.NewGuid();
                var otherQId = Guid.NewGuid();
                var auditId = Guid.NewGuid();

                dbConflict.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                dbConflict.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                dbConflict.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = v1ChkId, ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", Version = "1.0", TitleAr = "V1", TitleEn = "V1", Status = "Approved", IsActive = true });
                dbConflict.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = otherChkId, ChecklistCode = "OTHER", Version = "1.0", TitleAr = "O", TitleEn = "O", Status = "Approved", IsActive = false });
                dbConflict.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = otherDomId, ChecklistId = otherChkId, DomainCode = "O01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "م", TitleEn = "D" });
                dbConflict.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = otherQId, DomainId = otherDomId, QuestionCode = "O01-Q01", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "س" });
                dbConflict.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = v1ChkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                dbConflict.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = auditId, ChecklistId = otherChkId, ChecklistVersion = "1.0", QuestionId = otherQId, AssessmentStatus = "مطابق" });
                await dbConflict.SaveChangesAsync();

                var importer = new V2CatalogueImportService(dbConflict, new LegacyAuditChecklistBackfillService(dbConflict));
                var dry = await importer.RunDryRunAsync();
                Assert.False(dry.ActivationGatePassed);
                Assert.True(dry.AuditInventory.ConflictingReferences > 0);
            }

            // 3. Stale fingerprint blocks execution with zero writes
            var rootStale = CreateTempRoot();
            Guid qmStale;
            using (var sp = BuildProvider(rootStale))
            {
                (qmStale, _, _, _, _, _, _, _) = await SeedV1BaselineAsync(sp, bindAudit: true);
            }
            var bytesBeforeStale = CaptureStoreBytes(rootStale);
            using (var sp = BuildProvider(rootStale))
            using (var scope = sp.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => importer.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = new string('0', 64),
                    ApprovingUserId = qmStale
                }));
                Assert.Equal("V2_IMPORT_FINGERPRINT_MISMATCH", ex.ErrorCode);
            }
            Assert.Equal(bytesBeforeStale["state/institutional_checklists.json"], File.ReadAllBytes(Path.Combine(rootStale, "state", "institutional_checklists.json")));
        }

        // Scenarios 18, 19, 21, 22, 24: Atomic V1->V2 activation, durable persistence across reopen, V1 preservation, idempotency, finalized report preservation, new audit uses V2
        [Fact]
        public async Task Scenarios_18_19_21_22_24_AtomicActivation_DurablePersistence_V1Preservation_AndIdempotency()
        {
            var root = CreateTempRoot();
            Guid qmId, unitId, stdId, v1ChkId, v1DomId, v1QId, v1EvId, oldAuditId;
            string preActivationAuditJson, preActivationReportJson;

            using (var spSeed = BuildProvider(root))
            {
                (qmId, unitId, stdId, v1ChkId, v1DomId, v1QId, v1EvId, oldAuditId) = await SeedV1BaselineAsync(spSeed, bindAudit: true, includeFinalizedReport: true);
            }

            preActivationAuditJson = File.ReadAllText(Path.Combine(root, "state", "audits.json"));
            preActivationReportJson = File.ReadAllText(Path.Combine(root, "state", "official_audit_reports.json"));

            // Atomic import & activation
            V2CatalogueImportExecutionResult execResult;
            string postExecChecklistBytesHash;
            using (var spExec = BuildProvider(root))
            using (var scope = spExec.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var dry = await importer.RunDryRunAsync();
                Assert.True(dry.ActivationGatePassed);

                execResult = await importer.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dry.DryRunFingerprint,
                    ApprovingUserId = qmId,
                    ApprovalJustification = "Stage 6 approved V2 activation"
                });

                Assert.True(execResult.Executed);
                Assert.False(execResult.IdempotentNoOp);
                Assert.Equal(v1ChkId, execResult.DeactivatedV1ChecklistId);
                Assert.Equal(39, execResult.ImportedDomainsCount);
                Assert.Equal(72, execResult.ImportedQuestionsCount);
                Assert.Equal(83, execResult.ImportedEvidenceItemsCount);
                Assert.True(execResult.PostCommitIntegrityPassed);
            }
            postExecChecklistBytesHash = File.ReadAllText(Path.Combine(root, "state", "institutional_checklists.json"));

            // Pre-existing audit and finalized report unchanged on disk
            Assert.Equal(preActivationAuditJson, File.ReadAllText(Path.Combine(root, "state", "audits.json")));
            Assert.Equal(preActivationReportJson, File.ReadAllText(Path.Combine(root, "state", "official_audit_reports.json")));

            // Reopen completely fresh provider & FileSystemJsonStore
            using (var spReopen = BuildProvider(root))
            {
                var store2 = spReopen.GetRequiredService<IJsonStore>();
                await store2.EnsureInitializedAsync();
                Assert.Equal("Verified", store2.Manifest.IntegrityVerificationStatus);

                using var scope2 = spReopen.CreateScope();
                var db2 = scope2.ServiceProvider.GetRequiredService<JsonIsoDbContext>();

                var allChecklists = await db2.InstitutionalChecklists.AsNoTracking().ToListAsync();
                Assert.Equal(2, allChecklists.Count);
                var activeList = allChecklists.Where(c => c.IsActive).ToList();
                Assert.Single(activeList); // MULTIPLE_ACTIVE_CHECKLISTS impossible
                var v2 = activeList.Single();
                var v1 = allChecklists.Single(c => c.Id == v1ChkId);

                Assert.False(v1.IsActive);
                Assert.Equal("1.0", v1.Version);
                Assert.Equal("TOP-0365", v1.SourceFormCode);

                Assert.True(v2.IsActive);
                Assert.Equal("2.0", v2.Version);
                Assert.Equal(V2CatalogueImportService.DeriveDeterministicGuid("CHECKLIST", V2CatalogueImportService.TargetChecklistCode), v2.Id);
                Assert.Equal(V2CatalogueImportService.ExpectedPdfFileName, v2.SourceDocumentName);
                Assert.Equal(V2CatalogueImportService.ExpectedPdfSha256, v2.SourceSha256);
                Assert.Equal(string.Empty, v2.SourceFormCode);
                Assert.Equal(string.Empty, v2.TitleEn);

                var v2Domains = await db2.InstitutionalAuditDomains.AsNoTracking().Where(d => d.ChecklistId == v2.Id).OrderBy(d => d.SequenceOrder).ToListAsync();
                Assert.Equal(39, v2Domains.Count);
                Assert.Equal(9, v2Domains.Count(d => d.DomainScope == "Shared" && d.ApplicableUnitCode == null));
                Assert.Equal(30, v2Domains.Count(d => d.DomainScope == "UnitSpecific" && !string.IsNullOrEmpty(d.ApplicableUnitCode)));
                Assert.All(v2Domains, d =>
                {
                    Assert.Equal(string.Empty, d.TitleEn);
                    Assert.StartsWith("PDF p.", d.OfficialSourceSection);
                });

                var v2DomIds = v2Domains.Select(d => d.Id).ToHashSet();
                var v2Questions = await db2.InstitutionalChecklistQuestions.AsNoTracking().Where(q => v2DomIds.Contains(q.DomainId)).OrderBy(q => q.SequenceGlobal).ToListAsync();
                Assert.Equal(72, v2Questions.Count);
                Assert.Equal(Enumerable.Range(1, 72), v2Questions.Select(q => q.SequenceGlobal));
                Assert.All(v2Questions, q =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(q.QuestionTextEn));
                    Assert.Null(q.IsoClauseHint);
                });

                var v2Evidence = await db2.InstitutionalRequiredEvidenceItems.AsNoTracking().Where(e => v2DomIds.Contains(e.DomainId)).ToListAsync();
                Assert.Equal(83, v2Evidence.Count);
                Assert.All(v2Evidence, e =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(e.EvidenceNameEn));
                    Assert.Null(e.IsoClauseHint);
                });

                // Zero inferred question-evidence links for V2; V1 link preserved untouched
                var v2QIds = v2Questions.Select(q => q.Id).ToHashSet();
                Assert.Equal(0, await db2.InstitutionalQuestionRequiredEvidences.AsNoTracking().CountAsync(l => v2QIds.Contains(l.QuestionId)));
                Assert.Equal(1, await db2.InstitutionalQuestionRequiredEvidences.AsNoTracking().CountAsync(l => l.QuestionId == v1QId));

                // No new OrganizationalUnit created (e.g., no PRESIDENCY_DIWAN unit fabricated)
                Assert.Equal(1, await db2.OrganizationalUnits.AsNoTracking().CountAsync());

                // Pre-existing audit remains bound to V1
                Assert.Equal(v1ChkId, (await db2.Audits.AsNoTracking().SingleAsync(a => a.Id == oldAuditId)).InstitutionalChecklistId);

                // Newly created audit uses active V2
                var auditSvc = new AuditService(db2);
                var newAudit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
                {
                    OrganizationalUnitId = unitId,
                    IsoStandardId = stdId,
                    StartDate = DateTime.UtcNow,
                    EndDate = DateTime.UtcNow.AddDays(5)
                }, qmId);
                var createdAuditEntity = await db2.Audits.AsNoTracking().SingleAsync(a => a.Id == newAudit.Id);
                Assert.Equal(v2.Id, createdAuditEntity.InstitutionalChecklistId);

                // Idempotent re-execution performs zero writes (using dry-run against current state)
                var importer2 = scope2.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var dryAgain = await importer2.RunDryRunAsync();
                Assert.True(dryAgain.V2AlreadyActiveAndExactMatch);
                var noop = await importer2.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dryAgain.DryRunFingerprint,
                    ApprovingUserId = qmId
                });
                Assert.False(noop.Executed);
                Assert.True(noop.IdempotentNoOp);
            }
            Assert.Equal(postExecChecklistBytesHash, File.ReadAllText(Path.Combine(root, "state", "institutional_checklists.json")));
        }

        // Scenario 20: WAL crash during insertion/activation rolls back all target collection changes
        [Fact]
        public async Task Scenario_20_SimulatedWalCrashDuringActivation_RollsBackAllCollectionsCleanly()
        {
            var root = CreateTempRoot();
            Guid qmId, v1ChkId;
            string fingerprint;

            using (var spSeed = BuildProvider(root))
            {
                (qmId, _, _, v1ChkId, _, _, _, _) = await SeedV1BaselineAsync(spSeed, bindAudit: true);
                using var scope = spSeed.CreateScope();
                fingerprint = (await scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>().RunDryRunAsync()).DryRunFingerprint;
            }

            using (var spCrash = BuildProvider(root, opts => opts.SimulateCrashBeforeCommitCompletion = true))
            {
                await spCrash.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spCrash.CreateScope();
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                await Assert.ThrowsAsync<IOException>(() => importer.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = fingerprint,
                    ApprovingUserId = qmId
                }));
            }

            using (var spRecover = BuildProvider(root))
            {
                var store = spRecover.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();
                Assert.Equal("Verified", store.Manifest.IntegrityVerificationStatus);

                using var scope = spRecover.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var checklists = await db.InstitutionalChecklists.AsNoTracking().ToListAsync();
                Assert.Single(checklists);
                Assert.Equal(v1ChkId, checklists[0].Id);
                Assert.True(checklists[0].IsActive);
                Assert.Equal(1, await db.InstitutionalAuditDomains.AsNoTracking().CountAsync());
            }
        }

        // Scenario 23: Partial, conflicting, or inactive V2 data fails closed
        [Fact]
        public async Task Scenario_23_PartialOrInactiveV2Data_FailsClosed()
        {
            var root = CreateTempRoot();
            Guid qmId;
            using (var spSeed = BuildProvider(root))
            {
                (qmId, _, _, _, _, _, _, _) = await SeedV1BaselineAsync(spSeed, bindAudit: true);
                using var scope = spSeed.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                db.InstitutionalChecklists.Add(new InstitutionalChecklist
                {
                    Id = V2CatalogueImportService.DeriveDeterministicGuid("CHECKLIST", V2CatalogueImportService.TargetChecklistCode),
                    ChecklistCode = V2CatalogueImportService.TargetChecklistCode,
                    Version = "2.0",
                    TitleAr = "Tampered V2",
                    TitleEn = "",
                    Status = "Approved",
                    IsActive = false
                });
                await db.SaveChangesAsync();
            }

            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var dry = await importer.RunDryRunAsync();
                Assert.False(dry.ActivationGatePassed);
                Assert.False(dry.V2AlreadyActiveAndExactMatch);
                Assert.Contains(dry.ActivationGateBlockingReasons, r => r.StartsWith("V2_EXISTS_WITH_MISMATCH:", StringComparison.Ordinal));

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => importer.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dry.DryRunFingerprint,
                    ApprovingUserId = qmId
                }));
                Assert.Equal("V2_ACTIVATION_GATE_BLOCKED", ex.ErrorCode);
            }
        }

        // Stage 6.1 Correction A: RFC 9562 UUIDv8 known-answer tests, nibble/variant checks, and full inventory uniqueness
        [Fact]
        public void Stage6_1_CorrectionA_Rfc9562UuidV8KnownAnswerAndUniquenessTests()
        {
            var chkGuid = V2CatalogueImportService.DeriveDeterministicGuid("CHECKLIST", "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK");
            var domGuid = V2CatalogueImportService.DeriveDeterministicGuid("DOMAIN", "COM-01");
            var qGuid = V2CatalogueImportService.DeriveDeterministicGuid("QUESTION", "COM-01-Q01");
            var evGuid = V2CatalogueImportService.DeriveDeterministicGuid("EVIDENCE", "COM-01-E01");

            Assert.Equal(Guid.Parse("74d0daaf-1061-89ce-a660-4ae49e58e51e"), chkGuid);
            Assert.Equal(Guid.Parse("dccdb052-a395-80f9-9e36-bf6852e3fb9c"), domGuid);
            Assert.Equal(Guid.Parse("eeae6aba-33b0-8169-ab9d-c0b4ef6bf8b7"), qGuid);
            Assert.Equal(Guid.Parse("066c59da-f4fb-841b-91b0-1774bab99efb"), evGuid);

            foreach (var g in new[] { chkGuid, domGuid, qGuid, evGuid })
            {
                var be = g.ToByteArray(bigEndian: true);
                Assert.Equal(8, be[6] >> 4); // RFC 9562 UUIDv8 version nibble
                Assert.Equal(2, be[8] >> 6); // RFC 9562 variant 10xx
            }

            // Determinism across repeated calls
            Assert.Equal(chkGuid, V2CatalogueImportService.DeriveDeterministicGuid("CHECKLIST", "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK"));
            Assert.Equal(domGuid, V2CatalogueImportService.DeriveDeterministicGuid("DOMAIN", "COM-01"));

            // Uniqueness across all 1 + 39 + 72 + 83 = 195 actual catalogue identifiers
            var jsonPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", V2CatalogueImportService.DefaultRelativeSourceJsonPath));
            using var doc = JsonDocument.Parse(File.ReadAllBytes(jsonPath));
            var allIds = new HashSet<Guid> { chkGuid };

            void CollectDomains(JsonElement domainsEl)
            {
                foreach (var d in domainsEl.EnumerateArray())
                {
                    Assert.True(allIds.Add(V2CatalogueImportService.DeriveDeterministicGuid("DOMAIN", d.GetProperty("code").GetString()!)));
                    foreach (var q in d.GetProperty("questions").EnumerateArray())
                    {
                        Assert.True(allIds.Add(V2CatalogueImportService.DeriveDeterministicGuid("QUESTION", q.GetProperty("code").GetString()!)));
                    }
                    foreach (var e in d.GetProperty("evidence_items").EnumerateArray())
                    {
                        Assert.True(allIds.Add(V2CatalogueImportService.DeriveDeterministicGuid("EVIDENCE", e.GetProperty("code").GetString()!)));
                    }
                }
            }

            CollectDomains(doc.RootElement.GetProperty("common_domains"));
            foreach (var ent in doc.RootElement.GetProperty("entities").EnumerateArray())
            {
                CollectDomains(ent.GetProperty("domains"));
            }
            Assert.Equal(1 + 39 + 72 + 83, allIds.Count);
        }

        // Stage 6.1 Correction B: Pinned Source JSON SHA-256 rejects Arabic content tampering & metadata tampering with zero writes
        [Fact]
        public async Task Stage6_1_CorrectionB_PinnedSourceJsonSha256_RejectsTamperedContentAndMetadataWithZeroWrites()
        {
            var root = CreateTempRoot();
            Guid qmId;
            using (var spSeed = BuildProvider(root))
            {
                (qmId, _, _, _, _, _, _, _) = await SeedV1BaselineAsync(spSeed, bindAudit: true);
            }

            var bytesBefore = CaptureStoreBytes(root);
            var approvedJsonPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", V2CatalogueImportService.DefaultRelativeSourceJsonPath));
            var approvedText = await File.ReadAllTextAsync(approvedJsonPath);

            // Test 1: Exact approved JSON passes pinned hash check
            using (var sp1 = BuildProvider(root))
            using (var scope = sp1.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var dry = await importer.RunDryRunAsync(new V2CatalogueImportRequest { SourceJsonPath = approvedJsonPath });
                Assert.True(dry.SourceValidationPassed);
                Assert.Equal(V2CatalogueImportService.ExpectedSourceJsonSha256, dry.SourceJsonSha256);
                Assert.True(dry.ActivationGatePassed);
            }

            // Test 2: Arabic content tampering (same valid JSON & counts) -> rejected even with matching dry-run fingerprint
            var tamperedContentPath = Path.Combine(CreateTempRoot(), "tampered_arabic.json");
            var tamperedArabic = approvedText.Replace("هل يوجد هيكل تنظيمي معتمد ومحدث؟", "هل يوجد هيكل تنظيمي معدل؟");
            Assert.NotEqual(approvedText, tamperedArabic);
            await File.WriteAllTextAsync(tamperedContentPath, tamperedArabic);

            using (var sp2 = BuildProvider(root))
            using (var scope = sp2.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var dryTampered = await importer.RunDryRunAsync(new V2CatalogueImportRequest { SourceJsonPath = tamperedContentPath });
                Assert.False(dryTampered.SourceValidationPassed);
                Assert.False(dryTampered.ActivationGatePassed);
                Assert.Contains(dryTampered.ValidationErrors, e => e.Contains("Source JSON SHA-256 mismatch"));

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => importer.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dryTampered.DryRunFingerprint,
                    ApprovingUserId = qmId,
                    SourceJsonPath = tamperedContentPath
                }));
                Assert.Equal("V2_ACTIVATION_GATE_BLOCKED", ex.ErrorCode);
            }

            // Test 3: Metadata tampering (same counts & structure) -> rejected
            var tamperedMetaPath = Path.Combine(CreateTempRoot(), "tampered_meta.json");
            var tamperedMeta = approvedText.Replace("نسخة رسمية للاعتماد", "نسخة معدلة");
            Assert.NotEqual(approvedText, tamperedMeta);
            await File.WriteAllTextAsync(tamperedMetaPath, tamperedMeta);

            using (var sp3 = BuildProvider(root))
            using (var scope = sp3.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<IV2CatalogueImportService>();
                var dryMeta = await importer.RunDryRunAsync(new V2CatalogueImportRequest { SourceJsonPath = tamperedMetaPath });
                Assert.False(dryMeta.SourceValidationPassed);
                Assert.False(dryMeta.ActivationGatePassed);
                Assert.Contains(dryMeta.ValidationErrors, e => e.Contains("Source JSON SHA-256 mismatch"));

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => importer.ExecuteApprovedImportAndActivationAsync(new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dryMeta.DryRunFingerprint,
                    ApprovingUserId = qmId,
                    SourceJsonPath = tamperedMetaPath
                }));
                Assert.Equal("V2_ACTIVATION_GATE_BLOCKED", ex.ErrorCode);
            }

            // Test 4: Byte-for-byte zero-write guarantee across all rejected Dry-Runs and rejected executions
            var bytesAfter = CaptureStoreBytes(root);
            Assert.Equal(bytesBefore.Keys, bytesAfter.Keys);
            foreach (var kv in bytesBefore)
            {
                Assert.Equal(kv.Value, bytesAfter[kv.Key]);
            }
        }
    }
}
