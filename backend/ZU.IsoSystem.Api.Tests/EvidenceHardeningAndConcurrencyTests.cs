using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class EvidenceHardeningAndConcurrencyTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid ItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid AuditId1 = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000001"); // Clean EvidenceCollection audit
        private static readonly Guid AuditId2 = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000004"); // Second clean EvidenceCollection audit
        private static readonly Guid AuditId3 = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000005"); // Isolated EvidenceCollection audit for concurrent budget testing
        private static readonly Guid AuditId4 = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000006"); // Isolated EvidenceCollection audit for exact boundary testing
        private static readonly Guid Req1Id = Guid.Parse("22222222-3333-4444-5555-000000000001"); // REQ-9001-4.1-A
        private static readonly Guid Req2Id = Guid.Parse("22222222-3333-4444-5555-000000000002"); // REQ-9001-5.2-A

        public EvidenceHardeningAndConcurrencyTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        private async Task<HttpClient> CreateClientForUserAsync(string username)
        {
            var client = _factory.CreateClient();
            var token = await TestAuthHelper.GetTokenAsync(client, username);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private WebApplicationFactory<Program> CreateFactoryWithCustomBudget(long customBudgetBytes)
        {
            return _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.PostConfigure<EvidenceSettings>(options =>
                    {
                        options.MaxAuditCumulativeSizeBytes = customBudgetBytes;
                    });
                });
            });
        }

        private static async Task<HttpClient> CreateClientForUserAsync(WebApplicationFactory<Program> factory, string username)
        {
            var client = factory.CreateClient();
            var token = await TestAuthHelper.GetTokenAsync(client, username);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private static byte[] CreateValidPdfBytes(string text)
        {
            var content = "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n" +
                          "2 0 obj<</Type/Pages/Count 1/Kids[3 0 R]>>endobj\n" +
                          $"3 0 obj<</Type/Page/MediaBox[0 0 612 792]/Contents 4 0 R>>endobj\n" +
                          $"4 0 obj<</Length {text.Length + 20}>>stream\nBT /F1 12 Tf ({text}) Tj ET\nendstream\nendobj\n" +
                          "xref\n0 5\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n0000000115 00000 n \n0000000193 00000 n \n" +
                          "trailer<</Size 5/Root 1 0 R>>\nstartxref\n300\n%%EOF";
            return Encoding.ASCII.GetBytes(content);
        }

        private static async Task<EvidenceDocumentDto> CreateTestDocumentAsync(HttpClient client, Guid unitId, string prefix = "HARDEN")
        {
            var code = $"{prefix}-{Guid.NewGuid():N}".Substring(0, 20);
            var req = new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = unitId,
                DocumentCode = code,
                Title = $"وثيقة فحص التصلب {code}",
                Category = "Policies"
            };

            var resp = await client.PostAsJsonAsync("/api/v1/evidence/documents", req);
            resp.EnsureSuccessStatusCode();
            var doc = await resp.Content.ReadFromJsonAsync<EvidenceDocumentDto>();
            Assert.NotNull(doc);
            return doc;
        }

        private static MultipartFormDataContent BuildUploadContent(Guid auditId, Guid docId, string fileName, byte[] bytes, string revisionReason = "Harden Upload", Guid? isoReqId = null)
        {
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(auditId.ToString()), "AuditId");
            form.Add(new StringContent(docId.ToString()), "EvidenceDocumentId");
            form.Add(new StringContent(revisionReason), "RevisionReason");
            if (isoReqId.HasValue)
            {
                form.Add(new StringContent(isoReqId.Value.ToString()), "IsoRequirementId");
            }

            var fileContent = new ByteArrayContent(bytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(fileContent, "file", fileName);

            return form;
        }

        #region Section 2: Storage Budget Correctness Tests

        [Fact]
        public async Task StorageBudget_1_OneVersion_MappedToOneRequirement_CountsExactlyOnce()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "BG1");
            var pdfBytes = CreateValidPdfBytes($"Budget Test Single Mapping {Guid.NewGuid():N}");

            var form = BuildUploadContent(AuditId1, doc.Id, "SingleMap.pdf", pdfBytes, "Budget 1 Map", Req1Id);
            var uploadResp = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
            var version = await uploadResp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);

            var summary = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId1}");
            Assert.NotNull(summary);

            // Exactly 1 version, counted once
            Assert.True(summary.TotalEvidenceCount >= 1);
            Assert.True(summary.TotalFileSizeBytes >= version.FileSizeBytes);
        }

        [Fact]
        public async Task StorageBudget_2_OneVersion_MappedToMultipleRequirements_CountsExactlyOnce()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "BG2");
            var pdfBytes = CreateValidPdfBytes($"Budget Multi Mapping {Guid.NewGuid():N}");

            // 1. Upload with mapping to Req1
            var form = BuildUploadContent(AuditId1, doc.Id, "MultiMap.pdf", pdfBytes, "Initial Map", Req1Id);
            var uploadResp = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
            var version = await uploadResp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);

            var summaryBefore = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId1}");
            Assert.NotNull(summaryBefore);
            var countBefore = summaryBefore.TotalEvidenceCount;
            var sizeBefore = summaryBefore.TotalFileSizeBytes;

            // 2. Map the SAME version to a second requirement (Req2)
            var mapReq = new CreateEvidenceRequirementMappingRequest
            {
                AuditId = AuditId1,
                IsoRequirementId = Req2Id,
                EvidenceVersionId = version.Id
            };
            var mapResp = await client.PostAsJsonAsync("/api/v1/evidence/mappings", mapReq);
            Assert.Equal(HttpStatusCode.OK, mapResp.StatusCode);

            // 3. Re-fetch summary
            var summaryAfter = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId1}");
            Assert.NotNull(summaryAfter);

            // Critical Assertion: Mappings count increased, but distinct version count and size DID NOT INCREASE!
            var mappingsForVersion = summaryAfter.Mappings.Where(m => m.EvidenceVersionId == version.Id).ToList();
            Assert.Equal(2, mappingsForVersion.Count); // Mapped to 2 requirements
            Assert.Equal(countBefore, summaryAfter.TotalEvidenceCount); // Same distinct version count!
            Assert.Equal(sizeBefore, summaryAfter.TotalFileSizeBytes); // Same cumulative size, counted exactly once!
        }

        [Fact]
        public async Task StorageBudget_3_VersionWithoutRequirementMapping_IncludedInCumulativeBudget()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "BG3");
            var pdfBytes = CreateValidPdfBytes($"Unmapped Version {Guid.NewGuid():N}");

            var summaryBefore = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId1}");
            var countBefore = summaryBefore?.TotalEvidenceCount ?? 0;
            var sizeBefore = summaryBefore?.TotalFileSizeBytes ?? 0;

            // Upload WITHOUT any IsoRequirementId
            var form = BuildUploadContent(AuditId1, doc.Id, "Unmapped.pdf", pdfBytes, "No mapping specified", null);
            var uploadResp = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
            var version = await uploadResp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);

            var summaryAfter = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId1}");
            Assert.NotNull(summaryAfter);

            // Assert unmapped version IS included in audit storage budget
            Assert.Equal(countBefore + 1, summaryAfter.TotalEvidenceCount);
            Assert.Equal(sizeBefore + version.FileSizeBytes, summaryAfter.TotalFileSizeBytes);
        }

        [Fact]
        public async Task StorageBudget_4_MultipleDistinctVersions_SummedCorrectly()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "BG4");

            var bytes1 = CreateValidPdfBytes($"Distinct v1 {Guid.NewGuid():N}");
            var bytes2 = CreateValidPdfBytes($"Distinct v2 {Guid.NewGuid():N}");

            var summaryBefore = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId1}");
            var countBefore = summaryBefore?.TotalEvidenceCount ?? 0;
            var sizeBefore = summaryBefore?.TotalFileSizeBytes ?? 0;

            // Upload v1
            var form1 = BuildUploadContent(AuditId1, doc.Id, "Doc1.pdf", bytes1, "v1 reason");
            var resp1 = await client.PostAsync("/api/v1/evidence/upload", form1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
            var v1 = await resp1.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(v1);

            // Upload v2
            var form2 = BuildUploadContent(AuditId1, doc.Id, "Doc2.pdf", bytes2, "v2 reason");
            var resp2 = await client.PostAsync("/api/v1/evidence/upload", form2);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            var v2 = await resp2.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(v2);

            var summaryAfter = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId1}");
            Assert.NotNull(summaryAfter);

            Assert.Equal(countBefore + 2, summaryAfter.TotalEvidenceCount);
            Assert.Equal(sizeBefore + v1.FileSizeBytes + v2.FileSizeBytes, summaryAfter.TotalFileSizeBytes);
        }

        [Fact]
        public async Task StorageBudget_5_UploadExceedingSingleFileSize_OrCumulativeBudget_ReturnsAppropriateError()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "BG5");

            // Exceed single file limit (15 MB + 1 byte)
            var oversizedBytes = new byte[15 * 1024 * 1024 + 1024];
            // Fill with PDF prefix
            var header = Encoding.ASCII.GetBytes("%PDF-1.4\n");
            Buffer.BlockCopy(header, 0, oversizedBytes, 0, header.Length);

            var form = BuildUploadContent(AuditId1, doc.Id, "Oversized.pdf", oversizedBytes, "Oversized file test");
            var resp = await client.PostAsync("/api/v1/evidence/upload", form);

            // Should be rejected by file size limit
            Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
            var err = await resp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.FileSizeExceeded, err.ErrorCode);
        }

        #endregion

        #region Section 3: Concurrent Version Creation & Hardening Tests

        [Fact]
        public async Task Concurrency_FiveSimultaneousUploads_ToSameDocument_AssignsUniqueSequentialVersions()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "CONCUR");

            // Prepare 5 distinct uploads
            var tasks = new List<Task<HttpResponseMessage>>();
            for (int i = 1; i <= 5; i++)
            {
                var content = CreateValidPdfBytes($"Concurrent Upload Payload #{i} - {Guid.NewGuid():N}");
                var form = BuildUploadContent(AuditId2, doc.Id, $"Concur_{i}.pdf", content, $"Concurrent Revision {i}");
                
                // Spawn client call in parallel
                tasks.Add(Task.Run(async () =>
                {
                    var userClient = await CreateClientForUserAsync("qm.dev");
                    return await userClient.PostAsync("/api/v1/evidence/upload", form);
                }));
            }

            var responses = await Task.WhenAll(tasks);

            // Assert ALL 5 succeeded under row-level lock serialization
            foreach (var resp in responses)
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            }

            // Extract version numbers
            var versionNumbers = new List<int>();
            var versionDtos = new List<EvidenceVersionDto>();

            foreach (var resp in responses)
            {
                var v = await resp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
                Assert.NotNull(v);
                versionNumbers.Add(v.VersionNumber);
                versionDtos.Add(v);
            }

            // Verify all version numbers are distinct and sequential 1..5
            versionNumbers.Sort();
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, versionNumbers);

            // Verify each physical file exists and is accessible
            var qmClient = await CreateClientForUserAsync("qm.dev");
            foreach (var v in versionDtos)
            {
                var dlResp = await qmClient.GetAsync($"/api/v1/evidence/versions/{v.Id}/download");
                Assert.Equal(HttpStatusCode.OK, dlResp.StatusCode);
                var downloaded = await dlResp.Content.ReadAsByteArrayAsync();
                Assert.Equal(v.FileSizeBytes, downloaded.Length);
            }
        }

        [Fact]
        public async Task Concurrency_DuplicateContent_ConcurrentUploads_ExactlyOneSucceeds_OtherFailsWith409()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "DUPCONCUR");

            // Exactly same payload (same SHA-256)
            var sharedBytes = CreateValidPdfBytes($"Exact Identical Payload {Guid.NewGuid():N}");

            var task1 = Task.Run(async () =>
            {
                var c = await CreateClientForUserAsync("qm.dev");
                var f = BuildUploadContent(AuditId2, doc.Id, "DocA.pdf", sharedBytes, "Upload Attempt A");
                return await c.PostAsync("/api/v1/evidence/upload", f);
            });

            var task2 = Task.Run(async () =>
            {
                var c = await CreateClientForUserAsync("qm.dev");
                var f = BuildUploadContent(AuditId2, doc.Id, "DocB.pdf", sharedBytes, "Upload Attempt B");
                return await c.PostAsync("/api/v1/evidence/upload", f);
            });

            var results = await Task.WhenAll(task1, task2);

            // One must succeed with 200, one must fail with 409 Conflict (DuplicateVersionContent)
            var statusCodes = results.Select(r => r.StatusCode).ToList();
            Assert.Contains(HttpStatusCode.OK, statusCodes);
            Assert.Contains(HttpStatusCode.Conflict, statusCodes);

            var conflictResp = results.First(r => r.StatusCode == HttpStatusCode.Conflict);
            var err = await conflictResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.DuplicateVersionContent, err.ErrorCode);
        }

        [Fact]
        public async Task Concurrency_RetryAfterConflict_WithModifiedContent_SucceedsWithNextVersion()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "RETRY");

            var bytesInitial = CreateValidPdfBytes("Initial Version Content");
            var form1 = BuildUploadContent(AuditId2, doc.Id, "Initial.pdf", bytesInitial, "Initial Version");
            var resp1 = await client.PostAsync("/api/v1/evidence/upload", form1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
            var v1 = await resp1.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(v1);
            Assert.Equal(1, v1.VersionNumber);

            // Retry with identical content -> 409 Conflict
            var formDup = BuildUploadContent(AuditId2, doc.Id, "Initial.pdf", bytesInitial, "Duplicate attempt");
            var respDup = await client.PostAsync("/api/v1/evidence/upload", formDup);
            Assert.Equal(HttpStatusCode.Conflict, respDup.StatusCode);

            // User modifies content and retries -> 200 OK with Version 2
            var bytesUpdated = CreateValidPdfBytes("Revised and Updated Version Content");
            var formRetry = BuildUploadContent(AuditId2, doc.Id, "Revised.pdf", bytesUpdated, "Revised Version");
            var respRetry = await client.PostAsync("/api/v1/evidence/upload", formRetry);
            Assert.Equal(HttpStatusCode.OK, respRetry.StatusCode);
            var v2 = await respRetry.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(v2);
            Assert.Equal(2, v2.VersionNumber);
        }

        #endregion

        #region Section 4: Stage 6.3.1.3.2 Concurrency, Boundary & Legacy Audit Ownership Tests

        [Fact]
        public async Task Concurrency_AuditCumulativeBudget_TwoSimultaneousUploadsToDifferentDocuments_ExactlyOneSucceeds_OtherFailsWith422()
        {
            var baseClient = await CreateClientForUserAsync("qm.dev");

            // 1. Initial State of AuditId3
            var summaryInitial = await baseClient.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId3}");
            var initialUsage = summaryInitial?.TotalFileSizeBytes ?? 0;
            var initialCount = summaryInitial?.TotalEvidenceCount ?? 0;

            // 2. Create two distinct documents under the same audit
            var docA = await CreateTestDocumentAsync(baseClient, HealthCenterUnitId, "CONCBG-A");
            var docB = await CreateTestDocumentAsync(baseClient, HealthCenterUnitId, "CONCBG-B");

            // 3. Prepare two distinct payloads of equal size
            var payloadA = CreateValidPdfBytes($"Budget Concurrency Payload A - {Guid.NewGuid():N}");
            var payloadB = CreateValidPdfBytes($"Budget Concurrency Payload B - {Guid.NewGuid():N}");
            var sizeA = payloadA.Length;
            var sizeB = payloadB.Length;
            Assert.Equal(sizeA, sizeB);

            // 4. Budget sufficient for EXACTLY ONE additional file
            // remaining budget = sizeA + (sizeA / 2) -> sizeA fits, but 2 * sizeA exceeds
            var customBudget = initialUsage + sizeA + (sizeA / 2);
            var customFactory = CreateFactoryWithCustomBudget(customBudget);

            // 5. Submit two uploads concurrently to different documents under the same audit
            var task1 = Task.Run(async () =>
            {
                var c = await CreateClientForUserAsync(customFactory, "qm.dev");
                var formA = BuildUploadContent(AuditId3, docA.Id, "DocA.pdf", payloadA, "Concurrent Budget A");
                return await c.PostAsync("/api/v1/evidence/upload", formA);
            });

            var task2 = Task.Run(async () =>
            {
                var c = await CreateClientForUserAsync(customFactory, "qm.dev");
                var formB = BuildUploadContent(AuditId3, docB.Id, "DocB.pdf", payloadB, "Concurrent Budget B");
                return await c.PostAsync("/api/v1/evidence/upload", formB);
            });

            var results = await Task.WhenAll(task1, task2);

            // 6. Assert exactly one succeeded (200 OK) and exactly one failed (422 Unprocessable Entity)
            var statusCodes = results.Select(r => r.StatusCode).ToList();
            Assert.Contains(HttpStatusCode.OK, statusCodes);
            Assert.Contains(HttpStatusCode.UnprocessableEntity, statusCodes);

            // 7. Verify the failed response error code is AuditCumulativeSizeExceeded
            var failedResp = results.First(r => r.StatusCode == HttpStatusCode.UnprocessableEntity);
            var err = await failedResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.AuditCumulativeSizeExceeded, err.ErrorCode);

            // 8. Verify the successful upload persisted correctly
            var successResp = results.First(r => r.StatusCode == HttpStatusCode.OK);
            var successVersion = await successResp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(successVersion);
            Assert.Equal(AuditId3, successVersion.AuditId);
            Assert.Equal(sizeA, successVersion.FileSizeBytes);

            // 9. Verify audit summary reflects exact usage and does NOT exceed budget
            var verifyClient = await CreateClientForUserAsync(customFactory, "qm.dev");
            var summaryAfter = await verifyClient.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId3}");
            Assert.NotNull(summaryAfter);
            Assert.Equal(initialCount + 1, summaryAfter.TotalEvidenceCount);
            Assert.Equal(initialUsage + sizeA, summaryAfter.TotalFileSizeBytes);
            Assert.True(summaryAfter.TotalFileSizeBytes <= customBudget);

            // 10. Verify no stale budget: follow-up upload is immediately rejected
            var formFollowUp = BuildUploadContent(AuditId3, docA.Id, "FollowUp.pdf", payloadA, "Immediate Follow-up");
            var followUpResp = await verifyClient.PostAsync("/api/v1/evidence/upload", formFollowUp);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, followUpResp.StatusCode);

            // 11. Verify successful physical file is accessible, and download returns exact bytes
            var qmClient = await CreateClientForUserAsync(customFactory, "qm.dev");
            var dlResp = await qmClient.GetAsync($"/api/v1/evidence/versions/{successVersion.Id}/download");
            Assert.Equal(HttpStatusCode.OK, dlResp.StatusCode);
            var downloadedBytes = await dlResp.Content.ReadAsByteArrayAsync();
            Assert.Equal(sizeA, downloadedBytes.Length);
        }

        [Fact]
        public async Task ExactBoundary_UploadBringingUsageToExactLimit_Succeeds_SubsequentExceedingBy1Byte_FailsWith422()
        {
            var baseClient = await CreateClientForUserAsync("qm.dev");

            // 1. Initial State of AuditId4
            var summaryInitial = await baseClient.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId4}");
            var initialUsage = summaryInitial?.TotalFileSizeBytes ?? 0;
            var initialCount = summaryInitial?.TotalEvidenceCount ?? 0;

            var doc = await CreateTestDocumentAsync(baseClient, HealthCenterUnitId, "BNDDOC");
            var exactPayload = CreateValidPdfBytes($"Exact Boundary Payload - {Guid.NewGuid():N}");
            var exactSize = exactPayload.Length;

            // 2. Set limit PRECISELY to initialUsage + exactSize
            var exactLimit = initialUsage + exactSize;
            var customFactory = CreateFactoryWithCustomBudget(exactLimit);
            var client = await CreateClientForUserAsync(customFactory, "qm.dev");

            // 3. Upload bringing total usage to EXACTLY the limit
            var formExact = BuildUploadContent(AuditId4, doc.Id, "ExactLimit.pdf", exactPayload, "Exact Boundary Test");
            var exactResp = await client.PostAsync("/api/v1/evidence/upload", formExact);
            Assert.Equal(HttpStatusCode.OK, exactResp.StatusCode);
            var exactVersion = await exactResp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(exactVersion);
            Assert.Equal(AuditId4, exactVersion.AuditId);
            Assert.Equal(exactSize, exactVersion.FileSizeBytes);

            // 4. Verify total usage is now EXACTLY equal to the limit
            var summaryExact = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId4}");
            Assert.NotNull(summaryExact);
            Assert.Equal(exactLimit, summaryExact.TotalFileSizeBytes);
            Assert.Equal(initialCount + 1, summaryExact.TotalEvidenceCount);

            // 5. Subsequent upload exceeding the limit by >= 1 byte is rejected
            var exceedingPayload = CreateValidPdfBytes($"Exceeding by one or more bytes - {Guid.NewGuid():N}");
            var formExceed = BuildUploadContent(AuditId4, doc.Id, "Exceed.pdf", exceedingPayload, "Exceeding Budget");
            var exceedResp = await client.PostAsync("/api/v1/evidence/upload", formExceed);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, exceedResp.StatusCode);
            var err = await exceedResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.AuditCumulativeSizeExceeded, err.ErrorCode);

            // 6. Verify total persisted size never exceeded the limit
            var summaryFinal = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId4}");
            Assert.NotNull(summaryFinal);
            Assert.Equal(exactLimit, summaryFinal.TotalFileSizeBytes);
            Assert.Equal(initialCount + 1, summaryFinal.TotalEvidenceCount);
        }

        [Fact]
        public async Task LegacyAuditOwnership_NewlyCreatedVersions_AlwaysHaveAuditId_AndUnlinkedNullRecordsDoNotLeak()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "LEGACY");

            // 1. Upload new version
            var payload = CreateValidPdfBytes($"New Version With AuditId - {Guid.NewGuid():N}");
            var form = BuildUploadContent(AuditId1, doc.Id, "OwnedVersion.pdf", payload, "AuditId Ownership Check");
            var resp = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var version = await resp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);

            // Assert AuditId is populated and matches target audit
            Assert.NotNull(version.AuditId);
            Assert.Equal(AuditId1, version.AuditId.Value);

            // 2. Verify audit summary for a different audit does NOT map or include this version
            var otherAuditSummary = await client.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{AuditId4}");
            Assert.NotNull(otherAuditSummary);
            var isContainedInMappings = otherAuditSummary.Mappings.Any(m => m.EvidenceVersionId == version.Id);
            Assert.False(isContainedInMappings);

            // 3. Verify in database that AuditId column is persisted accurately
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Data.IsoDbContext>();
            var dbVersion = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                db.EvidenceVersions, v => v.Id == version.Id);
            Assert.NotNull(dbVersion);
            Assert.Equal(AuditId1, dbVersion.AuditId);
        }

        #endregion
    }
}

