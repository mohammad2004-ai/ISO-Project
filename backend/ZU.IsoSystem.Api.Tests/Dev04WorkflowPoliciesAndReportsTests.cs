using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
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
    public class Dev04WorkflowPoliciesAndReportsTests : IDisposable
    {
        private readonly string _tempRoot;

        public Dev04WorkflowPoliciesAndReportsTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_dev04_unit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempRoot))
            {
                try { Directory.Delete(_tempRoot, recursive: true); } catch { }
            }
        }

        private (
            InMemoryIsoDbContext Db,
            AuditService AuditSvc,
            PolicyService PolicySvc,
            AuditReportService ReportSvc,
            QualityOfficerService OfficerSvc,
            LocalFileSystemStorageProvider Storage,
            FileValidator FileVal) BuildServiceGraph()
        {
            var db = new InMemoryIsoDbContext();
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var fileVal = new FileValidator(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 10 * 1024 * 1024 }),
                NullLogger<FileValidator>.Instance);
            var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
            var auditSvc = new AuditService(db, compliance);
            var policySvc = new PolicyService(db, storage, fileVal, NullLogger<PolicyService>.Instance);
            var aiClient = new StubOfflineAiClient();
            var aiSvc = new AiAdvisoryService(db, aiClient, storage, policySvc, Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }));
            var reportSvc = new AuditReportService(db, auditSvc, policySvc, aiSvc, compliance);
            var officerSvc = new QualityOfficerService(db);
            return (db, auditSvc, policySvc, reportSvc, officerSvc, storage, fileVal);
        }

        private static IFormFile CreateValidPdfFormFile(string fileName, string titleText = "Zarqa University Official Policy Document")
        {
            var pdfPayload = Encoding.ASCII.GetBytes(
                "%PDF-1.4\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n" +
                $"2 0 obj << /Type /Pages /Count 0 >> endobj\n% {titleText}\n%%EOF\n");
            var ms = new MemoryStream(pdfPayload);
            return new FormFile(ms, 0, pdfPayload.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };
        }

        private static string MintJwt(Guid userId, string role)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(InMemoryApiWebApplicationFactory.TestJwtSecret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim("username", "test.actor")
            };
            var token = new JwtSecurityToken(
                issuer: "ZU.IsoSystem.Api",
                audience: "ZU.IsoSystem.Client",
                claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: creds);
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static void SeedEvidenceForRequirements(
            InMemoryIsoDbContext db,
            Guid unitId,
            Guid auditId,
            Guid uploaderUserId,
            IEnumerable<(Guid ReqId, string DocCode, string ScanStatus, string SufficiencyStatus)> items)
        {
            int idx = 1;
            foreach (var item in items)
            {
                var docId = Guid.NewGuid();
                var verId = Guid.NewGuid();
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{item.DocCode}-{idx}"))).ToLowerInvariant();

                db.Store.EvidenceDocuments.Add(new EvidenceDocument
                {
                    Id = docId,
                    OrganizationalUnitId = unitId,
                    DocumentCode = item.DocCode,
                    Title = $"Evidence {item.DocCode}",
                    Category = "Policy",
                    IsActive = true
                });

                db.Store.EvidenceVersions.Add(new EvidenceVersion
                {
                    Id = verId,
                    EvidenceDocumentId = docId,
                    AuditId = auditId,
                    VersionNumber = 1,
                    Sha256Hash = hash,
                    StoragePath = $"ev/{item.DocCode}.pdf",
                    FileSizeBytes = 1024,
                    MimeType = "application/pdf",
                    UploadedByUserId = uploaderUserId,
                    RevisionReason = "Initial Health Center upload",
                    TechnicalValidationStatus = "Validated",
                    FileSecurityScanStatus = item.ScanStatus,
                    LifecycleStatus = "Active"
                });

                db.Store.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    IsoRequirementId = item.ReqId,
                    EvidenceVersionId = verId,
                    SufficiencyStatus = item.SufficiencyStatus,
                    MappingOperationalStatus = "Active",
                    IsActive = true
                });
                idx++;
            }
            db.Store.FixupNavigations();
        }

        [Fact]
        public async Task ScopeA_FullV1Lifecycle_EnforcesTransitionsRatingsTimelineAndPostClosureReadOnly()
        {
            var (db, auditSvc, _, reportSvc, _, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out var r2, out var r3);

            // Ratify catalog first (needed for scope ratification / T-04)
            await auditSvc.RatifyStandardCatalogAsync(stdId, new RatifyStandardCatalogRequest
            {
                RatificationDecreeRef = "ZU-DEC-2026-001"
            }, qmId);

            // Create Audit without LeadAuditor (Draft) and verify T-01 Draft -> Ready succeeds without Lead Auditor
            var draftAudit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-5),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = null,
                IdempotencyKey = "CREATE-A1-DRAFT"
            }, qmId);
            Assert.Equal("Draft", draftAudit.CurrentStatus);
            Assert.Null(draftAudit.LeadAuditorUserId);

            var created = draftAudit;
            // Classify scope
            await auditSvc.UpsertAuditScopeClassificationsAsync(created.Id, new UpsertAuditScopeRequest
            {
                Classifications = new()
                {
                    new() { IsoRequirementId = r1, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r2, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r3, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "مركز صحي جامعي يقتصر نطاقه على العيادات الأولية في المرحلة V1." }
                }
            }, qmId);

            // T-01: Draft -> Ready
            var t1 = await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "جاهزية خطة التدقيق والنطاق الأولي.",
                IdempotencyKey = "T01-KEY"
            }, qmId);
            Assert.Equal("Ready", t1.Audit.CurrentStatus);

            // T-02: Ready -> EvidenceCollection
            var t2 = await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "فتح نافذة جمع الأدلة للمركز الصحي.",
                IdempotencyKey = "T02-KEY"
            }, qmId);
            Assert.Equal("EvidenceCollection", t2.Audit.CurrentStatus);

            // T-03 blocked while quarantined/failed evidence exists without healthy active passing set
            SeedEvidenceForRequirements(db, unitId, created.Id, qmId, new[]
            {
                (r1, "EV-QUAR", "Quarantined", "NotEvaluated")
            });
            await Assert.ThrowsAsync<TransitionValidationException>(() => auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Assessment",
                Reason = "محاولة بدء التقييم بوجود دليل محجور.",
                IdempotencyKey = "T03-BLOCK"
            }, qmId));

            // Deactivate quarantined mapping & seed Passed evidence for r1 & r2 (initially NotEvaluated to test T-07 gating later)
            db.Store.EvidenceRequirementMappings.First().IsActive = false;
            SeedEvidenceForRequirements(db, unitId, created.Id, qmId, new[]
            {
                (r1, "EV-HC-01", "Passed", "Sufficient"),
                (r2, "EV-HC-02", "Passed", "NotEvaluated")
            });

            // T-03: EvidenceCollection -> Assessment succeeds
            var t3 = await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Assessment",
                Reason = "بدء التقييم الميداني للأدلة المفحوصة.",
                IdempotencyKey = "T03-KEY"
            }, qmId);
            Assert.Equal("Assessment", t3.Audit.CurrentStatus);

            // Log official NonConformance finding on r2 during Assessment so T-04 scope coverage validates legitimately
            await auditSvc.LogAuditFindingAsync(created.Id, new LogAuditFindingRequest
            {
                IsoRequirementId = r2,
                FindingType = "NonConformance",
                Description = "نقص سجل فحص الكفاية الأولي للمتطلب السريري أثناء التقييم."
            }, qmId);

            // T-04: Assessment -> QualityReview freezes AuditScopeSnapshot automatically!
            var t4 = await auditSvc.ExecuteT04AssessmentToQualityReviewAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "QualityReview",
                Reason = "رفع مخرجات التقييم ومراجعتها من مدير الجودة.",
                IdempotencyKey = "T04-KEY"
            }, qmId);
            Assert.Equal("QualityReview", t4.Audit.CurrentStatus);
            Assert.True(t4.Audit.IsScopeRatified);
            Assert.False(string.IsNullOrWhiteSpace(t4.Audit.ScopeSnapshotSha256));

            // T-07 blocked while r2 mapping is NotEvaluated!
            var t7Ex = await Assert.ThrowsAsync<TransitionValidationException>(() => auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "ReadyForClosure",
                Reason = "محاولة التجهيز للإغلاق قبل حسم كفاية r2.",
                IdempotencyKey = "T07-BLOCK"
            }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.QualityReviewIncomplete, t7Ex.ErrorCode);

            // Disabled V1 transitions (T-05 QualityReview -> Assessment, T-06 QualityReview -> CapPlanRequired) explicitly blocked
            var t5Ex = await Assert.ThrowsAsync<TransitionDisabledException>(() => auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Assessment",
                Reason = "Disabled T-05",
                IdempotencyKey = "T05-DISABLED"
            }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.TransitionDisabledSemanticAmbiguity, t5Ex.ErrorCode);

            var t6Ex = await Assert.ThrowsAsync<TransitionDisabledException>(() => auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "CapPlanRequired",
                Reason = "Disabled T-06",
                IdempotencyKey = "T06-DISABLED"
            }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.TransitionBlockedPendingModule, t6Ex.ErrorCode);

            // Mark r2 mapping Sufficient
            var r2Map = db.Store.EvidenceRequirementMappings.First(m => m.IsoRequirementId == r2 && m.IsActive);
            r2Map.SufficiencyStatus = "Sufficient";
            await db.SaveChangesAsync();

            // T-07: QualityReview -> ReadyForClosure
            var t7 = await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "ReadyForClosure",
                Reason = "اكتمال مراجعة الجودة لجميع المتطلبات والأدلة.",
                IdempotencyKey = "T07-KEY"
            }, qmId);
            Assert.Equal("ReadyForClosure", t7.Audit.CurrentStatus);

            // T-10 without explicit FinalComplianceRating must FAIL (never silently default to Compliant!)
            var missingRatingEx = await Assert.ThrowsAsync<TransitionValidationException>(() => auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Closed",
                Reason = "إغلاق بدون تصنيف",
                ClosureSummary = "ملخص الإغلاق النهائي للمركز الصحي.",
                FinalComplianceRating = null,
                IdempotencyKey = "T10-NO-RATING"
            }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.TransitionBlockedPendingInstitutionalDecision, missingRatingEx.ErrorCode);

            // DEV-08: T-10 without AuthorizedByReference gate MUST fail!
            var noAuthClosureEx = await Assert.ThrowsAsync<TransitionValidationException>(() => auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Closed",
                Reason = "محاولة إغلاق بدون تفويض البرنامج السنوي",
                ClosureSummary = "ملخص الإغلاق النهائي للمركز الصحي.",
                FinalComplianceRating = "PartiallyCompliant",
                IdempotencyKey = "T10-NO-AUTH-GATE"
            }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, noAuthClosureEx.ErrorCode);

            // Grant current-cycle AuthorizedByReference gate for formal closure
            db.Store.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = created.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "QmAttestedWithSupportingDocument",
                ProgrammeReferenceCode = "ZU-PRG-2026-DEV04-T10",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Quality Assurance Council",
                DocumentTitle = "Annual Internal Audit Charter 2026/2027",
                IssueDate = new DateTime(2026, 10, 1),
                SourceDocumentId = "CHARTER-2026-01",
                AttestedByUserId = qmId,
                AttestedAtUtc = DateTime.UtcNow,
                AttestationStatement = "QM attested against signed charter CHARTER-2026-01.",
                HistoricalReferenceCode = "TOP-0365",
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            // T-10: ReadyForClosure -> Closed with explicit FinalComplianceRating succeeds
            var t10 = await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Closed",
                Reason = "اعتماد الإغلاق الرسمي لتدقيق المركز الصحي.",
                ClosureSummary = "استوفى المركز الصحي متطلبات النطاق المعتمد للدورة الأولى 2026.",
                FinalComplianceRating = "PartiallyCompliant",
                IdempotencyKey = "T10-KEY"
            }, qmId);
            Assert.Equal("Closed", t10.Audit.CurrentStatus);
            Assert.Equal("PartiallyCompliant", t10.Audit.FinalComplianceRating);

            // Timeline preserves creation + 6 V1 transitions in chronological order (7 total)
            var timeline = await auditSvc.GetAuditTransitionsAsync(created.Id);
            Assert.Equal(7, timeline.Count);
            Assert.Equal(new[] { "Draft", "Ready", "EvidenceCollection", "Assessment", "QualityReview", "ReadyForClosure", "Closed" },
                timeline.Select(x => x.ToStatus).ToArray());

            // Post-closure read-only lock: transitions, findings, scope edits, and finalizing report blocked!
            var postClosedEx = await Assert.ThrowsAsync<TransitionDisabledException>(() => auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "Attempt to reopen/transition after closure",
                IdempotencyKey = "POST-CLOSED-DISABLED"
            }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAlreadyClosed, postClosedEx.ErrorCode);

            await Assert.ThrowsAsync<TransitionValidationException>(() => auditSvc.LogAuditFindingAsync(created.Id, new LogAuditFindingRequest
            {
                IsoRequirementId = r1,
                FindingType = "MinorNonConformance",
                Description = "محاولة إضافة ملاحظة بعد إغلاق التدقيق"
            }, qmId));
            await Assert.ThrowsAsync<TransitionDisabledException>(() => auditSvc.UpsertAuditScopeClassificationsAsync(created.Id, new UpsertAuditScopeRequest
            {
                Classifications = new() { new() { IsoRequirementId = r1, ApplicabilityStatus = "Applicable" } }
            }, qmId));
            await Assert.ThrowsAsync<TransitionValidationException>(() => reportSvc.FinalizeOfficialReportAsync(created.Id, new FinalizeOfficialReportRequest(), qmId));
        }

        [Fact]
        public async Task ScopeB_CatalogRatificationZeroApplicabilityExemptionAndSnapshotLock_AreEnforced()
        {
            var (db, auditSvc, _, _, _, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out var r2, out var r3);

            var catalog = await auditSvc.GetStandardCatalogAsync(stdId);
            Assert.NotNull(catalog);
            Assert.Equal(3, catalog!.RequirementsCount);
            Assert.Equal(64, catalog.CatalogSha256Fingerprint.Length);

            var ratified = await auditSvc.RatifyStandardCatalogAsync(stdId, new RatifyStandardCatalogRequest
            {
                RatificationDecreeRef = "ZU-CATALOG-2026"
            }, qmId);
            Assert.Equal("Ratified", ratified.RatificationStatus);
            Assert.True(ratified.MatchesCurrentCatalog);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow,
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Placeholder NotApplicable justification rejected
            await Assert.ThrowsAsync<TransitionValidationException>(() => auditSvc.UpsertAuditScopeClassificationsAsync(audit.Id, new UpsertAuditScopeRequest
            {
                Classifications = new()
                {
                    new() { IsoRequirementId = r1, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "N/A" }
                }
            }, qmId));

            // Zero applicability (all 3 NotApplicable with genuine justification)
            var scope = await auditSvc.UpsertAuditScopeClassificationsAsync(audit.Id, new UpsertAuditScopeRequest
            {
                Classifications = new()
                {
                    new() { IsoRequirementId = r1, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "خارج نطاق العيادة التجريبية بالاتفاق المعتمد." },
                    new() { IsoRequirementId = r2, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "خارج نطاق العيادة التجريبية بالاتفاق المعتمد." },
                    new() { IsoRequirementId = r3, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "خارج نطاق العيادة التجريبية بالاتفاق المعتمد." }
                }
            }, qmId);
            Assert.True(scope.IsComplete);
            Assert.Equal(0, scope.ApplicableCount);

            // Ratification fails until Zero-Applicability exemption decree is authorized
            var missingExemption = await Assert.ThrowsAsync<TransitionValidationException>(() => auditSvc.RatifyAuditScopeAsync(audit.Id, new RatifyAuditScopeRequest(), qmId));
            Assert.Equal(AuditTransitionErrorCodes.ZeroApplicabilityMissingExemption, missingExemption.ErrorCode);

            // Authorize exemption then ratify scope snapshot
            var exemption = await auditSvc.AuthorizeScopeExemptionAsync(audit.Id, new AuthorizeScopeExemptionRequest
            {
                DecreeReference = "DEC-HC-EXEMPT-09",
                Justification = "استثناء خاص بالدورة التمهيدية لعدم انطباق البنود الثلاثة."
            }, qmId);
            Assert.Equal("DEC-HC-EXEMPT-09", exemption.DecreeReference);

            var snapshot = await auditSvc.RatifyAuditScopeAsync(audit.Id, new RatifyAuditScopeRequest { RatificationNotes = "اعتماد النطاق النهائي." }, qmId);
            Assert.Equal(64, snapshot.ScopeSnapshotSha256.Length);
            Assert.Equal(3, snapshot.TotalRequirementsCount);

            // Post-ratification edits blocked!
            var lockedEx = await Assert.ThrowsAsync<TransitionDisabledException>(() => auditSvc.UpsertAuditScopeClassificationsAsync(audit.Id, new UpsertAuditScopeRequest
            {
                Classifications = new() { new() { IsoRequirementId = r1, ApplicabilityStatus = "Applicable" } }
            }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.ScopeAlreadyRatifiedOrLocked, lockedEx.ErrorCode);
        }

        [Fact]
        public async Task ScopeC_PolicyVersionedRegistry_UploadsRealPdfPreservesHistoryLinksRequirementsAndArchivesWithoutDelete()
        {
            var (db, auditSvc, policySvc, _, _, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out _, out _);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow,
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Create Policy v1.0
            var created = await policySvc.CreatePolicyAsync(new SavePolicyRequest
            {
                PolicyCode = "ZU-HC-SOP-01",
                TitleAr = "إجراء ضبط جودة الملف الطبي بالمركز الصحي",
                TitleEn = "Health Center Medical Record Quality SOP",
                Category = "HealthCenterProtocol",
                UnitCode = "HEALTH_CENTER",
                IsoClauseReference = "4.1 / REQ-4.1.1",
                Version = "1.0",
                Status = "Active",
                OwnerNameAr = "مدير الجودة"
            }, qmId);

            // Upload real PDF to v1.0
            var v1FormFile = CreateValidPdfFormFile("sop_v1.pdf", "Medical Record SOP v1.0");
            var uploadedV1 = await policySvc.UploadPolicyDocumentAsync(created.Id, created.CurrentVersionId, v1FormFile, "النسخة المعتمدة الأولى", qmId);
            Assert.Equal(64, uploadedV1.Sha256Hash!.Length);
            Assert.Equal("application/pdf", uploadedV1.MimeType);

            // Create v2.0 non-destructively -> v1 becomes Superseded, v2 is Active
            var v2 = await policySvc.CreatePolicyVersionAsync(created.Id, new CreatePolicyVersionRequest
            {
                VersionLabel = "2.0",
                TitleAr = "إجراء ضبط جودة الملف الطبي - محدث",
                TitleEn = "Health Center Medical Record Quality SOP v2",
                SummaryAr = "إضافة ضوابط السرية والأرشفة الإلكترونية.",
                LifecycleStatus = "Active",
                ChangeNotes = "تحديث متطلبات الأمان"
            }, qmId);
            Assert.Equal(2, v2.VersionNumber);
            Assert.Equal("Active", v2.LifecycleStatus);

            var allVersions = await policySvc.GetPolicyVersionsAsync(created.Id);
            Assert.Equal(2, allVersions.Count);
            var oldV1 = allVersions.Single(v => v.Id == uploadedV1.Id);
            Assert.Equal("Superseded", oldV1.LifecycleStatus);
            Assert.Equal(v2.Id, oldV1.SupersededByVersionId);

            // Historical v1 PDF still downloadable!
            var (dlStream, mime, origName, dlHash) = await policySvc.DownloadPolicyVersionDocumentAsync(created.Id, uploadedV1.Id);
            await using (dlStream)
            {
                Assert.Equal("application/pdf", mime);
                Assert.Equal("sop_v1.pdf", origName);
                Assert.Equal(uploadedV1.Sha256Hash, dlHash);
                Assert.True(dlStream.Length > 20);
            }

            // Link requirements + audit
            await policySvc.LinkPolicyRequirementsAsync(created.Id, new LinkPolicyRequirementsRequest
            {
                IsoRequirementIds = new() { r1 },
                Notes = "ربط مباشر ببند السياق 4.1.1"
            }, qmId);

            var linked = await policySvc.LinkPolicyAuditAsync(created.Id, new LinkPolicyAuditRequest
            {
                AuditId = audit.Id,
                Notes = "مشمولة بنطاق مراجعة المركز الصحي"
            }, qmId);

            Assert.Single(linked.LinkedRequirements);
            Assert.Single(linked.LinkedAudits);
            Assert.Equal("2.0", linked.LinkedAudits[0].PinnedVersionLabel);

            // Archive preserves full version lineage
            var archived = await policySvc.ArchivePolicyAsync(created.Id, new ArchivePolicyRequest
            {
                Reason = "استبدال الوثيقة بإجراء مؤسسي موحد بعد اعتماد التقرير."
            }, qmId);
            Assert.Equal("Archived", archived!.Status);
            Assert.Equal(2, archived.Versions.Count);
        }

        [Fact]
        public async Task ScopeD_Official10SectionReport_HonestMissingData_Finalize_AndRealPdfAndDocxExport()
        {
            var (db, auditSvc, policySvc, reportSvc, _, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out var r2, out var r3);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-3),
                EndDate = DateTime.UtcNow.AddDays(7),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Step 1: Unclassified scope -> report must NOT fabricate compliance %!
            var previewIncomplete = await reportSvc.BuildOfficialReportAsync(audit.Id, qmId);
            Assert.Equal("DraftPreview", previewIncomplete.ReportStatus);
            Assert.Equal(10, previewIncomplete.SectionsCatalog.Length);
            Assert.Null(previewIncomplete.Section8OverallAssessment.CompliancePercentage);
            Assert.True(previewIncomplete.Section8OverallAssessment.HasIncompleteData);
            Assert.Contains("غير محتسبة", previewIncomplete.Section8OverallAssessment.CompliancePercentageDisplayAr);

            // Step 2: Populate realistic classifications, evidence, findings, policy link, and reviewed AI draft
            await auditSvc.UpsertAuditScopeClassificationsAsync(audit.Id, new UpsertAuditScopeRequest
            {
                Classifications = new()
                {
                    new() { IsoRequirementId = r1, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r2, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r3, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "بند اختياري مؤجل للدورة الثانية بالمركز الصحي." }
                }
            }, qmId);

            // r1 has sufficient passed evidence (becomes Strength); r2 has no sufficient evidence + NonConformance
            SeedEvidenceForRequirements(db, unitId, audit.Id, qmId, new[]
            {
                (r1, "EV-HC-STRENGTH-01", "Passed", "Sufficient")
            });

            await auditSvc.LogAuditFindingAsync(audit.Id, new LogAuditFindingRequest
            {
                IsoRequirementId = r2,
                FindingType = "MinorNonConformance",
                Description = "نقص سجل المعايرة الدورية لأجهزة التعقيم في العيادة الثانية.",
                CorrectiveActionResponse = "إعداد سجل معايرة شهري واعتماده من مسؤول الجودة."
            }, qmId);

            var pol = await policySvc.CreatePolicyAsync(new SavePolicyRequest
            {
                PolicyCode = "ZU-HC-CTRL-05",
                TitleAr = "سياسة سلامة التعقيم السريري",
                TitleEn = "Clinical Sterilization Safety Policy",
                Category = "HealthCenterProtocol",
                UnitCode = "HEALTH_CENTER",
                IsoClauseReference = "4.1 / REQ-4.1.2",
                Version = "1.0",
                Status = "Active"
            }, qmId);
            await policySvc.LinkPolicyAuditAsync(pol.Id, new LinkPolicyAuditRequest { AuditId = audit.Id }, qmId);

            // DEV-08: Record current-cycle AuthorizedByReference gate before Finalize
            db.Store.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "QmAttestedWithSupportingDocument",
                ProgrammeReferenceCode = "ZU-PRG-2026-DEV04-RPT",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Quality Assurance Council",
                DocumentTitle = "Annual Internal Audit Charter 2026/2027",
                IssueDate = new DateTime(2026, 10, 1),
                SourceDocumentId = "CHARTER-2026-02",
                AttestedByUserId = qmId,
                AttestedAtUtc = DateTime.UtcNow,
                AttestationStatement = "QM attested against signed charter CHARTER-2026-02.",
                HistoricalReferenceCode = "TOP-0365",
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            // Finalize Official Report (QM only)
            var finalized = await reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest
            {
                AuditType = "Periodic",
                ComplianceLevel = "PartiallyCompliant",
                RiskLevel = "Medium",
                EntityRepresentativeName = "د. مدير المركز الصحي",
                ConclusionSummaryAr = "المركز الصحي ملتزم جزئياً مع نقطة قوة موثقة وحالة عدم مطابقة واحدة قيد المعالجة."
            }, qmId);

            Assert.Equal("Finalized", finalized.ReportStatus);
            Assert.Equal(64, finalized.Section10Approvals.ContentSha256!.Length);
            Assert.Equal(50.0, finalized.Section8OverallAssessment.CompliancePercentage); // 1 of 2 Applicable covered
            Assert.Single(finalized.Section4Strengths);
            Assert.Single(finalized.Section5NonConformities);
            Assert.NotEmpty(finalized.Section2AuditScope.LinkedPolicies);
            Assert.Equal(3, finalized.Section10Approvals.Signatures.Count);

            // Verify DOCX generation (Zip + XML validation with all 10 section titles & real finding text)
            var docx = await reportSvc.ExportOfficialReportAsync(audit.Id, "docx", ReportExportLanguage.Bilingual, qmId);
            Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", docx.ContentType);
            Assert.True(docx.Content.Length > 2000);
            Assert.Equal((byte)'P', docx.Content[0]);
            Assert.Equal((byte)'K', docx.Content[1]);

            using (var ms = new MemoryStream(docx.Content))
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                var docEntry = zip.GetEntry("word/document.xml");
                Assert.NotNull(docEntry);
                using var sr = new StreamReader(docEntry!.Open(), Encoding.UTF8);
                var xmlText = await sr.ReadToEndAsync();
                XDocument.Parse(xmlText); // valid well-formed OOXML XML
                Assert.Contains("البيانات العامة", xmlText);
                Assert.Contains("نطاق التدقيق", xmlText);
                Assert.Contains("حالات عدم المطابقة", xmlText);
                Assert.Contains("الاعتماد", xmlText);
                Assert.Contains("نقص سجل المعايرة الدورية", xmlText);
                Assert.Contains("ZU-HC-CTRL-05", xmlText);
                Assert.Contains("w:bidi", xmlText);
            }

            // Verify PDF generation in Bilingual, Ar, and En modes
            foreach (var lang in new[] { ReportExportLanguage.Bilingual, ReportExportLanguage.Ar, ReportExportLanguage.En })
            {
                var pdf = await reportSvc.ExportOfficialReportAsync(audit.Id, "pdf", lang, qmId);
                Assert.Equal("application/pdf", pdf.ContentType);
                Assert.True(pdf.Content.Length > 1500);
                var headerAscii = Encoding.ASCII.GetString(pdf.Content, 0, 8);
                Assert.StartsWith("%PDF-1.4", headerAscii);
                var tailAscii = Encoding.ASCII.GetString(pdf.Content, Math.Max(0, pdf.Content.Length - 64), Math.Min(64, pdf.Content.Length));
                Assert.Contains("%%EOF", tailAscii);
                Assert.Equal(64, pdf.Sha256.Length);

                var fullPdfText = Encoding.ASCII.GetString(pdf.Content);
                Assert.Contains("/Type /Catalog", fullPdfText);
                Assert.Contains("/Type /Pages", fullPdfText);
                if (File.Exists(@"C:\Windows\Fonts\tahoma.ttf"))
                {
                    Assert.Contains("/CIDFontType2", fullPdfText);
                    Assert.Contains("/ToUnicode", fullPdfText);
                }
            }
        }

        [Fact]
        public async Task ScopeE_ServiceAndHttpAuthorization_EnforcesQualityManagerOnlyMutations()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out _, out _);

            var officerId = Guid.NewGuid();
            var inactiveQmId = Guid.NewGuid();
            db.Store.Users.AddRange(new[]
            {
                new User
                {
                    Id = officerId,
                    Username = "qo.health",
                    Email = "qo@zu.edu.jo",
                    FullNameAr = "ضابط جودة المركز",
                    FullNameEn = "Health Quality Officer",
                    IsActive = true
                },
                new User
                {
                    Id = inactiveQmId,
                    Username = "qm.disabled",
                    Email = "qm2@zu.edu.jo",
                    FullNameAr = "مدير جودة معطل",
                    FullNameEn = "Disabled QM",
                    IsActive = false
                }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { UserId = officerId, RoleName = "ROLE_QUALITY_OFFICER" },
                new UserRoleAssignment { UserId = inactiveQmId, RoleName = "ROLE_QUALITY_MANAGER" }
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            var officerToken = MintJwt(officerId, "ROLE_QUALITY_OFFICER");
            var qmToken = MintJwt(qmId, "ROLE_QUALITY_MANAGER");

            // 1. Service-layer direct check blocks non-QM & inactive QM
            var compliancePolicy = new InstitutionalCompliancePolicy();
            var auditSvc = new AuditService(db, compliancePolicy);
            var officerSvc = new QualityOfficerService(db);
            var created = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow,
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() =>
                auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest { ToStatus = "Ready", Reason = "by officer" }, officerId));
            await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() =>
                auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest { ToStatus = "Ready", Reason = "by inactive" }, inactiveQmId));
            await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() =>
                officerSvc.AppointOfficerAsync(new AppointOfficerRequest { OrganizationalUnitId = unitId, NewOfficerUserId = officerId, Reason = "unauthorized" }, officerId));

            // 2. HTTP endpoints enforce 403 for non-QM on Standards, Audits, Policies, Officers, Reports, and DELETE Policy returns 409 Conflict for QM
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", officerToken);

            var ratifyResp = await client.PostAsJsonAsync($"/api/v1/standards/{stdId}/ratify", new RatifyStandardCatalogRequest { RatificationDecreeRef = "D1" });
            Assert.Equal(HttpStatusCode.Forbidden, ratifyResp.StatusCode);

            var scopeResp = await client.PutAsJsonAsync($"/api/v1/audits/{created.Id}/scope/classifications", new UpsertAuditScopeRequest
            {
                Classifications = new() { new() { IsoRequirementId = r1, ApplicabilityStatus = "Applicable" } }
            });
            Assert.Equal(HttpStatusCode.Forbidden, scopeResp.StatusCode);

            var polCreateResp = await client.PostAsJsonAsync("/api/v1/policies", new SavePolicyRequest
            {
                PolicyCode = "POL-FORBIDDEN",
                TitleAr = "محاولة غير مصرحة",
                UnitCode = "HEALTH_CENTER"
            });
            Assert.Equal(HttpStatusCode.Forbidden, polCreateResp.StatusCode);

            var finalizeForbiddenResp = await client.PostAsJsonAsync($"/api/v1/audits/{created.Id}/report/finalize", new FinalizeOfficialReportRequest());
            Assert.Equal(HttpStatusCode.Forbidden, finalizeForbiddenResp.StatusCode);

            var unassignedPreviewResp = await client.GetAsync($"/api/v1/audits/{created.Id}/report/preview");
            Assert.Equal(HttpStatusCode.Forbidden, unassignedPreviewResp.StatusCode);

            // Switch to QM JWT -> DELETE policy returns 409 Conflict; export PDF returns 200 application/pdf
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", qmToken);

            var delResp = await client.DeleteAsync($"/api/v1/policies/{Guid.NewGuid()}");
            Assert.Equal(HttpStatusCode.Conflict, delResp.StatusCode);

            db.Store.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = created.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "QmAttestedWithSupportingDocument",
                ProgrammeReferenceCode = "ZU-PRG-2026-DEV04-E",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Quality Assurance Council",
                DocumentTitle = "Annual Internal Audit Charter 2026/2027",
                IssueDate = new DateTime(2026, 10, 1),
                SourceDocumentId = "CHARTER-2026-03",
                AttestedByUserId = qmId,
                AttestedAtUtc = DateTime.UtcNow,
                AttestationStatement = "QM attested against signed charter CHARTER-2026-03.",
                HistoricalReferenceCode = "TOP-0365",
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            var finalizeOkResp = await client.PostAsJsonAsync($"/api/v1/audits/{created.Id}/report/finalize", new FinalizeOfficialReportRequest
            {
                ComplianceLevel = "PartiallyCompliant",
                RiskLevel = "Medium"
            });
            Assert.Equal(HttpStatusCode.OK, finalizeOkResp.StatusCode);

            var pdfResp = await client.GetAsync($"/api/v1/audits/{created.Id}/report/export?format=pdf&lang=bilingual");
            Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
            Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
            var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
            Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(pdfBytes, 0, 8));

            var docxResp = await client.GetAsync($"/api/v1/audits/{created.Id}/report/export?format=docx&lang=bilingual");
            Assert.Equal(HttpStatusCode.OK, docxResp.StatusCode);
            var docxBytes = await docxResp.Content.ReadAsByteArrayAsync();
            Assert.Equal((byte)'P', docxBytes[0]);
            Assert.Equal((byte)'K', docxBytes[1]);
        }

        [Fact]
        public async Task AcceptanceRemediation_FinalizedSnapshotImmutability_ZeroAppHash_ClosedAiGuard_AndRollbackSafety()
        {
            var (db, auditSvc, policySvc, reportSvc, _, storage, fileVal) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out var r2, out var r3);

            // 1. Default unrated InstitutionalCompliancePolicy strings fit OfficialAuditReport MaxLength constraints
            var eval = new InstitutionalCompliancePolicy().EvaluateAssessmentLabels(null, null, 50.0, 0, 0, 0, 0);
            var maxArLen = typeof(OfficialAuditReport).GetProperty(nameof(OfficialAuditReport.ComplianceLevelAr))!
                .GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.MaxLengthAttribute), false)
                .Cast<System.ComponentModel.DataAnnotations.MaxLengthAttribute>().Single().Length;
            var maxEnLen = typeof(OfficialAuditReport).GetProperty(nameof(OfficialAuditReport.ComplianceLevelEn))!
                .GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.MaxLengthAttribute), false)
                .Cast<System.ComponentModel.DataAnnotations.MaxLengthAttribute>().Single().Length;
            Assert.True(eval.ComplianceLevelAr.Length <= maxArLen, $"ComplianceLevelAr ({eval.ComplianceLevelAr.Length}) exceeds MaxLength ({maxArLen})");
            Assert.True(eval.ComplianceLevelEn.Length <= maxEnLen, $"ComplianceLevelEn ({eval.ComplianceLevelEn.Length}) exceeds MaxLength ({maxEnLen})");

            // 2. Zero-applicability snapshot includes exemption decree/justification in persisted SnapshotPayloadJson
            await auditSvc.RatifyStandardCatalogAsync(stdId, new RatifyStandardCatalogRequest { RatificationDecreeRef = "DEC-CAT-2026" }, qmId);
            var zeroAppAudit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);
            await auditSvc.UpsertAuditScopeClassificationsAsync(zeroAppAudit.Id, new UpsertAuditScopeRequest
            {
                Classifications = new()
                {
                    new() { IsoRequirementId = r1, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "بند مستبعد بقرار عمادة الجودة للدورة التجريبية." },
                    new() { IsoRequirementId = r2, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "بند مستبعد بقرار عمادة الجودة للدورة التجريبية." },
                    new() { IsoRequirementId = r3, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "بند مستبعد بقرار عمادة الجودة للدورة التجريبية." }
                }
            }, qmId);
            await auditSvc.AuthorizeScopeExemptionAsync(zeroAppAudit.Id, new AuthorizeScopeExemptionRequest
            {
                DecreeReference = "DEC-ZERO-APP-77",
                Justification = "استثناء رسمي موثق للدورة التمهيدية بدون انطباق فعلي."
            }, qmId);
            var snapDto = await auditSvc.RatifyAuditScopeAsync(zeroAppAudit.Id, new RatifyAuditScopeRequest { RatificationNotes = "Locked" }, qmId);
            var persistedSnap = db.Store.AuditScopeSnapshots.Single(s => s.AuditId == zeroAppAudit.Id);
            Assert.Contains("DEC-ZERO-APP-77", persistedSnap.SnapshotPayloadJson);
            Assert.Equal(snapDto.ScopeSnapshotSha256, persistedSnap.ScopeSnapshotSha256);

            // 3. Finalized report snapshot stays immutable on subsequent GET/Export even if audit data changes afterwards
            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-3),
                EndDate = DateTime.UtcNow.AddDays(7),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            db.Store.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "QmAttestedWithSupportingDocument",
                ProgrammeReferenceCode = "ZU-PRG-2026-DEV04-IMM",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Quality Assurance Council",
                DocumentTitle = "Annual Internal Audit Charter 2026/2027",
                IssueDate = new DateTime(2026, 10, 1),
                SourceDocumentId = "CHARTER-2026-04",
                AttestedByUserId = qmId,
                AttestedAtUtc = DateTime.UtcNow,
                AttestationStatement = "QM attested against signed charter CHARTER-2026-04.",
                HistoricalReferenceCode = "TOP-0365",
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            // Finalize without explicit rating -> exercises widened defaults safely
            var finalized = await reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest
            {
                ConclusionSummaryAr = "تقرير معتمد أولياً بانتظار قرار التصنيف النهائي."
            }, qmId);
            Assert.Equal("Finalized", finalized.ReportStatus);
            Assert.Equal(eval.ComplianceLevelEn, finalized.Section8OverallAssessment.ComplianceLevelEn);
            Assert.Empty(finalized.Section5NonConformities);

            // Log a new finding AFTER finalization: GET report must continue returning the frozen Finalized snapshot
            await auditSvc.LogAuditFindingAsync(audit.Id, new LogAuditFindingRequest
            {
                IsoRequirementId = r1,
                FindingType = "MinorNonConformance",
                Description = "ملاحظة مضافة بعد اعتماد التقرير ولا يجب أن تغير النسخة المجمدة."
            }, qmId);

            var fetchedAfterMutation = await reportSvc.BuildOfficialReportAsync(audit.Id, qmId);
            Assert.Equal("Finalized", fetchedAfterMutation.ReportStatus);
            Assert.Equal(finalized.Section10Approvals.ContentSha256, fetchedAfterMutation.Section10Approvals.ContentSha256);
            Assert.Empty(fetchedAfterMutation.Section5NonConformities);

            // 4. AI RecordQmDecisionAsync enforces active QM + blocks Closed audits even at service layer
            var nonQmId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = nonQmId, Username = "auditor.read", Email = "a@zu.edu.jo", FullNameAr = "مدقق", FullNameEn = "Auditor", IsActive = true });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment { UserId = nonQmId, RoleName = "ROLE_LEAD_AUDITOR" });
            db.Store.FixupNavigations();

            var aiSvc = new AiAdvisoryService(db, new StubOfflineAiClient(), storage, policySvc, Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }));
            var draftBundle = new AiAuditDraftBundleDto
            {
                AuditId = audit.Id,
                Drafts = new()
                {
                    new AiFindingDraftDto
                    {
                        DraftId = "D-ACCEPT-01",
                        IsoRequirementId = r1,
                        ItemCode = "4.1",
                        AiConclusionCategory = "NON_CONFORMING",
                        SummaryAr = "مسودة استشارية اختبارية.",
                        QmDecisionStatus = "PendingReview"
                    }
                }
            };
            await File.WriteAllTextAsync(Path.Combine(_tempRoot, "ai_advisory", $"{audit.Id:D}.json"), JsonSerializer.Serialize(draftBundle));

            await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() =>
                aiSvc.RecordQmDecisionAsync(audit.Id, "D-ACCEPT-01", new QmDraftDecisionRequest { Decision = "Accept", RecordFormalFinding = true }, nonQmId));

            // Closed audit blocks AI finding promotion & review decisions at service layer
            var targetAuditEntity = db.Store.Audits.Single(a => a.Id == audit.Id);
            targetAuditEntity.CurrentStatus = "Closed";
            var closedEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                aiSvc.RecordQmDecisionAsync(audit.Id, "D-ACCEPT-01", new QmDraftDecisionRequest { Decision = "Accept", RecordFormalFinding = true }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditNotEditable, closedEx.ErrorCode);

            // 5. Verify DEV-04 Rollback SQL includes non-empty table protection guard across all 6 tables
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var rollbackSql = await File.ReadAllTextAsync(Path.Combine(repoRoot, "database", "migrations", "DEV04_V1_SCOPE_POLICY_AND_REPORT_ROLLBACK.sql"));
            Assert.Contains("ROLLBACK_ABORTED_NON_EMPTY_TABLES", rollbackSql);
            Assert.Contains("audit_scope_snapshots", rollbackSql);
            Assert.Contains("official_audit_reports", rollbackSql);

            // 6. Verify DEV-04 SQL migration columns match widened MaxLength(150) & content SHA-256 check
            var migrationSql = await File.ReadAllTextAsync(Path.Combine(repoRoot, "database", "migrations", "DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql"));
            Assert.Contains("compliance_level_en VARCHAR(150)", migrationSql);
            Assert.Contains("compliance_level_ar VARCHAR(150)", migrationSql);
            Assert.Contains("chk_official_report_sha256", migrationSql);
        }

        [Fact]
        public async Task DuplicateOrRevokedCatalogRatification_Returns409ConflictAtServiceAndController()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out var stdId, out _, out _, out _, out _);

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // First ratification succeeds (200 OK)
            var firstResp = await client.PostAsJsonAsync($"/api/v1/standards/{stdId}/ratify",
                new RatifyStandardCatalogRequest { RatificationDecreeRef = "DEC-FIRST-2026" });
            Assert.Equal(HttpStatusCode.OK, firstResp.StatusCode);

            // Second ratification of already-Ratified catalog returns 409 Conflict instead of hitting DB immutability trigger with 500
            var secondResp = await client.PostAsJsonAsync($"/api/v1/standards/{stdId}/ratify",
                new RatifyStandardCatalogRequest { RatificationDecreeRef = "DEC-SECOND-2026" });
            Assert.Equal(HttpStatusCode.Conflict, secondResp.StatusCode);
            var err = await secondResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal("CATALOG_ALREADY_RATIFIED", err!.ErrorCode);
        }

        [Fact]
        public async Task LogAuditFinding_DateOnlyResponseDueDate_ConfiguresDateColumnAndNormalizesKind()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var reqId, out _, out _);
            var auditId = Guid.NewGuid();
            factory.Store.Audits.Add(new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                OrganizationalUnit = factory.Store.OrganizationalUnits.First(u => u.Id == unitId),
                IsoStandardId = stdId,
                CurrentStatus = "Assessment",
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(10),
                LeadAuditorUserId = qmId,
                CreatedAtUtc = DateTime.UtcNow
            });

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // Send ISO yyyy-MM-dd from <input type="date"> which deserializes with DateTimeKind.Unspecified
            var payload = new
            {
                isoRequirementId = reqId,
                findingType = "MinorNonConformance",
                description = "Diagnostic test finding for Npgsql date-only column mapping validation.",
                responseDueDate = "2026-12-20"
            };
            var resp = await client.PostAsJsonAsync($"/api/v1/audits/{auditId}/findings", payload);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var finding = await resp.Content.ReadFromJsonAsync<AuditFindingItemDto>();
            Assert.NotNull(finding);
            Assert.Equal(DateTimeKind.Utc, finding!.ResponseDueDate.Kind);

            // Also verify real IsoDbContext model maps ResponseDueDate as PostgreSQL 'date'
            var npgsqlOptions = new DbContextOptionsBuilder<IsoDbContext>()
                .UseNpgsql("Host=localhost;Database=verify_model_only;Username=verify_only")
                .Options;
            using var npgsqlCtx = new IsoDbContext(npgsqlOptions);
            var entityType = npgsqlCtx.Model.FindEntityType(typeof(AuditFinding));
            Assert.NotNull(entityType);
            var colType = entityType!.FindProperty(nameof(AuditFinding.ResponseDueDate))!.GetColumnType();
            Assert.Equal("date", colType);
        }

        private sealed class StubOfflineAiClient : IAiAnalysisClient
        {
            public Task<AiServiceStatusDto> GetHealthAsync(CancellationToken cancellationToken = default)
                => Task.FromResult(new AiServiceStatusDto { Enabled = true, IsOnline = false, AirGapped = true });

            public Task<FastApiAnalyzeAuditResponse?> AnalyzeAuditAsync(FastApiAnalyzeAuditRequest request, CancellationToken cancellationToken = default)
                => Task.FromResult<FastApiAnalyzeAuditResponse?>(null);
        }
    }
}
