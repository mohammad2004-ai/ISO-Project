using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class PhysicalEvidenceAiIngestionTests : IDisposable
    {
        private readonly string _tempRoot;

        public PhysicalEvidenceAiIngestionTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), $"zu_iso_rem07_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, recursive: true);
                }
            }
            catch
            {
            }
        }

        private sealed class LoopbackStubServer : IAsyncDisposable
        {
            private readonly HttpListener _listener;
            private readonly CancellationTokenSource _cts = new();
            private readonly Task _loopTask;
            private readonly Func<HttpListenerContext, Task> _handler;

            public string BaseUrl { get; }

            public LoopbackStubServer(Func<HttpListenerContext, Task> handler)
            {
                _handler = handler;
                using var tcp = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
                tcp.Start();
                var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
                tcp.Stop();
                BaseUrl = $"http://127.0.0.1:{port}";
                _listener = new HttpListener();
                _listener.Prefixes.Add(BaseUrl + "/");
                _listener.Start();
                _loopTask = Task.Run(ListenAsync);
            }

            private async Task ListenAsync()
            {
                while (!_cts.IsCancellationRequested)
                {
                    HttpListenerContext? ctx = null;
                    try
                    {
                        ctx = await _listener.GetContextAsync();
                    }
                    catch
                    {
                        break;
                    }

                    try
                    {
                        await _handler(ctx);
                    }
                    catch
                    {
                        try
                        {
                            ctx.Response.StatusCode = 500;
                            ctx.Response.Close();
                        }
                        catch
                        {
                        }
                    }
                }
            }

            public static async Task WriteJsonAsync(HttpListenerContext ctx, int statusCode, string json, string? corrId = null)
            {
                ctx.Response.StatusCode = statusCode;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                if (!string.IsNullOrWhiteSpace(corrId))
                {
                    ctx.Response.Headers["X-Correlation-ID"] = corrId;
                }
                var bytes = Encoding.UTF8.GetBytes(json);
                ctx.Response.ContentLength64 = bytes.Length;
                await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                ctx.Response.Close();
            }

            public async ValueTask DisposeAsync()
            {
                _cts.Cancel();
                try { _listener.Stop(); } catch { }
                try { _listener.Close(); } catch { }
                try { await Task.WhenAny(_loopTask, Task.Delay(1500)); } catch { }
                _cts.Dispose();
            }
        }

        private sealed class CancellingReadStream : Stream
        {
            private readonly byte[] _inner;
            private readonly CancellationTokenSource _ctsToCancel;
            private int _pos;

            public CancellingReadStream(byte[] inner, CancellationTokenSource ctsToCancel)
            {
                _inner = inner;
                _ctsToCancel = ctsToCancel;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => _inner.Length;
            public override long Position { get => _pos; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (_pos == 0)
                {
                    var firstChunk = Math.Min(16, Math.Min(buffer.Length, _inner.Length));
                    _inner.AsMemory(0, firstChunk).CopyTo(buffer);
                    _pos += firstChunk;
                    _ctsToCancel.Cancel();
                    await Task.Yield();
                    return firstChunk;
                }

                cancellationToken.ThrowIfCancellationRequested();
                return 0;
            }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
                => await ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
        }

        private sealed class CancellingStorageProvider : IEvidenceStorageProvider
        {
            private readonly LocalFileSystemStorageProvider _inner;
            private readonly CancellationTokenSource _ctsToCancel;

            public CancellingStorageProvider(LocalFileSystemStorageProvider inner, CancellationTokenSource ctsToCancel)
            {
                _inner = inner;
                _ctsToCancel = ctsToCancel;
            }

            public Task<string> SaveAsync(Stream stream, string relativePath, CancellationToken cancellationToken = default)
                => _inner.SaveAsync(stream, relativePath, cancellationToken);

            public Task<bool> ExistsAsync(string relativePath, CancellationToken cancellationToken = default)
                => _inner.ExistsAsync(relativePath, cancellationToken);

            public async Task<Stream> OpenReadAsync(string relativePath, CancellationToken cancellationToken = default)
            {
                using var realStream = await _inner.OpenReadAsync(relativePath, cancellationToken);
                using var ms = new MemoryStream();
                await realStream.CopyToAsync(ms, cancellationToken);
                return new CancellingReadStream(ms.ToArray(), _ctsToCancel);
            }

            public Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default)
                => _inner.DeleteAsync(relativePath, cancellationToken);

            public string GetPhysicalPath(string relativePath)
                => _inner.GetPhysicalPath(relativePath);
        }

        private (
            InMemoryIsoDbContext Db,
            AuditService AuditSvc,
            PolicyService PolicySvc,
            EvidenceService EvidenceSvc,
            LocalFileSystemStorageProvider Storage) BuildServices()
        {
            var db = new InMemoryIsoDbContext();
            var evSettings = Options.Create(new EvidenceSettings
            {
                EvidenceRootPath = _tempRoot,
                MaxFileSizeBytes = 20 * 1024 * 1024,
                MaxAuditCumulativeSizeBytes = 50 * 1024 * 1024
            });
            var storage = new LocalFileSystemStorageProvider(evSettings, NullLogger<LocalFileSystemStorageProvider>.Instance);
            var validator = new FileValidator(evSettings, NullLogger<FileValidator>.Instance);
            var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
            var auditSvc = new AuditService(db, compliance);
            var policySvc = new PolicyService(db, storage, validator, NullLogger<PolicyService>.Instance);
            var evidenceSvc = new EvidenceService(
                db,
                storage,
                validator,
                authService: null!,
                evSettings,
                NullLogger<EvidenceService>.Instance,
                scanGateway: null);
            return (db, auditSvc, policySvc, evidenceSvc, storage);
        }

        private AiAdvisoryService BuildAiService(
            InMemoryIsoDbContext db,
            IEvidenceStorageProvider storage,
            PolicyService policySvc,
            AiServiceSettings settings)
        {
            var handler = new SocketsHttpHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(Math.Max(1, settings.ConnectTimeoutSeconds)),
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            };
            var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            if (AiAnalysisClient.TryValidateLoopbackBaseUri(settings.BaseUrl, out var validUri, out _))
            {
                http.BaseAddress = validUri;
            }
            var client = new AiAnalysisClient(http, Options.Create(settings), NullLogger<AiAnalysisClient>.Instance);
            return new AiAdvisoryService(
                db,
                client,
                storage,
                policySvc,
                Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }),
                Options.Create(settings),
                NullLogger<AiAdvisoryService>.Instance);
        }

        private static async Task<(AuditDetailDto Audit, Guid QmId, Guid UnitId, Guid Req1, Guid Req2)> SetupAuditInEvidenceCollectionAsync(
            InMemoryIsoDbContext db,
            AuditService auditSvc)
        {
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out var r2, out var r3);
            await auditSvc.RatifyStandardCatalogAsync(stdId, new RatifyStandardCatalogRequest { RatificationDecreeRef = "DEC-REM07" }, qmId);

            var created = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            await auditSvc.UpsertAuditScopeClassificationsAsync(created.Id, new UpsertAuditScopeRequest
            {
                Classifications = new()
                {
                    new() { IsoRequirementId = r1, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r2, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r3, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "Excluded for test isolation." }
                }
            }, qmId);

            await auditSvc.RatifyAuditScopeAsync(created.Id, new RatifyAuditScopeRequest { RatificationNotes = "Locked scope for REM07" }, qmId);
            var evColl = await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "Start upload collection",
                IdempotencyKey = "K-EV-" + created.Id
            }, qmId);

            return (evColl.Audit, qmId, unitId, r1, r2);
        }

        private static async Task<(EvidenceDocumentDto Doc, EvidenceVersionDto Ver)> UploadAndActivateVersionAsync(
            InMemoryIsoDbContext db,
            EvidenceService evidenceSvc,
            Guid unitId,
            Guid auditId,
            Guid reqId,
            Guid qmId,
            string docCode,
            string uploadFileName,
            string contentType,
            byte[] bytes)
        {
            var doc = await evidenceSvc.CreateDocumentAsync(new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = unitId,
                DocumentCode = docCode,
                Title = $"Doc {docCode}",
                Category = "QualityRecord"
            }, qmId, isQualityManager: true);

            using var stream = new MemoryStream(bytes);
            var formFile = new FormFile(stream, 0, bytes.Length, "file", uploadFileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = contentType
            };

            var verDto = await evidenceSvc.UploadVersionAsync(new UploadEvidenceVersionRequest
            {
                AuditId = auditId,
                EvidenceDocumentId = doc.Id,
                IsoRequirementId = reqId,
                RevisionReason = $"REM07 synthetic upload {docCode}"
            }, formFile, qmId, isQualityManager: true, isQualityOfficer: false);

            var verEntity = db.Store.EvidenceVersions.Single(v => v.Id == verDto.Id);
            verEntity.FileSecurityScanStatus = FileSecurityScanStatuses.Passed;
            verEntity.ScannedFileSha256 = verEntity.Sha256Hash;
            verEntity.ScannerIdentity = "zu-clamav-daemon";
            verEntity.ScannerName = "ClamAV";
            verEntity.ScannerEngineVersion = "1.4.2";
            verEntity.SecurityScannedAtUtc = DateTime.UtcNow;

            foreach (var mapping in db.Store.EvidenceRequirementMappings.Where(m => m.EvidenceVersionId == verEntity.Id))
            {
                mapping.IsActive = true;
                mapping.MappingOperationalStatus = MappingOperationalStatuses.Active;
                mapping.StatusReason = null;
            }

            db.Store.FixupNavigations();
            return (doc, verDto);
        }

        private static byte[] BuildSearchableMinimalPdf(string asciiBodyText)
        {
            var safeText = asciiBodyText.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
            var contentStream = $"BT /F1 12 Tf 72 720 Td ({safeText}) Tj ET";
            var sb = new StringBuilder();
            sb.Append("%PDF-1.4\n");
            var offsets = new List<int> { 0 };
            void AddObject(string objBody)
            {
                offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
                sb.Append(objBody);
            }
            AddObject("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            AddObject("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
            AddObject("3 0 obj\n<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 4 0 R >> >> /MediaBox [0 0 612 792] /Contents 5 0 R >>\nendobj\n");
            AddObject("4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n");
            AddObject($"5 0 obj\n<< /Length {Encoding.ASCII.GetByteCount(contentStream)} >>\nstream\n{contentStream}\nendstream\nendobj\n");
            var xrefOffset = Encoding.ASCII.GetByteCount(sb.ToString());
            sb.Append($"xref\n0 {offsets.Count}\n");
            sb.Append("0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++)
                sb.Append($"{offsets[i]:D10} 00000 n \n");
            sb.Append($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
            return Encoding.ASCII.GetBytes(sb.ToString());
        }

        private static byte[] BuildMinimalDocx(string paragraphText, string? tableCellText = null)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                void WriteEntry(string name, string xml)
                {
                    var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                    using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                    writer.Write(xml);
                }

                WriteEntry(
                    "[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
                    "</Types>");

                WriteEntry(
                    "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
                    "</Relationships>");

                var pEsc = System.Security.SecurityElement.Escape(paragraphText) ?? string.Empty;
                var tableXml = string.Empty;
                if (!string.IsNullOrWhiteSpace(tableCellText))
                {
                    var cellEsc = System.Security.SecurityElement.Escape(tableCellText) ?? string.Empty;
                    tableXml =
                        "<w:tbl>" +
                        "<w:tr><w:tc><w:p><w:r><w:t>Item</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Description</w:t></w:r></w:p></w:tc></w:tr>" +
                        $"<w:tr><w:tc><w:p><w:r><w:t>REQ-1</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>{cellEsc}</w:t></w:r></w:p></w:tc></w:tr>" +
                        "</w:tbl>";
                }

                WriteEntry(
                    "word/document.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                    $"<w:body><w:p><w:r><w:t>{pEsc}</w:t></w:r></w:p>{tableXml}</w:body>" +
                    "</w:document>");
            }
            return ms.ToArray();
        }

        private static byte[] BuildMinimalValidXlsx()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                void WriteEntry(string name, string xml)
                {
                    var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                    using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                    writer.Write(xml);
                }
                WriteEntry(
                    "[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                    "</Types>");
                WriteEntry(
                    "xl/workbook.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"/>");
            }
            return ms.ToArray();
        }

        private static byte[] BuildValidPngBytes() => new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
            0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
            0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
            0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
            0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
            0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
            0x42, 0x60, 0x82
        };

        private static string CreateEmptyDegradedAnalyzeJson(string sessionId, string corrId, Guid reqId)
            => JsonSerializer.Serialize(new
            {
                session_id = sessionId,
                correlation_id = corrId,
                entity_code = "HEALTH_CENTER",
                standard_code = "ISO21001:2025",
                advisory_only = true,
                degraded_mode = true,
                used_llm_inference = false,
                execution_status = "DEGRADED_NO_LLM",
                used_model_names = new[] { "RULE_GUARD_NO_LLM" },
                summary_by_category = new Dictionary<string, int> { ["REQUIRES_HUMAN_REVIEW"] = 1 },
                findings_count = 1,
                traces_count = 1,
                agent_errors_count = 0,
                agent_errors = Array.Empty<string>(),
                evaluated_evidence_version_ids = Array.Empty<string>(),
                extraction_warnings = Array.Empty<string>(),
                traces = new[]
                {
                    new
                    {
                        trace_id = "TR-STUB",
                        criterion_id = "REQ-01",
                        agent_role = "COMPLIANCE_GAP",
                        status = "DEGRADED_NO_LLM",
                        model_name = "RULE_GUARD_NO_LLM",
                        execution_time_ms = 1.0,
                        input_summary = "stub",
                        output_summary = "stub"
                    }
                },
                findings = new[]
                {
                    new
                    {
                        criterion_id = "REQ-01",
                        iso_requirement_id = reqId.ToString("D"),
                        item_code = "REQ-01",
                        criteria_text = "ضبط العدوى",
                        clause_reference = "ISO - 8.5.1",
                        conclusion_category = "REQUIRES_HUMAN_REVIEW",
                        summary_ar = "يتطلب مراجعة.",
                        advisory_only = true,
                        verification_details = new
                        {
                            candidate_similarity_score = 0.0,
                            adequacy_status = "PARTIAL",
                            verification_notes = "stub",
                            matched_locators = Array.Empty<object>()
                        }
                    }
                }
            });

        [Fact]
        public async Task UploadedPdfStoredAsBin_TransmitsValidatedBase64WithOriginalPdfFilenameAndVerifiedSha256()
        {
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var pdfBytes = BuildSearchableMinimalPdf("Physical PDF stored in .bin container 2026");
            var expectedSha = Convert.ToHexString(SHA256.HashData(pdfBytes)).ToLowerInvariant();

            // Client intentionally supplies spoofed multipart ContentType ("application/octet-stream") — server must ignore it and use validated metadata.
            var (_, ver) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId,
                "EV-BIN-PDF", "hc-evidence-proof.pdf", "application/octet-stream", pdfBytes);

            var storedEntity = db.Store.EvidenceVersions.Single(v => v.Id == ver.Id);
            Assert.EndsWith(".bin", storedEntity.StoragePath, StringComparison.OrdinalIgnoreCase);

            string? capturedJson = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR";
                if (ctx.Request.Url!.AbsolutePath == "/health")
                {
                    await LoopbackStubServer.WriteJsonAsync(ctx, 200, "{\"status\":\"healthy\",\"air_gapped\":true}", corr);
                    return;
                }
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedJson = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedJson);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });

            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                TimeoutSeconds = 15
            });

            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.Empty(bundle.ExtractionWarnings);
            Assert.Contains(bundle.EvaluatedEvidenceVersions, v =>
                v.EvidenceVersionId == ver.Id &&
                v.OriginalFileName == "hc-evidence-proof.pdf" &&
                v.TransmissionMode == "Base64File" &&
                v.Sha256Hash == expectedSha);

            using var sentDoc = JsonDocument.Parse(capturedJson!);
            var sentEv = sentDoc.RootElement.GetProperty("evidences").EnumerateArray()
                .Single(e => e.GetProperty("evidence_version_id").GetString() == ver.Id.ToString("D"));
            Assert.Equal("hc-evidence-proof.pdf", sentEv.GetProperty("original_filename").GetString());
            Assert.Equal("application/pdf", sentEv.GetProperty("mime_type").GetString());
            Assert.Equal(expectedSha, sentEv.GetProperty("sha256_hash").GetString());
            Assert.Equal("Base64File", sentEv.GetProperty("metadata").GetProperty("transmission_mode").GetString());
            var decoded = Convert.FromBase64String(sentEv.GetProperty("content_base64").GetString()!);
            Assert.Equal(pdfBytes, decoded);
            Assert.Equal(pdfBytes, await File.ReadAllBytesAsync(storage.GetPhysicalPath(storedEntity.StoragePath)));
        }

        [Fact]
        public async Task UploadedDocxStoredAsBin_TransmitsValidatedBase64WithOriginalDocxFilename()
        {
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var docxBytes = BuildMinimalDocx("Physical DOCX stored as .bin", "Table proof 2026");
            var expectedSha = Convert.ToHexString(SHA256.HashData(docxBytes)).ToLowerInvariant();

            var (_, ver) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId,
                "EV-BIN-DOCX", "hc-table-proof.docx", "application/octet-stream", docxBytes);

            var storedEntity = db.Store.EvidenceVersions.Single(v => v.Id == ver.Id);
            Assert.EndsWith(".bin", storedEntity.StoragePath, StringComparison.OrdinalIgnoreCase);

            string? capturedJson = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR";
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedJson = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedJson);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });

            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                TimeoutSeconds = 15
            });

            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.Empty(bundle.ExtractionWarnings);
            Assert.Contains(bundle.EvaluatedEvidenceVersions, v =>
                v.EvidenceVersionId == ver.Id &&
                v.OriginalFileName == "hc-table-proof.docx" &&
                v.TransmissionMode == "Base64File" &&
                v.Sha256Hash == expectedSha);

            using var sentDoc = JsonDocument.Parse(capturedJson!);
            var sentEv = sentDoc.RootElement.GetProperty("evidences").EnumerateArray()
                .Single(e => e.GetProperty("evidence_version_id").GetString() == ver.Id.ToString("D"));
            Assert.Equal("hc-table-proof.docx", sentEv.GetProperty("original_filename").GetString());
            Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", sentEv.GetProperty("mime_type").GetString());
            Assert.Equal(docxBytes, Convert.FromBase64String(sentEv.GetProperty("content_base64").GetString()!));
        }

        [Fact]
        public async Task CorruptBinShaMismatch_RefusesContentWithSkippedAndExplicitWarning()
        {
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var pdfBytes = BuildSearchableMinimalPdf("Original intact bytes");
            var (_, ver) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId,
                "EV-BIN-TAMPER", "tampered.pdf", "application/pdf", pdfBytes);

            // Corrupt physical .bin bytes on disk while DB still expects original SHA-256
            var physPath = storage.GetPhysicalPath(db.Store.EvidenceVersions.Single(v => v.Id == ver.Id).StoragePath);
            var tampered = (byte[])pdfBytes.Clone();
            tampered[^1] ^= 0xFF;
            await File.WriteAllBytesAsync(physPath, tampered);

            string? capturedJson = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR";
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedJson = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedJson);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });

            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                TimeoutSeconds = 15
            });

            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains("SHA-256", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == ver.Id && v.TransmissionMode == "Skipped");

            using var sentDoc = JsonDocument.Parse(capturedJson!);
            var sentEv = sentDoc.RootElement.GetProperty("evidences").EnumerateArray()
                .Single(e => e.GetProperty("evidence_version_id").GetString() == ver.Id.ToString("D"));
            Assert.Equal(JsonValueKind.Null, sentEv.GetProperty("content_base64").ValueKind);
        }

        [Fact]
        public async Task MetadataFailClosed_MissingOriginalFilename_MalformedJson_ExtensionMimeMismatch_UnsupportedFormats()
        {
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var pdfBytes = BuildSearchableMinimalPdf("Fail-closed metadata tests");
            var (_, verMissingName) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-MISS", "miss.pdf", "application/pdf", pdfBytes);
            db.Store.EvidenceVersions.Single(v => v.Id == verMissingName.Id).ValidationNotes =
                JsonSerializer.Serialize(new { detectedMime = "application/pdf" });

            var (_, verMalformedJson) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-BADJSON", "badjson.pdf", "application/pdf", pdfBytes);
            db.Store.EvidenceVersions.Single(v => v.Id == verMalformedJson.Id).ValidationNotes = "{broken-json";

            var (_, verMimeMismatch) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-MISMATCH", "mismatch.pdf", "application/pdf", pdfBytes);
            db.Store.EvidenceVersions.Single(v => v.Id == verMimeMismatch.Id).MimeType = "image/png";

            // Unsupported uploadable formats: .png and .xlsx stored as .bin
            var (_, verPng) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-PNG", "photo.png", "image/png", BuildValidPngBytes());
            var (_, verXlsx) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-XLSX", "sheet.xlsx",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", BuildMinimalValidXlsx());

            // Unsupported extension via legacy metadata record (.csv)
            var (_, verCsv) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-CSV", "legacy.pdf", "application/pdf", pdfBytes);
            var csvEntity = db.Store.EvidenceVersions.Single(v => v.Id == verCsv.Id);
            csvEntity.MimeType = "text/csv";
            csvEntity.ValidationNotes = JsonSerializer.Serialize(new
            {
                originalFileName = "metrics.csv",
                detectedMime = "text/csv",
                sha256 = csvEntity.Sha256Hash
            });

            db.Store.FixupNavigations();

            string? capturedJson = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR";
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedJson = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedJson);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });

            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                TimeoutSeconds = 15
            });

            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            using var sentDoc = JsonDocument.Parse(capturedJson!);
            var sentEvs = sentDoc.RootElement.GetProperty("evidences").EnumerateArray().ToList();

            foreach (var vId in new[] { verMissingName.Id, verMalformedJson.Id, verMimeMismatch.Id, verPng.Id, verXlsx.Id, verCsv.Id })
            {
                var ev = sentEvs.Single(e => e.GetProperty("evidence_version_id").GetString() == vId.ToString("D"));
                Assert.Equal(JsonValueKind.Null, ev.GetProperty("content_base64").ValueKind);
                Assert.Equal(string.Empty, ev.GetProperty("text").GetString());
                Assert.Equal("MetadataOnly", ev.GetProperty("metadata").GetProperty("transmission_mode").GetString());
                Assert.False(string.IsNullOrWhiteSpace(ev.GetProperty("source_extraction_note").GetString()));
            }

            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains("originalFileName"));
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains("JSON"));
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains("MIME"));
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains(".png"));
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains(".xlsx"));
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains(".csv"));
        }

        [Fact]
        public async Task GovernanceFilters_InactiveMapping_NonActiveLifecycle_And_UnscannedFilesAreExcluded()
        {
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var pdfBytes = BuildSearchableMinimalPdf("Governance exclusion evidence");
            var (_, vInactiveMap) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-INACT-MAP", "inact_map.pdf", "application/pdf", pdfBytes);
            foreach (var m in db.Store.EvidenceRequirementMappings.Where(x => x.EvidenceVersionId == vInactiveMap.Id))
            {
                m.IsActive = false;
                m.MappingOperationalStatus = "Inactive";
            }

            var (_, vSuperseded) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-SUPER", "superseded.pdf", "application/pdf", pdfBytes);
            db.Store.EvidenceVersions.Single(v => v.Id == vSuperseded.Id).LifecycleStatus = "Superseded";

            var (_, vPendingScan) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-PENDING", "pending.pdf", "application/pdf", pdfBytes);
            db.Store.EvidenceVersions.Single(v => v.Id == vPendingScan.Id).FileSecurityScanStatus = FileSecurityScanStatuses.PendingScan;

            db.Store.FixupNavigations();

            string? capturedJson = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR";
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedJson = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedJson);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });

            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                TimeoutSeconds = 15
            });

            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.Empty(bundle.EvaluatedEvidenceVersions);

            using var sentDoc = JsonDocument.Parse(capturedJson!);
            var sentAuditEv = sentDoc.RootElement.GetProperty("evidences").EnumerateArray()
                .Where(e => e.GetProperty("evidence_version_id").ValueKind == JsonValueKind.String)
                .ToList();
            Assert.Empty(sentAuditEv);
        }

        [Fact]
        public async Task ByteBudgets_PerFileAndCumulativeLimits_EnforcedSafelyOnBinStorage()
        {
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var smallPdf = BuildSearchableMinimalPdf("Fits inside 65536 budget cleanly");
            var bigPdf = BuildSearchableMinimalPdf(new string('A', 66000));
            var midPdf = BuildSearchableMinimalPdf(new string('B', 65100));

            var (_, vSmall) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-BUD-1", "small.pdf", "application/pdf", smallPdf);
            var (_, vBig) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-BUD-2", "toobig.pdf", "application/pdf", bigPdf);
            var (_, vCumul) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-BUD-3", "cumul.pdf", "application/pdf", midPdf);

            string? capturedJson = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR";
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedJson = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedJson);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });

            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                MaxEvidencePayloadBytes = 65536,
                MaxCumulativeEvidenceBytes = 65536,
                TimeoutSeconds = 15
            });

            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.Contains(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == vSmall.Id && v.TransmissionMode == "Base64File");
            Assert.Contains(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == vBig.Id && v.TransmissionMode == "MetadataOnly");
            Assert.Contains(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == vCumul.Id && v.TransmissionMode == "MetadataOnly");
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains("toobig.pdf") && w.Contains("تجاوز حجم الملف"));
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains("cumul.pdf") && w.Contains("تجاوز حجم الملف"));
        }

        [Fact]
        public async Task CancellationDuringStorageRead_ThrowsAndPersistsCancelledRunWithoutHttpTransmission()
        {
            var (db, auditSvc, policySvc, evidenceSvc, realStorage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var pdfBytes = BuildSearchableMinimalPdf("Cancellation during read test document");
            await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-CANCEL", "cancel.pdf", "application/pdf", pdfBytes);

            using var cts = new CancellationTokenSource();
            var cancellingStorage = new CancellingStorageProvider(realStorage, cts);

            var httpCalls = 0;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                Interlocked.Increment(ref httpCalls);
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, "{}");
            });

            var aiSvc = BuildAiService(db, cancellingStorage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                TimeoutSeconds = 15
            });

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId, cts.Token));

            Assert.Equal(0, httpCalls);
            var cancelledRun = Assert.Single(db.Store.AiAnalysisRuns);
            Assert.Equal("CANCELLED", cancelledRun.ExecutionStatus);
            Assert.Equal("CALLER_CANCELLED", cancelledRun.ErrorCode);
        }

        [Fact]
        public async Task UploadedPdfAndDocxTableStoredAsBin_ExtractVerbatimLocatorsThroughRealPythonFastApi()
        {
            var repoRoot = LocateRepoRoot();
            var aiServiceDir = Path.Combine(repoRoot, "ai-service");
            var pythonExe = ResolvePythonExe(aiServiceDir);
            if (pythonExe == null)
            {
                Assert.Fail("No Python interpreter with ai-service dependencies found.");
            }

            using var tcp = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();
            var baseUrl = $"http://127.0.0.1:{port}";

            var psi = new ProcessStartInfo
            {
                FileName = pythonExe,
                Arguments = $"-m src.api --host 127.0.0.1 --port {port}",
                WorkingDirectory = aiServiceDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONUTF8"] = "1";
            psi.Environment["PYTHONPATH"] = aiServiceDir;
            psi.Environment["ZU_API_HOST"] = "127.0.0.1";
            psi.Environment["ZU_API_PORT"] = port.ToString();
            psi.Environment["ZU_OLLAMA_HOST"] = "http://127.0.0.1:19999";
            psi.Environment["ZU_DB_PATH"] = Path.Combine(_tempRoot, "rem07_py.db");
            psi.Environment["ZU_AI_SERVICE_TOKEN"] = "rem07-py-token";

            using var proc = new Process { StartInfo = psi };
            Assert.True(proc.Start(), "Failed to start FastAPI subprocess.");

            try
            {
                using (var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                {
                    var healthy = false;
                    var deadline = DateTime.UtcNow.AddSeconds(25);
                    while (DateTime.UtcNow < deadline && !proc.HasExited)
                    {
                        try
                        {
                            var r = await probe.GetAsync($"{baseUrl}/health");
                            if (r.IsSuccessStatusCode) { healthy = true; break; }
                        }
                        catch { }
                        await Task.Delay(250);
                    }
                    Assert.True(healthy, "FastAPI did not start in time.");
                }

                var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
                var (audit, qmId, unitId, req1, req2) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

                // Match req1 ("تغطية متطلبات") and req2 words using ASCII/Latin fallback or exact text on requirement descriptions:
                var req1Entity = db.Store.IsoRequirements.Single(r => r.Id == req1);
                req1Entity.DescriptionAr = "Health Center infection control protocol approved 2026";
                var req2Entity = db.Store.IsoRequirements.Single(r => r.Id == req2);
                req2Entity.DescriptionAr = "Internal audit corrective action matrix approved 2026";

                var pdfBytes = BuildSearchableMinimalPdf("Health Center infection control protocol approved 2026 REM07-PDF-TOKEN");
                var pdfSha = Convert.ToHexString(SHA256.HashData(pdfBytes)).ToLowerInvariant();
                var (_, verPdf) = await UploadAndActivateVersionAsync(
                    db, evidenceSvc, unitId, audit.Id, req1, qmId,
                    "EV-PY-PDF", "hc-live-pdf.pdf", "application/pdf", pdfBytes);

                var docxBytes = BuildMinimalDocx(
                    "Header introduction",
                    "Internal audit corrective action matrix approved 2026 REM07-DOCX-TABLE-TOKEN");
                var docxSha = Convert.ToHexString(SHA256.HashData(docxBytes)).ToLowerInvariant();
                var (_, verDocx) = await UploadAndActivateVersionAsync(
                    db, evidenceSvc, unitId, audit.Id, req2, qmId,
                    "EV-PY-DOCX", "hc-live-table.docx",
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document", docxBytes);

                var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
                {
                    Enabled = true,
                    BaseUrl = baseUrl,
                    ServiceToken = "rem07-py-token",
                    ConnectTimeoutSeconds = 5,
                    HealthTimeoutSeconds = 5,
                    TimeoutSeconds = 60
                });

                var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
                Assert.Empty(bundle.ExtractionWarnings);
                Assert.Contains(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == verPdf.Id && v.TransmissionMode == "Base64File" && v.OriginalFileName == "hc-live-pdf.pdf");
                Assert.Contains(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == verDocx.Id && v.TransmissionMode == "Base64File" && v.OriginalFileName == "hc-live-table.docx");

                var pdfDraft = bundle.Drafts.Single(d => d.IsoRequirementId == req1);
                Assert.Equal("APPROVED", pdfDraft.CriticVerdict);
                Assert.Contains(pdfDraft.MatchedLocators, l =>
                    l.OriginalFilename == "hc-live-pdf.pdf" &&
                    l.FileHashSha256 == pdfSha &&
                    l.PageNumber == 1 &&
                    l.VerbatimText.Contains("REM07-PDF-TOKEN", StringComparison.Ordinal));

                var docxDraft = bundle.Drafts.Single(d => d.IsoRequirementId == req2);
                Assert.Equal("APPROVED", docxDraft.CriticVerdict);
                Assert.DoesNotContain(bundle.AgentTraces, t => t.CriticVerdict == "REJECTED_UNGROUNDED_CITATION");
                Assert.Contains(docxDraft.MatchedLocators, l =>
                    l.OriginalFilename == "hc-live-table.docx" &&
                    l.FileHashSha256 == docxSha &&
                    l.TableIndex == 0 &&
                    l.RowIndex == 1 &&
                    l.CellIndex == 1 &&
                    l.VerbatimText.Contains("REM07-DOCX-TABLE-TOKEN", StringComparison.Ordinal));
            }
            finally
            {
                try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            }
        }

        [Fact]
        public async Task MetadataResolver_BackwardCompatibility_JpgUpload_And_SecurityEdgeCases()
        {
            var validSha = new string('a', 64);

            // 1. Opaque .bin with empty/null ValidationNotes -> fail closed
            var noNotesBin = new EvidenceVersion
            {
                Id = Guid.NewGuid(),
                StoragePath = "unit/2026/ver.bin",
                MimeType = "application/pdf",
                Sha256Hash = validSha,
                ValidationNotes = null
            };
            var resNoNotes = EvidenceVersionMetadataResolver.Resolve(noNotesBin, "DOC-01");
            Assert.False(resNoNotes.IsMetadataValid);
            Assert.False(resNoNotes.IsSuitableForExtraction);
            Assert.Equal("MetadataOnly", resNoNotes.RecommendedTransmissionMode);
            Assert.Equal("MISSING_ORIGINAL_FILENAME_METADATA", resNoNotes.FailureCode);

            // 2. Conflicting detectedMime in ValidationNotes vs version.MimeType -> fail closed
            var mimeConflict = new EvidenceVersion
            {
                Id = Guid.NewGuid(),
                StoragePath = "unit/2026/ver2.bin",
                MimeType = "application/pdf",
                Sha256Hash = validSha,
                ValidationNotes = JsonSerializer.Serialize(new
                {
                    originalFileName = "conflict.pdf",
                    detectedMime = "image/png",
                    sha256 = validSha
                })
            };
            var resMimeConflict = EvidenceVersionMetadataResolver.Resolve(mimeConflict);
            Assert.False(resMimeConflict.IsMetadataValid);
            Assert.False(resMimeConflict.IsSuitableForExtraction);
            Assert.Equal("EXTENSION_MIME_MISMATCH", resMimeConflict.FailureCode);

            // 3. Extension/MIME mismatch: .docx paired with application/pdf
            var docxMismatch = new EvidenceVersion
            {
                Id = Guid.NewGuid(),
                StoragePath = "unit/2026/ver3.bin",
                MimeType = "application/pdf",
                Sha256Hash = validSha,
                ValidationNotes = JsonSerializer.Serialize(new
                {
                    originalFileName = "fake.docx",
                    detectedMime = "application/pdf",
                    sha256 = validSha
                })
            };
            var resDocxMismatch = EvidenceVersionMetadataResolver.Resolve(docxMismatch);
            Assert.False(resDocxMismatch.IsMetadataValid);
            Assert.False(resDocxMismatch.IsSuitableForExtraction);
            Assert.Equal("EXTENSION_MIME_MISMATCH", resDocxMismatch.FailureCode);

            // 4. Conflicting sha256 inside ValidationNotes -> Skipped
            var shaMetaMismatch = new EvidenceVersion
            {
                Id = Guid.NewGuid(),
                StoragePath = "unit/2026/ver4.bin",
                MimeType = "application/pdf",
                Sha256Hash = validSha,
                ValidationNotes = JsonSerializer.Serialize(new
                {
                    originalFileName = "good.pdf",
                    detectedMime = "application/pdf",
                    sha256 = new string('b', 64)
                })
            };
            var resShaMeta = EvidenceVersionMetadataResolver.Resolve(shaMetaMismatch);
            Assert.False(resShaMeta.IsMetadataValid);
            Assert.Equal("Skipped", resShaMeta.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resShaMeta.FailureCode);

            // 5. Legacy explicit-extension record with plain-text ValidationNotes -> backward compatible
            var legacyExplicitPdf = new EvidenceVersion
            {
                Id = Guid.NewGuid(),
                StoragePath = "ev/legacy_protocol.pdf",
                MimeType = "application/pdf",
                Sha256Hash = validSha,
                ValidationNotes = "Legacy plain text note"
            };
            var resLegacy = EvidenceVersionMetadataResolver.Resolve(legacyExplicitPdf);
            Assert.True(resLegacy.IsSuitableForExtraction);
            Assert.Equal("legacy_protocol.pdf", resLegacy.SanitizedOriginalFileName);
            Assert.Equal("Base64File", resLegacy.RecommendedTransmissionMode);

            // 6. Uploaded .jpg stored as .bin -> MetadataOnly with explicit note
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);
            var jpgBytes = new byte[]
            {
                0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01,
                0x01, 0x01, 0x00, 0x48, 0x00, 0x48, 0x00, 0x00, 0xFF, 0xD9
            };
            var (_, verJpg) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId, "EV-JPG", "scan_photo.jpg", "image/jpeg", jpgBytes);

            string? capturedJson = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR";
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedJson = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedJson);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });
            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem07-token",
                TimeoutSeconds = 15
            });
            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.Contains(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == verJpg.Id && v.OriginalFileName == "scan_photo.jpg" && v.TransmissionMode == "MetadataOnly");
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains(".jpg"));
        }

        [Fact]
        public void MetadataResolver_ValidatesAllPopulatedProvenanceDigestsIndependently()
        {
            const string validLower = "a1b2c3d4e5f60718293a4b5c6d7e8f901234567890abcdef1234567890abcdef";
            var validUpper = validLower.ToUpperInvariant();
            var validMixed = "A1b2C3d4E5f60718293A4b5c6d7e8f901234567890ABCDEF1234567890abcdef";
            var mismatchA = new string('b', 64);
            var mismatchB = new string('c', 64);
            var allZero = new string('0', 64);

            static EvidenceVersion MakeVersion(string storedSha, string validationNotesJson) => new()
            {
                Id = Guid.NewGuid(),
                StoragePath = "unit/2026/provenance.bin",
                MimeType = "application/pdf",
                Sha256Hash = storedSha,
                ValidationNotes = validationNotesJson
            };

            // 1. Both sha256 and sourceSha256 match -> Accepted
            var resBothMatch = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = validLower,
                    sourceSha256 = validLower
                })));
            Assert.True(resBothMatch.IsMetadataValid);
            Assert.True(resBothMatch.IsSuitableForExtraction);
            Assert.Equal("Base64File", resBothMatch.RecommendedTransmissionMode);
            Assert.Null(resBothMatch.FailureCode);

            // 2. sha256 matches, sourceSha256 mismatches -> Rejected
            var resSecondMismatch = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = validLower,
                    sourceSha256 = mismatchA
                })));
            Assert.False(resSecondMismatch.IsMetadataValid);
            Assert.False(resSecondMismatch.IsSuitableForExtraction);
            Assert.Equal("Skipped", resSecondMismatch.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resSecondMismatch.FailureCode);
            Assert.Contains("sourceSha256", resSecondMismatch.FailureReason, StringComparison.Ordinal);

            // 3. sha256 mismatches, sourceSha256 matches -> Rejected
            var resFirstMismatch = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = mismatchA,
                    sourceSha256 = validLower
                })));
            Assert.False(resFirstMismatch.IsMetadataValid);
            Assert.False(resFirstMismatch.IsSuitableForExtraction);
            Assert.Equal("Skipped", resFirstMismatch.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resFirstMismatch.FailureCode);
            Assert.Contains("sha256", resFirstMismatch.FailureReason, StringComparison.Ordinal);

            // 4. Both fields mismatch -> Rejected
            var resBothMismatch = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = mismatchA,
                    sourceSha256 = mismatchB
                })));
            Assert.False(resBothMismatch.IsMetadataValid);
            Assert.False(resBothMismatch.IsSuitableForExtraction);
            Assert.Equal("Skipped", resBothMismatch.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resBothMismatch.FailureCode);

            // 5. Only sha256 exists and matches -> Accepted
            var resOnlySha256 = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = validLower
                })));
            Assert.True(resOnlySha256.IsMetadataValid);
            Assert.True(resOnlySha256.IsSuitableForExtraction);
            Assert.Equal("Base64File", resOnlySha256.RecommendedTransmissionMode);

            // 6. Only sourceSha256 exists and matches -> Accepted
            var resOnlySourceSha256 = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sourceSha256 = validLower
                })));
            Assert.True(resOnlySourceSha256.IsMetadataValid);
            Assert.True(resOnlySourceSha256.IsSuitableForExtraction);
            Assert.Equal("Base64File", resOnlySourceSha256.RecommendedTransmissionMode);

            // 7. Both optional digest properties absent -> Backward-compatible Accepted
            var resNeitherDigest = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf"
                })));
            Assert.True(resNeitherDigest.IsMetadataValid);
            Assert.True(resNeitherDigest.IsSuitableForExtraction);
            Assert.Equal("Base64File", resNeitherDigest.RecommendedTransmissionMode);

            // 8. sourceSha256 malformed while sha256 matches -> Rejected
            var resSourceMalformed = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = validLower,
                    sourceSha256 = "not-a-valid-sha256-digest"
                })));
            Assert.False(resSourceMalformed.IsMetadataValid);
            Assert.False(resSourceMalformed.IsSuitableForExtraction);
            Assert.Equal("Skipped", resSourceMalformed.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resSourceMalformed.FailureCode);

            // 9. sha256 malformed while sourceSha256 matches -> Rejected
            var resShaMalformed = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = "1234abcd",
                    sourceSha256 = validLower
                })));
            Assert.False(resShaMalformed.IsMetadataValid);
            Assert.False(resShaMalformed.IsSuitableForExtraction);
            Assert.Equal("Skipped", resShaMalformed.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resShaMalformed.FailureCode);

            // 10. Explicitly empty, null, or non-string digest property in either field -> Rejected
            var invalidLiterals = new[] { "\"\"", "\"   \"", "null", "123", "true", "{}", "[]" };
            foreach (var invalidLiteral in invalidLiterals)
            {
                var notesBadSha = $"{{\"originalFileName\":\"policy.pdf\",\"detectedMime\":\"application/pdf\",\"sha256\":{invalidLiteral},\"sourceSha256\":\"{validLower}\"}}";
                var resBadSha = EvidenceVersionMetadataResolver.Resolve(MakeVersion(validLower, notesBadSha));
                Assert.False(resBadSha.IsMetadataValid, $"Expected sha256={invalidLiteral} to fail closed.");
                Assert.False(resBadSha.IsSuitableForExtraction);
                Assert.Equal("Skipped", resBadSha.RecommendedTransmissionMode);
                Assert.Equal("METADATA_SHA256_MISMATCH", resBadSha.FailureCode);

                var notesBadSource = $"{{\"originalFileName\":\"policy.pdf\",\"detectedMime\":\"application/pdf\",\"sha256\":\"{validLower}\",\"sourceSha256\":{invalidLiteral}}}";
                var resBadSource = EvidenceVersionMetadataResolver.Resolve(MakeVersion(validLower, notesBadSource));
                Assert.False(resBadSource.IsMetadataValid, $"Expected sourceSha256={invalidLiteral} to fail closed.");
                Assert.False(resBadSource.IsSuitableForExtraction);
                Assert.Equal("Skipped", resBadSource.RecommendedTransmissionMode);
                Assert.Equal("METADATA_SHA256_MISMATCH", resBadSource.FailureCode);
            }

            // 11. All-zero digest in sha256 or sourceSha256 -> Rejected
            var resZeroSha = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = allZero,
                    sourceSha256 = validLower
                })));
            Assert.False(resZeroSha.IsMetadataValid);
            Assert.Equal("Skipped", resZeroSha.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resZeroSha.FailureCode);

            var resZeroSourceSha = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validLower,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = validLower,
                    sourceSha256 = allZero
                })));
            Assert.False(resZeroSourceSha.IsMetadataValid);
            Assert.Equal("Skipped", resZeroSourceSha.RecommendedTransmissionMode);
            Assert.Equal("METADATA_SHA256_MISMATCH", resZeroSourceSha.FailureCode);

            // 12. Valid hexadecimal case variation -> Accepted and normalized to lowercase
            var resCaseVariation = EvidenceVersionMetadataResolver.Resolve(MakeVersion(
                validUpper,
                JsonSerializer.Serialize(new
                {
                    originalFileName = "policy.pdf",
                    detectedMime = "application/pdf",
                    sha256 = validLower,
                    sourceSha256 = validMixed
                })));
            Assert.True(resCaseVariation.IsMetadataValid);
            Assert.True(resCaseVariation.IsSuitableForExtraction);
            Assert.Equal("Base64File", resCaseVariation.RecommendedTransmissionMode);
            Assert.Equal(validLower, resCaseVariation.ExpectedSha256);
        }

        [Fact]
        public async Task AiAdvisory_RefusesContentTransmission_WhenSecondMetadataDigestConflicts()
        {
            var (db, auditSvc, policySvc, evidenceSvc, storage) = BuildServices();
            var (audit, qmId, unitId, req1, _) = await SetupAuditInEvidenceCollectionAsync(db, auditSvc);

            var pdfBytes = BuildSearchableMinimalPdf("Confidential policy proof REM08-CONFLICT-TEST");
            var (_, verPdf) = await UploadAndActivateVersionAsync(
                db, evidenceSvc, unitId, audit.Id, req1, qmId,
                "EV-REM08-CONFLICT", "hc-provenance-conflict.pdf", "application/pdf", pdfBytes);

            var verEntity = db.Store.EvidenceVersions.Single(v => v.Id == verPdf.Id);
            var actualSha = verEntity.Sha256Hash;
            var conflictingSourceSha = new string(actualSha.StartsWith("a", StringComparison.OrdinalIgnoreCase) ? 'b' : 'a', 64);

            // sha256 matches EvidenceVersion.Sha256Hash, but sourceSha256 conflicts.
            verEntity.ValidationNotes = JsonSerializer.Serialize(new
            {
                originalFileName = "hc-provenance-conflict.pdf",
                detectedMime = "application/pdf",
                sha256 = actualSha,
                sourceSha256 = conflictingSourceSha
            });

            string? capturedAnalyzeBody = null;
            await using var server = new LoopbackStubServer(async ctx =>
            {
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-REM08";
                if (string.Equals(ctx.Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    await LoopbackStubServer.WriteJsonAsync(ctx, 200, "{\"status\":\"healthy\"}", corr);
                    return;
                }

                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedAnalyzeBody = await sr.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedAnalyzeBody);
                var sess = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS-REM08";
                await LoopbackStubServer.WriteJsonAsync(ctx, 200, CreateEmptyDegradedAnalyzeJson(sess, corr, req1), corr);
            });

            var aiSvc = BuildAiService(db, storage, policySvc, new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "rem08-token",
                TimeoutSeconds = 15
            });

            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);

            // 1. Outbound payload to FastAPI must NOT transmit content_base64 or content_text.
            Assert.False(string.IsNullOrWhiteSpace(capturedAnalyzeBody));
            using (var payloadDoc = JsonDocument.Parse(capturedAnalyzeBody!))
            {
                var evidenceArr = payloadDoc.RootElement.GetProperty("evidences");
                var sentEv = evidenceArr.EnumerateArray()
                    .Single(e => e.GetProperty("evidence_version_id").GetString() == verPdf.Id.ToString("D"));
                Assert.Equal("Skipped", sentEv.GetProperty("metadata").GetProperty("transmission_mode").GetString());
                Assert.True(
                    !sentEv.TryGetProperty("content_base64", out var b64Prop) || b64Prop.ValueKind == JsonValueKind.Null,
                    "content_base64 must not be transmitted when sourceSha256 conflicts.");
                Assert.True(
                    !sentEv.TryGetProperty("content_text", out var txtProp) || txtProp.ValueKind == JsonValueKind.Null,
                    "content_text must not be transmitted when sourceSha256 conflicts.");
            }

            // 2. Persisted run/evidence link must record Skipped (never Base64File) and clear provenance reason.
            var evLink = Assert.Single(bundle.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == verPdf.Id);
            Assert.Equal("Skipped", evLink.TransmissionMode);
            Assert.NotEqual("Base64File", evLink.TransmissionMode);
            Assert.False(string.IsNullOrWhiteSpace(evLink.ExtractionNote));
            Assert.Contains("sourceSha256", evLink.ExtractionNote, StringComparison.Ordinal);
            Assert.Contains(bundle.ExtractionWarnings, w => w.Contains("sourceSha256", StringComparison.Ordinal));

            // 3. No fabricated source locator allowed.
            Assert.DoesNotContain(bundle.Drafts.SelectMany(d => d.MatchedLocators),
                l => l.VerbatimText.Contains("REM08-CONFLICT-TEST", StringComparison.Ordinal));
        }

        private static string LocateRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "ai-service", "src", "api", "server.py")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate repository root.");
        }

        private static string? ResolvePythonExe(string aiServiceDir)
        {
            var env = Environment.GetEnvironmentVariable("ZU_AI_PYTHON_EXE")?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
            {
                return env;
            }
            var candidates = new[]
            {
                Path.Combine(aiServiceDir, ".venv", "Scripts", "python.exe"),
                Path.Combine(aiServiceDir, ".venv", "bin", "python"),
                Path.Combine(aiServiceDir, ".venv", "bin", "python3")
            };
            return candidates.FirstOrDefault(File.Exists);
        }
    }
}
