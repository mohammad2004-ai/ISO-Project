using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    /// <summary>
    /// Phase 2B Integration Tests running directly against the native JSON Storage Engine:
    /// Verifies all 5 Phase 2B JSON collections, HEALTH_CENTER-only submission constraints,
    /// forged scan blocking, authoritative scanner gateway execution, append-only event immutability,
    /// submitted revision immutability, and attachment promotion with mandatory PendingScan start state.
    /// </summary>
    [Collection("DatabaseIntegrationTests")]
    public class P2BSubmissionPostgreSqlTests
    {
        private static readonly Guid QualityManagerUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid FacultyItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid OpenHealthCenterAuditId = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000001");

        private static IFormFile CreateMinimalPdfFormFile(string fileName)
        {
            var pdfBytes = Encoding.ASCII.GetBytes(
                "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n2 0 obj\n<< /Length 44 >>\nstream\nBT /F1 12 Tf 72 720 Td (ZU Health Center Test) Tj ET\nendstream\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n");
            var stream = new MemoryStream(pdfBytes);
            return new FormFile(stream, 0, pdfBytes.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };
        }

        [Fact]
        public async Task P2B_JsonStorage_Schema_Triggers_Scanner_And_Lifecycle_WorkEndToEnd()
        {
            using var factory = new TestWebApplicationFactory();
            using var _client = factory.CreateClient();

            // 1. Verify all 5 Phase 2B JSON collections are initialized & registered in manifest
            using (var scope = factory.Services.CreateScope())
            {
                var store = scope.ServiceProvider.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();

                var p2bCollections = new[]
                {
                    JsonCollectionNames.UnitSubmissionRequests,
                    JsonCollectionNames.UnitSubmissionRevisions,
                    JsonCollectionNames.UnitSubmissionAttachments,
                    JsonCollectionNames.UnitSubmissionAttachmentScanEvents,
                    JsonCollectionNames.UnitSubmissionEvents
                };

                foreach (var col in p2bCollections)
                {
                    Assert.True(store.Manifest.CollectionInventory.ContainsKey(col), $"Missing manifest entry '{col}'.");
                    var path = Path.Combine(store.StateDirectoryPath, JsonCollectionNames.GetCollectionFileName(col));
                    Assert.True(File.Exists(path), $"Missing Phase 2B JSON collection file '{path}'.");
                }
            }

            // Ensure baseline HC Rep is reset and provision test HC Rep user
            var hcRepUserId = Guid.NewGuid();
            using (var scope = factory.Services.CreateScope())
            {
                var hcService = scope.ServiceProvider.GetRequiredService<IHealthCenterRepService>();
                var current = await hcService.GetCurrentAsync(QualityManagerUserId);
                if (current.HasActiveRep)
                {
                    await hcService.RevokeAsync(
                        new RevokeHealthCenterRepRequest { Reason = "Reset baseline before P2B submission test" },
                        QualityManagerUserId);
                }

                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var seedHash = (await db.Users.AsNoTracking().FirstAsync(u => u.Id == QualityManagerUserId)).PasswordHash;
                db.Users.Add(new User
                {
                    Id = hcRepUserId,
                    Username = $"p2b.sub.rep.{hcRepUserId:N}".Substring(0, 24),
                    Email = $"p2b.sub.{hcRepUserId:N}@zu.edu.jo",
                    EmployeeNumber = $"93{Random.Shared.Next(1000, 9999)}",
                    FullNameAr = "ممثل المركز للتقارير",
                    FullNameEn = "HC Submission Test Rep",
                    PasswordHash = seedHash,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();

                await hcService.AssignAsync(
                    new AssignHealthCenterRepRequest
                    {
                        UserId = hcRepUserId,
                        Reason = "Authorize HC Rep for P2B submission integration verification"
                    },
                    QualityManagerUserId);
            }

            // 2. Non-HEALTH_CENTER unit submission request MUST fail at JsonIntegrityValidator layer (23514)
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.UnitSubmissionRequests.Add(new UnitSubmissionRequest
                {
                    Id = Guid.NewGuid(),
                    AuditId = OpenHealthCenterAuditId,
                    OrganizationalUnitId = FacultyItUnitId,
                    UnitCode = "FAC_IT",
                    Title = "Unauthorized non-HC unit submission",
                    Description = "Must be rejected by storage integrity validator",
                    CreatedByUserId = QualityManagerUserId,
                    Status = SubmissionRequestStatuses.Requested,
                    CreatedAtUtc = DateTime.UtcNow
                });
                var unitEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", unitEx.SqlState);
            }

            // 3. Create submission request (QM) + upload attachment (HC Rep) -> PendingScan
            Guid requestId;
            Guid attachmentId;
            string attachmentSha256;
            using (var scope = factory.Services.CreateScope())
            {
                var subService = scope.ServiceProvider.GetRequiredService<ISubmissionService>();
                var createdReq = await subService.CreateRequestAsync(
                    new CreateSubmissionRequestDto
                    {
                        AuditId = OpenHealthCenterAuditId,
                        Title = "P2B JSON Storage Lifecycle Verification Request",
                        Description = "Testing full lifecycle and scanner gates on JSON runtime",
                        RequiredReportFields = new List<string> { "executiveSummary" },
                        RequiredEvidenceDescriptions = new List<string> { "Monthly Health Center Quality Log PDF" },
                        IdempotencyKey = $"P2B_REQ_{Guid.NewGuid():N}"
                    },
                    QualityManagerUserId);
                requestId = createdReq.Request.Id;

                var uploadedAtt = await subService.UploadAttachmentAsync(
                    requestId,
                    CreateMinimalPdfFormFile("hc-report-att1.pdf"),
                    "Initial clean test PDF",
                    hcRepUserId);
                attachmentId = uploadedAtt.Id;
                attachmentSha256 = uploadedAtt.Sha256Hash;
                Assert.Equal(FileSecurityScanStatuses.PendingScan, uploadedAtt.FileSecurityScanStatus);
            }

            // 4. Direct forged update to UnitSubmissionAttachment.FileSecurityScanStatus = Passed without scan event MUST fail
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var att = await db.UnitSubmissionAttachments.FirstAsync(a => a.Id == attachmentId);
                att.FileSecurityScanStatus = FileSecurityScanStatuses.Passed;
                att.ScannerIdentity = "forged-app";
                att.ScanReportCorrelationId = $"FORGED-{Guid.NewGuid():N}";
                db.UnitSubmissionAttachments.Update(att);
                var forgeEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.True(forgeEx.SqlState == "42501" || forgeEx.SqlState == "23514", $"Expected 42501 or 23514, got {forgeEx.SqlState}");
            }

            // 5. Dedicated Authoritative Scanner Gateway succeeds and records append-only scan event
            using (var scope = factory.Services.CreateScope())
            {
                var scanGateway = scope.ServiceProvider.GetRequiredService<ISubmissionAttachmentSecurityScanGateway>();
                var now = DateTime.UtcNow;
                var scanResult = await scanGateway.ExecuteAttachmentSecurityScanAsync(
                    new SubmissionAttachmentSecurityScanCommand(
                        attachmentId,
                        FileSecurityScanStatuses.Passed,
                        "zu-clamav-daemon",
                        "ClamAV",
                        "1.4.2",
                        "27450",
                        attachmentSha256,
                        $"P2B-JSON-SCAN-{attachmentId:N}",
                        now.AddSeconds(-2),
                        now,
                        "Clean authoritative scan on JSON runtime"));

                Assert.Equal(FileSecurityScanStatuses.Passed, scanResult.ResultingScanStatus);
            }

            // 6. HC Rep submits Rev 1 -> verify submitted revision & append-only events cannot be mutated/deleted
            using (var scope = factory.Services.CreateScope())
            {
                var subService = scope.ServiceProvider.GetRequiredService<ISubmissionService>();
                var submitted = await subService.SubmitPackageAsync(
                    requestId,
                    new SubmitSubmissionPackageDto
                    {
                        ExecutiveSummary = "Health Center Q4 summary submitted cleanly",
                        ActivitiesCompleted = "Completed clinic calibration and sterilization audit",
                        IdempotencyKey = $"P2B_SUB_{Guid.NewGuid():N}"
                    },
                    hcRepUserId);
                Assert.Equal(SubmissionRequestStatuses.Submitted, submitted.Request.Status);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var rev1 = await db.UnitSubmissionRevisions.FirstAsync(r => r.SubmissionRequestId == requestId && r.RevisionNumber == 1);
                rev1.ExecutiveSummary = "TAMPERED POST SUBMISSION";
                db.UnitSubmissionRevisions.Update(rev1);
                var revEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", revEx.SqlState);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var ev = await db.UnitSubmissionEvents.FirstAsync(e => e.SubmissionRequestId == requestId);
                ev.CommentText = "TAMPERED EVENT";
                db.UnitSubmissionEvents.Update(ev);
                var evEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", evEx.SqlState);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var scanEv = await db.UnitSubmissionAttachmentScanEvents.FirstAsync(e => e.AttachmentId == attachmentId);
                scanEv.Notes = "TAMPERED SCAN NOTE";
                db.UnitSubmissionAttachmentScanEvents.Update(scanEv);
                var scanEvEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", scanEvEx.SqlState);
            }

            // 7. QM reviews, accepts, and promotes attachment -> promoted EvidenceVersion starts PendingScan
            using (var scope = factory.Services.CreateScope())
            {
                var subService = scope.ServiceProvider.GetRequiredService<ISubmissionService>();
                await subService.StartReviewAsync(requestId, new StartSubmissionReviewDto(), QualityManagerUserId);
                await subService.AcceptForAuditReviewAsync(
                    requestId,
                    new AcceptSubmissionDto { ReviewComment = "Accepted for audit review" },
                    QualityManagerUserId);

                var promoted = await subService.PromoteAttachmentToEvidenceAsync(
                    requestId,
                    attachmentId,
                    new PromoteSubmissionAttachmentDto
                    {
                        DocumentCode = $"DOC-P2B-{Guid.NewGuid():N}".Substring(0, 18),
                        DocumentTitle = "Promoted HC Report Attachment",
                        Category = "Operational",
                        RevisionReason = "Initial promotion from HC submission"
                    },
                    QualityManagerUserId);

                Assert.Equal(FileSecurityScanStatuses.PendingScan, promoted.FileSecurityScanStatus);
                Assert.Equal(HealthCenterUnitId, (await scope.ServiceProvider.GetRequiredService<IsoDbContext>().EvidenceDocuments
                    .AsNoTracking()
                    .FirstAsync(d => d.Id == promoted.EvidenceDocumentId)).OrganizationalUnitId);
            }
        }
    }
}
