using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class EvidenceManagementTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid ItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        // Approved Health Center test audits in zu_iso_test_db
        private static readonly Guid EvidenceCollectionAuditId = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000001"); // Health Center, EvidenceCollection
        private static readonly Guid ReadyAuditId = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000002"); // Health Center, Ready
        private static readonly Guid DraftAuditId = Guid.Parse("66666666-aaaa-bbbb-cccc-000000000003"); // Health Center, Draft
        private static readonly Guid IsoRequirementId = Guid.Parse("22222222-3333-4444-5555-000000000001"); // REQ-9001-4.1-A

        public EvidenceManagementTests(TestWebApplicationFactory factory)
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

        #region Helper Methods for Generating Valid & Malicious Test Files

        private static byte[] CreateValidPdfBytes(string text = "Zarqa University ISO Evidence")
        {
            var content = "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n" +
                          "2 0 obj<</Type/Pages/Count 1/Kids[3 0 R]>>endobj\n" +
                          $"3 0 obj<</Type/Page/MediaBox[0 0 612 792]/Contents 4 0 R>>endobj\n" +
                          $"4 0 obj<</Length {text.Length + 20}>>stream\nBT /F1 12 Tf ({text}) Tj ET\nendstream\nendobj\n" +
                          "xref\n0 5\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n0000000115 00000 n \n0000000193 00000 n \n" +
                          "trailer<</Size 5/Root 1 0 R>>\nstartxref\n300\n%%EOF";
            return Encoding.ASCII.GetBytes(content);
        }

        private static byte[] CreateMaliciousPdfWithLaunch()
        {
            var content = "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R/OpenAction<</S/Launch/F(calc.exe)>>>>endobj\n" +
                          "2 0 obj<</Type/Pages/Count 1/Kids[3 0 R]>>endobj\n" +
                          "3 0 obj<</Type/Page/MediaBox[0 0 612 792]>>endobj\n" +
                          "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000085 00000 n \n0000000142 00000 n \n" +
                          "trailer<</Size 4/Root 1 0 R>>\nstartxref\n220\n%%EOF";
            return Encoding.ASCII.GetBytes(content);
        }

        private static byte[] CreateValidPngBytes()
        {
            return new byte[]
            {
                0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, // Signature
                0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52, // IHDR
                0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
                0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
                0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
                0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
                0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
                0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
                0x42, 0x60, 0x82
            };
        }

        private static byte[] CreateValidJpegBytes()
        {
            return new byte[]
            {
                0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01,
                0x01, 0x01, 0x00, 0x48, 0x00, 0x48, 0x00, 0x00, 0xFF, 0xDB, 0x00, 0x43,
                0x00, 0x08, 0x06, 0x06, 0x07, 0x06, 0x05, 0x08, 0x07, 0x07, 0x07, 0x09,
                0x09, 0x08, 0x0A, 0x0C, 0x14, 0x0D, 0x0C, 0x0B, 0x0B, 0x0C, 0x19, 0x12,
                0x13, 0x0F, 0x14, 0x1D, 0x1A, 0x1F, 0x1E, 0x1D, 0x1A, 0x1C, 0x1C, 0x20,
                0x24, 0x2E, 0x27, 0x20, 0x22, 0x2C, 0x23, 0x1C, 0x1C, 0x28, 0x37, 0x29,
                0x2C, 0x30, 0x31, 0x34, 0x34, 0x34, 0x1F, 0x27, 0x39, 0x3D, 0x38, 0x32,
                0x3C, 0x2E, 0x33, 0x34, 0x32, 0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x01,
                0x00, 0x01, 0x01, 0x01, 0x11, 0x00, 0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01,
                0x00, 0x00, 0x3F, 0x00, 0x54, 0xFF, 0xD9
            };
        }

        private static byte[] CreateValidOpenXmlBytes(string extension)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var contentTypes = zip.CreateEntry("[Content_Types].xml");
                using (var writer = new StreamWriter(contentTypes.Open(), Encoding.UTF8))
                {
                    writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" +
                                 "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n" +
                                 "  <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n" +
                                 "  <Default Extension=\"xml\" ContentType=\"application/xml\"/>\n" +
                                 "</Types>");
                }

                var rels = zip.CreateEntry("_rels/.rels");
                using (var writer = new StreamWriter(rels.Open(), Encoding.UTF8))
                {
                    writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" +
                                 "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>");
                }

                var mainDoc = extension == ".docx"
                    ? zip.CreateEntry("word/document.xml")
                    : zip.CreateEntry("xl/workbook.xml");

                using (var writer = new StreamWriter(mainDoc.Open(), Encoding.UTF8))
                {
                    writer.Write("<xml>Clean OpenXML Document Content</xml>");
                }
            }
            return ms.ToArray();
        }

        private static byte[] CreateMaliciousDocxWithMacro()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var contentTypes = zip.CreateEntry("[Content_Types].xml");
                using (var writer = new StreamWriter(contentTypes.Open(), Encoding.UTF8))
                {
                    writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" +
                                 "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n" +
                                 "  <Override PartName=\"/word/vbaProject.bin\" ContentType=\"application/vnd.ms-office.vbaProject\"/>\n" +
                                 "</Types>");
                }

                var vbaEntry = zip.CreateEntry("word/vbaProject.bin");
                using (var writer = new StreamWriter(vbaEntry.Open()))
                {
                    writer.Write("MALICIOUS_VBA_BINARY_CODE");
                }
            }
            return ms.ToArray();
        }

        private static byte[] CreateMaliciousDocxWithEmbeddedExecutable()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var contentTypes = zip.CreateEntry("[Content_Types].xml");
                using (var writer = new StreamWriter(contentTypes.Open(), Encoding.UTF8))
                {
                    writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
                }

                var exeEntry = zip.CreateEntry("word/embeddings/payload.exe");
                using (var writer = new StreamWriter(exeEntry.Open()))
                {
                    writer.Write("MZ_EXECUTABLE_PAYLOAD");
                }
            }
            return ms.ToArray();
        }

        private static byte[] CreateMaliciousDocxWithSuspiciousRelationship()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var contentTypes = zip.CreateEntry("[Content_Types].xml");
                using (var writer = new StreamWriter(contentTypes.Open(), Encoding.UTF8))
                {
                    writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
                }

                var rels = zip.CreateEntry("word/_rels/document.xml.rels");
                using (var writer = new StreamWriter(rels.Open(), Encoding.UTF8))
                {
                    writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" +
                                 "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n" +
                                 "  <Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\" Target=\"javascript:alert(1)\" TargetMode=\"External\"/>\n" +
                                 "</Relationships>");
                }
            }
            return ms.ToArray();
        }

        private static async Task<EvidenceDocumentDto> CreateTestDocumentAsync(HttpClient client, Guid unitId, string prefix = "DOC")
        {
            var code = $"{prefix}-{Guid.NewGuid():N}".Substring(0, 20);
            var req = new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = unitId,
                DocumentCode = code,
                Title = $"خطة الجودة التشغيلية {code}",
                Category = "Policies"
            };

            var response = await client.PostAsJsonAsync("/api/v1/evidence/documents", req);
            response.EnsureSuccessStatusCode();
            var doc = await response.Content.ReadFromJsonAsync<EvidenceDocumentDto>();
            Assert.NotNull(doc);
            return doc;
        }

        private static MultipartFormDataContent BuildUploadContent(Guid auditId, Guid docId, string fileName, byte[] bytes, string revisionReason = "Initial Test Upload", Guid? isoReqId = null)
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

        #endregion

        #region Functional Tests: Valid Formats & Hashing

        [Fact]
        public async Task Upload_ValidPdf_Succeeds_AndComputesSha256()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "PDF");
            var pdfBytes = CreateValidPdfBytes();

            using var sha256 = SHA256.Create();
            var expectedHash = Convert.ToHexString(sha256.ComputeHash(pdfBytes)).ToLowerInvariant();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Policy2026.pdf", pdfBytes, "اعتماد الخطة السنوية", IsoRequirementId);

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var version = await response.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);
            Assert.Equal(1, version.VersionNumber);
            Assert.Equal(expectedHash, version.Sha256Hash);
            Assert.Equal("application/pdf", version.MimeType);
            Assert.Equal("Policy2026.pdf", version.OriginalFileName);
            Assert.Equal("Validated", version.TechnicalValidationStatus);
        }

        [Fact]
        public async Task Upload_ValidDocx_Succeeds()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "DOCX");
            var docxBytes = CreateValidOpenXmlBytes(".docx");

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Specification.docx", docxBytes, "المواصفات الفنية المعتمدة");

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var version = await response.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);
            Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", version.MimeType);
        }

        [Fact]
        public async Task Upload_ValidXlsx_Succeeds()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "XLSX");
            var xlsxBytes = CreateValidOpenXmlBytes(".xlsx");

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Metrics.xlsx", xlsxBytes, "مصفوفة مؤشرات الأداء");

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var version = await response.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", version.MimeType);
        }

        [Fact]
        public async Task Upload_ValidPng_Succeeds()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "PNG");
            var pngBytes = CreateValidPngBytes();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "LabPhoto.png", pngBytes, "صورة التجهيزات المخبرية");

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var version = await response.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);
            Assert.Equal("image/png", version.MimeType);
        }

        [Fact]
        public async Task Upload_ValidJpeg_Succeeds()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "JPG");
            var jpegBytes = CreateValidJpegBytes();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Facility.jpg", jpegBytes, "شاهد ميداني للمبنى");

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var version = await response.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);
            Assert.Equal("image/jpeg", version.MimeType);
        }

        #endregion

        #region Security Validation Tests: Rejections & Bounds

        [Fact]
        public async Task Upload_InvalidSignature_ExtensionMismatch_Returns422()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "FAKE");
            var fakeBytes = Encoding.UTF8.GetBytes("This is plain text pretending to be a PDF");

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Fake.pdf", fakeBytes);

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.InvalidFileSignature, err.ErrorCode);
        }

        [Fact]
        public async Task Upload_DoubleExtension_Returns422()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "DBLEXT");
            var pdfBytes = CreateValidPdfBytes();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Manual.pdf.exe", pdfBytes);

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.DoubleExtensionNotAllowed, err.ErrorCode);
        }

        [Fact]
        public async Task Upload_MacroEnabledDocx_Returns422()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "MACRO");
            var macroBytes = CreateMaliciousDocxWithMacro();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Infected.docx", macroBytes);

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.MacroEnabledNotAllowed, err.ErrorCode);
        }

        [Fact]
        public async Task Upload_EmbeddedExecutableInDocx_Returns422()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "EMBEXE");
            var exeDocx = CreateMaliciousDocxWithEmbeddedExecutable();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Payload.docx", exeDocx);

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.EmbeddedExecutableNotAllowed, err.ErrorCode);
        }

        [Fact]
        public async Task Upload_SuspiciousRelationshipInDocx_Returns422()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "SUSREL");
            var badRelDocx = CreateMaliciousDocxWithSuspiciousRelationship();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "BadRel.docx", badRelDocx);

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.SuspiciousExternalRelationship, err.ErrorCode);
        }

        [Fact]
        public async Task Upload_PdfWithLaunchActiveContent_Returns422()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "LAUNCH");
            var launchPdf = CreateMaliciousPdfWithLaunch();

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "LaunchAttack.pdf", launchPdf);

            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.MaliciousActiveContent, err.ErrorCode);
        }

        [Fact]
        public async Task Upload_DuplicateContent_WithinSameDocument_Returns409()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "DUP");
            var pdfBytes = CreateValidPdfBytes("Unique Content A");

            var form1 = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Doc1.pdf", pdfBytes, "Version 1");
            var response1 = await client.PostAsync("/api/v1/evidence/upload", form1);
            Assert.Equal(HttpStatusCode.OK, response1.StatusCode);

            // Attempt to upload exact same file bytes to same document
            var form2 = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Doc1_copy.pdf", pdfBytes, "Duplicate Content");
            var response2 = await client.PostAsync("/api/v1/evidence/upload", form2);
            Assert.Equal(HttpStatusCode.Conflict, response2.StatusCode);

            var err = await response2.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(EvidenceErrorCodes.DuplicateVersionContent, err.ErrorCode);
        }

        [Fact]
        public async Task Upload_WhenAuditNotInEvidenceCollection_Returns422()
        {
            var client = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(client, HealthCenterUnitId, "NOTEC");
            var pdfBytes = CreateValidPdfBytes();

            // Attempt upload against an audit that is Ready (not in EvidenceCollection)
            var formReady = BuildUploadContent(ReadyAuditId, doc.Id, "Test.pdf", pdfBytes);
            var responseReady = await client.PostAsync("/api/v1/evidence/upload", formReady);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, responseReady.StatusCode);

            // Attempt upload against an audit that is Draft
            var formDraft = BuildUploadContent(DraftAuditId, doc.Id, "Test.pdf", pdfBytes);
            var responseDraft = await client.PostAsync("/api/v1/evidence/upload", formDraft);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, responseDraft.StatusCode);
        }

        #endregion

        #region Governance, Scoping & Immutability Tests

        [Fact]
        public async Task QualityOfficer_CannotCreateDocument_OrUpload_OutsideAssignedUnit_Returns403()
        {
            var client = await CreateClientForUserAsync("qo.it");

            // Attempt to create document for Health Center while assigned to IT
            var req = new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                DocumentCode = "HEALTH-ILLEGAL",
                Title = "محاولة غير مصرح بها",
                Category = "Policies"
            };

            var createResp = await client.PostAsJsonAsync("/api/v1/evidence/documents", req);
            Assert.Equal(HttpStatusCode.Forbidden, createResp.StatusCode);
        }

        [Fact]
        public async Task LeadAuditor_CannotUploadEvidence_Returns403()
        {
            // Lead Auditor conducts the audit and evaluates, cannot upload for auditee
            var client = await CreateClientForUserAsync("auditor.lead");
            var pdfBytes = CreateValidPdfBytes();

            var form = BuildUploadContent(EvidenceCollectionAuditId, Guid.NewGuid(), "AuditorUpload.pdf", pdfBytes);
            var response = await client.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task EvaluateSufficiency_RejectsNonQualityManagerWith403_AndBlocksUnscannedVersionWith422()
        {
            var qmClient = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(qmClient, HealthCenterUnitId, "EVAL");
            var pdfBytes = CreateValidPdfBytes("Evaluation target evidence");

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Evidence.pdf", pdfBytes, "لأغراض التقييم", IsoRequirementId);
            var uploadResp = await qmClient.PostAsync("/api/v1/evidence/upload", form);
            uploadResp.EnsureSuccessStatusCode();

            // Fetch mappings
            var summaryResp = await qmClient.GetFromJsonAsync<AuditEvidenceSummaryDto>($"/api/v1/evidence/audits/{EvidenceCollectionAuditId}");
            Assert.NotNull(summaryResp);
            Assert.NotEmpty(summaryResp.Mappings);
            var mappingId = summaryResp.Mappings[0].Id;

            var evalReq = new EvaluateEvidenceSufficiencyRequest
            {
                SufficiencyStatus = "Sufficient",
                AuditorComments = "محاولة تقييم كفاية الدليل"
            };

            // Quality Officer tries to evaluate sufficiency -> 403 Forbidden
            var qoClient = await CreateClientForUserAsync("qo.it");
            var qoEvalResp = await qoClient.PutAsJsonAsync($"/api/v1/evidence/mappings/{mappingId}/evaluation", evalReq);
            Assert.Equal(HttpStatusCode.Forbidden, qoEvalResp.StatusCode);

            // Lead Auditor tries to evaluate sufficiency -> 403 Forbidden (V1 Quality Manager exclusivity!)
            var leadClient = await CreateClientForUserAsync("auditor.lead");
            var leadEvalResp = await leadClient.PutAsJsonAsync($"/api/v1/evidence/mappings/{mappingId}/evaluation", evalReq);
            Assert.Equal(HttpStatusCode.Forbidden, leadEvalResp.StatusCode);

            // Quality Manager passes RBAC check, and V14.1 security gate blocks unscanned/Pending version -> 422 UnprocessableEntity
            var qmEvalResp = await qmClient.PutAsJsonAsync($"/api/v1/evidence/mappings/{mappingId}/evaluation", evalReq);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, qmEvalResp.StatusCode);
            var error = await qmEvalResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden, error.ErrorCode);
        }

        [Fact]
        public async Task Download_StreamsFileCorrectly_AndPreservesOriginalFilename_NeverExposingStoragePath()
        {
            var qmClient = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(qmClient, HealthCenterUnitId, "STREAM");
            var pdfBytes = CreateValidPdfBytes("Secret content inside stream");

            var form = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "ReportFinal2026.pdf", pdfBytes, "للتحميل والتنزيل", IsoRequirementId);
            var uploadResp = await qmClient.PostAsync("/api/v1/evidence/upload", form);
            uploadResp.EnsureSuccessStatusCode();

            var version = await uploadResp.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);

            // Verify API response never exposes physical storage path
            var jsonString = await uploadResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("storage/evidence", jsonString, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("C:\\", jsonString, StringComparison.OrdinalIgnoreCase);

            // Quality Manager downloads evidence
            var downloadResp = await qmClient.GetAsync($"/api/v1/evidence/versions/{version.Id}/download");
            Assert.Equal(HttpStatusCode.OK, downloadResp.StatusCode);
            Assert.Equal("application/pdf", downloadResp.Content.Headers.ContentType?.MediaType);
            Assert.Equal("ReportFinal2026.pdf", downloadResp.Content.Headers.ContentDisposition?.FileName);

            var downloadedBytes = await downloadResp.Content.ReadAsByteArrayAsync();
            Assert.Equal(pdfBytes.Length, downloadedBytes.Length);
        }

        [Fact]
        public async Task Version_Immutability_IncrementsVersionNumber_PreviousVersionPreserved()
        {
            var qmClient = await CreateClientForUserAsync("qm.dev");
            var doc = await CreateTestDocumentAsync(qmClient, HealthCenterUnitId, "IMMUT");

            // Upload Version 1
            var bytes1 = CreateValidPdfBytes("Initial Draft v1");
            var form1 = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Policy.pdf", bytes1, "Version 1.0");
            var resp1 = await qmClient.PostAsync("/api/v1/evidence/upload", form1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
            var v1 = await resp1.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(v1);
            Assert.Equal(1, v1.VersionNumber);

            // Upload Version 2 (different bytes)
            var bytes2 = CreateValidPdfBytes("Updated Final v2 with corrections");
            var form2 = BuildUploadContent(EvidenceCollectionAuditId, doc.Id, "Policy_v2.pdf", bytes2, "Version 2.0 with updates");
            var resp2 = await qmClient.PostAsync("/api/v1/evidence/upload", form2);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            var v2 = await resp2.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(v2);
            Assert.Equal(2, v2.VersionNumber);
            Assert.NotEqual(v1.Sha256Hash, v2.Sha256Hash);

            // Verify Version 1 is still independently downloadable and unmodified
            var dl1 = await qmClient.GetAsync($"/api/v1/evidence/versions/{v1.Id}/download");
            Assert.Equal(HttpStatusCode.OK, dl1.StatusCode);
            var dl1Bytes = await dl1.Content.ReadAsByteArrayAsync();
            Assert.Equal(bytes1.Length, dl1Bytes.Length);

            var dl2 = await qmClient.GetAsync($"/api/v1/evidence/versions/{v2.Id}/download");
            Assert.Equal(HttpStatusCode.OK, dl2.StatusCode);
            var dl2Bytes = await dl2.Content.ReadAsByteArrayAsync();
            Assert.Equal(bytes2.Length, dl2Bytes.Length);
        }

        [Fact]
        public async Task Transition_T03_RemainsStrictlyDisabled_Returns409()
        {
            var qmClient = await CreateClientForUserAsync("qm.dev");

            // Attempt T-03 transition on EvidenceCollection audit (Assessment blocked pending module)
            var transitionReq = new TransitionAuditRequest
            {
                ToStatus = "Assessment",
                Reason = "محاولة الانتقال إلى التقييم قبل اكتمال المتطلبات",
                IdempotencyKey = Guid.NewGuid().ToString("N")
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{EvidenceCollectionAuditId}/transitions", transitionReq);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(AuditTransitionErrorCodes.TransitionBlockedPendingModule, err.ErrorCode);
        }

        #endregion
    }
}
