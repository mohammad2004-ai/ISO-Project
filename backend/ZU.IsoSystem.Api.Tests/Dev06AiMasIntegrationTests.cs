using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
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
    public class Dev06AiMasIntegrationTests : IDisposable
    {
        private readonly string _tempRoot;

        public Dev06AiMasIntegrationTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), $"zu_iso_dev06_{Guid.NewGuid():N}");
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
                // Ignore temp cleanup contention in parallel runners
            }
        }

        private (
            InMemoryIsoDbContext Db,
            AuditService AuditSvc,
            PolicyService PolicySvc,
            AuditReportService ReportSvc,
            LocalFileSystemStorageProvider Storage) BuildCoreServices(InMemoryIsoStore? store = null)
        {
            var db = store == null ? new InMemoryIsoDbContext() : new InMemoryIsoDbContext(store);
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 20 * 1024 * 1024 }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var validator = new FileValidator(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 20 * 1024 * 1024 }),
                NullLogger<FileValidator>.Instance);
            var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
            var auditSvc = new AuditService(db, compliance);
            var policySvc = new PolicyService(db, storage, validator, NullLogger<PolicyService>.Instance);
            var stubClient = new AiAnalysisClient(
                new HttpClient(),
                Options.Create(new AiServiceSettings { Enabled = false }),
                NullLogger<AiAnalysisClient>.Instance);
            var dummyAiSvc = CreateAiAdvisoryService(db, stubClient, storage, policySvc, new AiServiceSettings { Enabled = false });
            var reportSvc = new AuditReportService(db, auditSvc, policySvc, dummyAiSvc, compliance);
            return (db, auditSvc, policySvc, reportSvc, storage);
        }

        private AiAdvisoryService CreateAiAdvisoryService(
            InMemoryIsoDbContext db,
            IAiAnalysisClient aiClient,
            IEvidenceStorageProvider storage,
            IPolicyService policySvc,
            AiServiceSettings? settings = null)
        {
            return new AiAdvisoryService(
                db,
                aiClient,
                storage,
                policySvc,
                Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }),
                Options.Create(settings ?? new AiServiceSettings()),
                NullLogger<AiAdvisoryService>.Instance);
        }

        private static AiAnalysisClient CreateRealHttpAiClient(
            AiServiceSettings settings,
            IAiServiceCircuitBreaker? breaker = null)
        {
            var handler = new SocketsHttpHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(Math.Max(1, settings.ConnectTimeoutSeconds)),
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            };
            var http = new HttpClient(handler)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            if (AiAnalysisClient.TryValidateLoopbackBaseUri(settings.BaseUrl, out var validUri, out _))
            {
                http.BaseAddress = validUri;
            }
            return new AiAnalysisClient(
                http,
                Options.Create(settings),
                NullLogger<AiAnalysisClient>.Instance,
                breaker);
        }

        private static int GetFreeLoopbackPort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        private static string LocateIsoRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "database", "migrations", "DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql");
                if (File.Exists(candidate))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate ZU-ISO-System repository root from AppContext.BaseDirectory.");
        }

        private static string MintJwt(Guid userId, string role)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(InMemoryApiWebApplicationFactory.TestJwtSecret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim("username", "dev06.actor")
            };
            var token = new JwtSecurityToken(
                issuer: "ZU.IsoSystem.Api",
                audience: "ZU.IsoSystem.Client",
                claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: creds);
            return new JwtSecurityTokenHandler().WriteToken(token);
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
            {
                sb.Append($"{offsets[i]:D10} 00000 n \n");
            }
            sb.Append($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
            return Encoding.ASCII.GetBytes(sb.ToString());
        }

        private static byte[] BuildMinimalDocx(string paragraphText)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                void WriteEntry(string name, string xml)
                {
                    var entry = zip.CreateEntry(name);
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

                var escaped = System.Security.SecurityElement.Escape(paragraphText) ?? string.Empty;
                WriteEntry(
                    "word/document.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                    $"<w:body><w:p><w:r><w:t>{escaped}</w:t></w:r></w:p></w:body>" +
                    "</w:document>");
            }
            return ms.ToArray();
        }

        private static async Task<EvidenceVersion> AddEvidenceVersionAsync(
            InMemoryIsoDbContext db,
            LocalFileSystemStorageProvider storage,
            Guid unitId,
            Guid auditId,
            Guid reqId,
            Guid uploaderUserId,
            string docCode,
            string relativeFileName,
            string mimeType,
            byte[] fileBytes,
            string lifecycleStatus = "Active",
            string scanStatus = "Passed",
            int versionNumber = 1)
        {
            var relPath = await storage.SaveAsync(new MemoryStream(fileBytes), $"ev/{Guid.NewGuid():N}_{relativeFileName}");
            var sha = Convert.ToHexString(SHA256.HashData(fileBytes)).ToLowerInvariant();
            var docId = Guid.NewGuid();
            var verId = Guid.NewGuid();

            db.Store.EvidenceDocuments.Add(new EvidenceDocument
            {
                Id = docId,
                OrganizationalUnitId = unitId,
                DocumentCode = docCode,
                Title = $"Document {docCode}",
                Category = "Protocol",
                IsActive = true
            });

            var ver = new EvidenceVersion
            {
                Id = verId,
                EvidenceDocumentId = docId,
                AuditId = auditId,
                VersionNumber = versionNumber,
                Sha256Hash = sha,
                StoragePath = relPath,
                FileSizeBytes = fileBytes.Length,
                MimeType = mimeType,
                UploadedByUserId = uploaderUserId,
                RevisionReason = "DEV-06 Health Center test evidence",
                TechnicalValidationStatus = "Validated",
                FileSecurityScanStatus = scanStatus,
                LifecycleStatus = lifecycleStatus
            };
            db.Store.EvidenceVersions.Add(ver);

            db.Store.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                IsoRequirementId = reqId,
                EvidenceVersionId = verId,
                SufficiencyStatus = "NotEvaluated",
                MappingOperationalStatus = "Active",
                IsActive = true
            });

            db.Store.FixupNavigations();
            return ver;
        }

        private static async Task<(AuditDetailDto Audit, Guid QmId, Guid UnitId, Guid StdId, Guid Req1, Guid Req2, Guid Req3)> SetupHealthCenterAuditInAssessmentAsync(
            InMemoryIsoDbContext db,
            AuditService auditSvc)
        {
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out var r2, out var r3);
            await auditSvc.RatifyStandardCatalogAsync(stdId, new RatifyStandardCatalogRequest { RatificationDecreeRef = "DEC-STD-2026" }, qmId);

            var created = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // r1 & r2 Applicable, r3 NotApplicable with official justification
            await auditSvc.UpsertAuditScopeClassificationsAsync(created.Id, new UpsertAuditScopeRequest
            {
                Classifications = new()
                {
                    new() { IsoRequirementId = r1, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r2, ApplicabilityStatus = "Applicable" },
                    new() { IsoRequirementId = r3, ApplicabilityStatus = "NotApplicable", NonApplicabilityJustification = "بند مستثنى لعدم انطباقه على خدمات المركز الصحي الأولية." }
                }
            }, qmId);

            await auditSvc.RatifyAuditScopeAsync(created.Id, new RatifyAuditScopeRequest { RatificationNotes = "Locked scope for AI test" }, qmId);
            await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest { ToStatus = "EvidenceCollection", Reason = "Collect", IdempotencyKey = "K2-" + created.Id }, qmId);
            var assess = await auditSvc.TransitionAuditAsync(created.Id, new TransitionAuditRequest { ToStatus = "Assessment", Reason = "Assess", IdempotencyKey = "K3-" + created.Id }, qmId);

            return (assess.Audit, qmId, unitId, stdId, r1, r2, r3);
        }

        private static string CreateAnalyzeAuditJsonResponse(
            string sessionId,
            string correlationId,
            string executionStatus,
            bool usedLlmInference,
            bool degradedMode,
            List<string> usedModelNames,
            List<string> evaluatedVersionIds,
            string? scopeSnapshotSha256,
            Guid req1Id,
            string evidenceDocId,
            string evidenceSha,
            string? criticVerdict = "PASS",
            bool advisoryOnly = true)
        {
            var payload = new
            {
                session_id = sessionId,
                correlation_id = correlationId,
                audit_id = (string?)null,
                entity_code = "HEALTH_CENTER",
                standard_code = "ISO21001:2025",
                scope_snapshot_sha256 = scopeSnapshotSha256,
                evidence_version_ids = evaluatedVersionIds,
                evaluated_evidence_version_ids = evaluatedVersionIds,
                extraction_warnings = Array.Empty<string>(),
                advisory_only = advisoryOnly,
                degraded_mode = degradedMode,
                used_llm_inference = usedLlmInference,
                configured_model = "qwen2.5:3b",
                used_model_names = usedModelNames,
                execution_status = executionStatus,
                summary_by_category = new Dictionary<string, int> { ["VERIFIED_NONCONFORMITY"] = 1 },
                findings_count = 1,
                traces_count = 1,
                agent_errors_count = 0,
                agent_errors = Array.Empty<string>(),
                advisory_notice = "تحليل استشاري آلي فقط — القرار النهائي لمدير الجودة.",
                epistemic_summary = new
                {
                    verified_facts = new[] { "تمت مطابقة بروتوكول مكافحة العدوى المعتمد." },
                    unsupported_claims = Array.Empty<string>(),
                    uncertainties = new[] { "التحقق الميداني مطلوب لتسجيل التوقيعات اليومية." },
                    agent_errors = Array.Empty<string>()
                },
                traces = new[]
                {
                    new
                    {
                        trace_id = "TR-001",
                        criterion_id = "REQ-01",
                        agent_role = "VERIFICATION_CRITIC",
                        status = "SUCCESS",
                        model_name = usedModelNames.FirstOrDefault() ?? "qwen2.5:3b",
                        execution_time_ms = 142.5,
                        input_summary = "تحليل متطلب 8.5.1 مقابل الأدلة المرفوعة.",
                        output_summary = "تطابق جزئي موثق في الصفحة 1.",
                        critic_verdict = criticVerdict,
                        critic_notes = "الاستنتاج متسق مع المقتبس الحرفي وموثق بالبصمة."
                    }
                },
                findings = new[]
                {
                    new
                    {
                        criterion_id = "REQ-01",
                        iso_requirement_id = req1Id.ToString("D"),
                        clause_number = "8.5.1",
                        item_code = "REQ-01",
                        criteria_text = "ضبط العدوى والسلامة المهنية في المركز الصحي",
                        clause_reference = "ISO21001 - 8.5.1",
                        applicability_status = "APPLICABLE",
                        conclusion_category = "VERIFIED_NONCONFORMITY",
                        adequacy_status = "PARTIALLY_MET",
                        summary_ar = "يوجد نقص في توثيق سجل التعقيم المسائي مقارنة بالسياسة المعتمدة.",
                        rationale_ar = "ورد في الصفحة 1 الإجراء الأساسي دون نموذج المتابعة اليومية.",
                        confidence_score = 0.87,
                        used_model_names = usedModelNames,
                        critic_verdict = criticVerdict,
                        critic_notes = "تم التحقق من سلامة الدليل ومنع الهلوسة.",
                        verification_details = new
                        {
                            candidate_similarity_score = 0.87,
                            adequacy_status = "PARTIALLY_MET",
                            verification_notes = "ورد في الصفحة 1 الإجراء الأساسي دون نموذج المتابعة اليومية.",
                            matched_locators = new[]
                            {
                                new
                                {
                                    document_id = evidenceDocId,
                                    original_filename = "hc_protocol.pdf",
                                    file_hash_sha256 = evidenceSha,
                                    page_number = 1,
                                    paragraph_index = 1,
                                    table_index = (int?)null,
                                    row_index = (int?)null,
                                    cell_index = (int?)null,
                                    verbatim_text = "Health Center infection control protocol approved 2026"
                                }
                            }
                        },
                        absence_provenance = (object?)null,
                        epistemic_breakdown = new
                        {
                            verified_facts = new[] { "وجود السياسة المعتمدة" },
                            unsupported_claims = Array.Empty<string>(),
                            uncertainties = new[] { "غياب سجل المناوبة المسائية" },
                            agent_errors = Array.Empty<string>()
                        }
                    }
                }
            };

            return JsonSerializer.Serialize(payload);
        }

        private sealed class LoopbackTestServer : IAsyncDisposable
        {
            private readonly HttpListener _listener;
            private readonly CancellationTokenSource _cts = new();
            private readonly Task _loopTask;
            private readonly Func<HttpListenerContext, int, Task> _handler;
            private int _callCount;

            public string BaseUrl { get; }
            public int CallCount => _callCount;
            public List<string> CapturedCorrelationIds { get; } = new();
            public List<string> CapturedPaths { get; } = new();

            public LoopbackTestServer(Func<HttpListenerContext, int, Task> handler)
            {
                _handler = handler;
                var port = GetFreeLoopbackPort();
                BaseUrl = $"http://127.0.0.1:{port}";
                _listener = new HttpListener();
                _listener.Prefixes.Add(BaseUrl + "/");
                _listener.Start();
                _loopTask = Task.Run(ListenLoopAsync);
            }

            private async Task ListenLoopAsync()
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

                    var currentCall = Interlocked.Increment(ref _callCount);
                    var corr = ctx.Request.Headers["X-Correlation-ID"];
                    lock (CapturedCorrelationIds)
                    {
                        if (!string.IsNullOrWhiteSpace(corr))
                        {
                            CapturedCorrelationIds.Add(corr);
                        }
                        CapturedPaths.Add($"{ctx.Request.HttpMethod} {ctx.Request.Url?.AbsolutePath}");
                    }

                    try
                    {
                        await _handler(ctx, currentCall);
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

            public static async Task WriteJsonAsync(HttpListenerContext ctx, int statusCode, string json, string? correlationId = null)
            {
                ctx.Response.StatusCode = statusCode;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                if (!string.IsNullOrWhiteSpace(correlationId))
                {
                    ctx.Response.Headers["X-Correlation-ID"] = correlationId;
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

        private static (string Executable, string PrefixArgs) ResolvePythonInterpreter(string aiServiceDir)
        {
            var configured = Environment.GetEnvironmentVariable("ZU_AI_PYTHON_EXE");
            if (!string.IsNullOrWhiteSpace(configured))
            {
                var candidate = configured.Trim().Trim('"');
                if (!File.Exists(candidate))
                {
                    Assert.Fail(
                        $"Configured ZU_AI_PYTHON_EXE='{candidate}' does not point to an existing executable " +
                        $"(working directory: '{aiServiceDir}').");
                }
                ValidatePythonInterpreter(candidate, string.Empty, aiServiceDir, "ZU_AI_PYTHON_EXE");
                return (candidate, string.Empty);
            }

            var venvCandidates = new[]
            {
                Path.Combine(aiServiceDir, ".venv", "Scripts", "python.exe"),
                Path.Combine(aiServiceDir, ".venv", "bin", "python"),
            };
            foreach (var venv in venvCandidates)
            {
                if (File.Exists(venv))
                {
                    ValidatePythonInterpreter(venv, string.Empty, aiServiceDir, "repository .venv");
                    return (venv, string.Empty);
                }
            }

            var pathCandidates = new List<(string Exe, string PrefixArgs)>
            {
                ("python", string.Empty),
                ("python3", string.Empty),
            };
            if (OperatingSystem.IsWindows())
            {
                pathCandidates.Add(("py", "-3"));
            }

            var probeErrors = new List<string>();
            foreach (var (exe, prefix) in pathCandidates)
            {
                if (TryProbePythonInterpreter(exe, prefix, out var error))
                {
                    return (exe, prefix);
                }
                probeErrors.Add($"{exe}{(string.IsNullOrEmpty(prefix) ? string.Empty : " " + prefix)}: {error}");
            }

            Assert.Fail(
                $"No usable Python interpreter with ai-service dependencies (fastapi, langgraph, pymupdf, docx) was found for working directory '{aiServiceDir}'. " +
                "Set ZU_AI_PYTHON_EXE or create 'ai-service/.venv' and install 'ai-service/requirements.txt'. " +
                $"Probed PATH candidates: {string.Join(" | ", probeErrors)}");
            return default;
        }

        private static void ValidatePythonInterpreter(string executable, string prefixArgs, string aiServiceDir, string source)
        {
            if (!TryProbePythonInterpreter(executable, prefixArgs, out var error))
            {
                Assert.Fail(
                    $"Selected Python interpreter from {source} ('{executable}') failed validation for working directory '{aiServiceDir}': {error}. " +
                    "Ensure Python 3.11+ and ai-service/requirements.txt dependencies are installed.");
            }
        }

        private static bool TryProbePythonInterpreter(string executable, string prefixArgs, out string error)
        {
            try
            {
                const string probeScript =
                    "import sys; " +
                    "v = f'{sys.version_info[0]}.{sys.version_info[1]}.{sys.version_info[2]}'; " +
                    "sys.exit(f'Detected Python {v}, minimum required is 3.11') if sys.version_info < (3, 11) else None; " +
                    "import fastapi, langgraph, pymupdf, docx";
                var args = string.IsNullOrEmpty(prefixArgs)
                    ? $"-c \"{probeScript}\""
                    : $"{prefixArgs} -c \"{probeScript}\"";
                var psi = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    error = "process failed to start";
                    return false;
                }
                if (!proc.WaitForExit(10000))
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                    error = "validation timed out";
                    return false;
                }
                if (proc.ExitCode != 0)
                {
                    var stderr = proc.StandardError.ReadToEnd().Trim();
                    error = string.IsNullOrWhiteSpace(stderr) ? $"exit code {proc.ExitCode}" : stderr;
                    return false;
                }
                error = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        [Fact]
        public async Task LivePythonSubprocess_HealthReadiness_And_AnalyzeAudit_DegradedNoInference_PersistsStructuredHistory()
        {
            var repoRoot = LocateIsoRepoRoot();
            var pythonDir = Path.Combine(repoRoot, "ai-service");
            var (pythonExe, pythonPrefixArgs) = ResolvePythonInterpreter(pythonDir);

            var port = GetFreeLoopbackPort();
            var baseUrl = $"http://127.0.0.1:{port}";
            var tempSqlitePath = Path.Combine(_tempRoot, "mas_live_test.db");

            var stdout = new StringBuilder();
            var stderr = new StringBuilder();

            var apiArgs = string.IsNullOrEmpty(pythonPrefixArgs)
                ? $"-m src.api --host 127.0.0.1 --port {port}"
                : $"{pythonPrefixArgs} -m src.api --host 127.0.0.1 --port {port}";
            var psi = new ProcessStartInfo
            {
                FileName = pythonExe,
                Arguments = apiArgs,
                WorkingDirectory = pythonDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONUTF8"] = "1";
            psi.Environment["PYTHONPATH"] = pythonDir;
            psi.Environment["ZU_API_HOST"] = "127.0.0.1";
            psi.Environment["ZU_API_PORT"] = port.ToString();
            psi.Environment["ZU_OLLAMA_HOST"] = "http://127.0.0.1:19999";
            psi.Environment["ZU_OLLAMA_MODEL"] = "qwen2.5:3b";
            psi.Environment["ZU_DB_PATH"] = tempSqlitePath;
            psi.Environment["ZU_AI_SERVICE_TOKEN"] = "test-zu-ai-service-token";

            using var proc = new Process { StartInfo = psi };
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) lock (stdout) stdout.AppendLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (stderr) stderr.AppendLine(e.Data); };

            Assert.True(proc.Start(), "Failed to start ZU-AuditIntel FastAPI subprocess.");
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            try
            {
                // Wait until FastAPI /health responds 200 OK
                using (var probeHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                {
                    var ready = false;
                    var deadline = DateTime.UtcNow.AddSeconds(20);
                    while (DateTime.UtcNow < deadline && !proc.HasExited)
                    {
                        try
                        {
                            var resp = await probeHttp.GetAsync($"{baseUrl}/health");
                            if (resp.IsSuccessStatusCode)
                            {
                                ready = true;
                                break;
                            }
                        }
                        catch
                        {
                        }
                        await Task.Delay(250);
                    }

                    Assert.True(ready, $"Python FastAPI did not become healthy in time. Exited={proc.HasExited}. Stderr:\n{stderr}\nStdout:\n{stdout}");
                }

                var (db, auditSvc, policySvc, _, storage) = BuildCoreServices();
                var (audit, qmId, unitId, _, r1, r2, r3) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);

                // Active Approved policy
                await policySvc.CreatePolicyAsync(new SavePolicyRequest
                {
                    PolicyCode = "ZU-HC-01",
                    TitleAr = "سياسة مكافحة العدوى بالمركز الصحي",
                    Category = "HealthCenterProtocol",
                    UnitCode = "HEALTH_CENTER",
                    IsoClauseReference = "ISO 21001 - 8.5.1",
                    Version = "1.0",
                    Status = "Active",
                    SummaryAr = "إجراءات التعقيم والفحص اليومي الموثقة."
                }, qmId);

                // 2 active Passed files (real searchable PDF + real DOCX) + 1 Superseded + 1 Infected (must be excluded)
                var pdfBytes = BuildSearchableMinimalPdf("Zarqa Health Center emergency infection control protocol approved 2026.");
                var docxBytes = BuildMinimalDocx("Approved physician and nursing staffing roster for Health Center 2026.");

                var activePdf = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r1, qmId, "EV-HC-PDF-1", "hc_protocol.pdf", "application/pdf", pdfBytes, "Active", "Passed", 1);
                var activeDocx = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r2, qmId, "EV-HC-DOCX-1", "hc_staffing.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", docxBytes, "Active", "Passed", 1);
                var supersededVer = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r1, qmId, "EV-HC-OLD", "superseded.pdf", "application/pdf", pdfBytes, "Superseded", "Passed", 1);
                var infectedVer = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r2, qmId, "EV-HC-BAD", "infected.pdf", "application/pdf", pdfBytes, "Active", "Infected", 1);

                var settings = new AiServiceSettings
                {
                    BaseUrl = baseUrl,
                    ServiceToken = "test-zu-ai-service-token",
                    Enabled = true,
                    ConnectTimeoutSeconds = 5,
                    HealthTimeoutSeconds = 5,
                    TimeoutSeconds = 30,
                    MaxRetries = 1,
                    CircuitBreakerFailureThreshold = 3,
                    CircuitBreakerOpenSeconds = 30
                };
                var aiClient = CreateRealHttpAiClient(settings);
                var aiSvc = CreateAiAdvisoryService(db, aiClient, storage, policySvc, settings);

                // 1. Live /health + /ready probe (Ollama deliberately unreachable -> DEGRADED_NO_INFERENCE)
                var health = await aiSvc.GetServiceStatusAsync();
                Assert.True(health.IsOnline);
                Assert.True(health.ProcessHealthy);
                Assert.True(health.ServiceReady);
                Assert.True(health.DbReady);
                Assert.False(health.InferenceReady);
                Assert.Equal("DEGRADED_NO_INFERENCE", health.OperationalState);
                Assert.Equal("Closed", health.CircuitBreakerState);
                Assert.False(string.IsNullOrWhiteSpace(health.CorrelationId));

                // 2. Run #1 over real loopback HTTP -> extracts real Base64 PDF & DOCX, respects NotApplicable r3, persists history
                var run1 = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
                Assert.True(run1.AdvisoryOnly);
                Assert.True(run1.DegradedMode);
                Assert.False(run1.UsedLlmInference);
                Assert.Equal("DEGRADED_NO_LLM", run1.ExecutionStatus);
                Assert.Equal(1, run1.RunNumber);
                Assert.NotNull(run1.RunId);
                Assert.False(string.IsNullOrWhiteSpace(run1.CorrelationId));
                Assert.Equal(audit.ScopeSnapshotSha256, run1.ScopeSnapshotSha256);

                // Only r1 & r2 (Applicable) should produce drafts; r3 (NotApplicable) is excluded
                Assert.Equal(2, run1.Drafts.Count);
                Assert.Contains(run1.Drafts, d => d.IsoRequirementId == r1);
                Assert.Contains(run1.Drafts, d => d.IsoRequirementId == r2);
                Assert.DoesNotContain(run1.Drafts, d => d.IsoRequirementId == r3);
                Assert.All(run1.Drafts, d =>
                {
                    Assert.True(d.AdvisoryOnly);
                    Assert.Equal("ProposedByAi", d.ReviewState);
                    Assert.Equal("PendingReview", d.QmDecisionStatus);
                    Assert.False(string.IsNullOrWhiteSpace(d.SummaryAr));
                });

                // EvaluatedEvidenceCount == 2 (active Passed PDF & DOCX only; Superseded & Infected excluded)
                Assert.Equal(2, run1.EvaluatedEvidenceCount);
                Assert.Contains(run1.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == activePdf.Id && v.TransmissionMode == "Base64File");
                Assert.Contains(run1.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == activeDocx.Id && v.TransmissionMode == "Base64File");
                Assert.DoesNotContain(run1.EvaluatedEvidenceVersions, v => v.EvidenceVersionId == supersededVer.Id || v.EvidenceVersionId == infectedVer.Id);
                Assert.Empty(run1.ExtractionWarnings);
                Assert.NotEmpty(run1.AgentTraces);

                // Non-mutation invariants: Audit status unchanged and zero AuditFinding auto-created
                var auditEntity = db.Store.Audits.Single(a => a.Id == audit.Id);
                Assert.Equal("Assessment", auditEntity.CurrentStatus);
                Assert.Empty(db.Store.AuditFindings);

                // Verify persistence in normalized EF entities
                Assert.Single(db.Store.AiAnalysisRuns);
                Assert.Equal(2, db.Store.AiAnalysisRunEvidenceVersions.Count);
                Assert.Equal(2, db.Store.AiFindingDrafts.Count);
                Assert.NotEmpty(db.Store.AiAgentTraces);

                // 3. Run #2 preserves Run #1 history (non-overwriting)
                var run2 = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
                Assert.Equal(2, run2.RunNumber);
                Assert.NotEqual(run1.RunId, run2.RunId);
                Assert.Equal(2, db.Store.AiAnalysisRuns.Count);
                Assert.Equal(4, db.Store.AiFindingDrafts.Count);

                var runHistory = await aiSvc.GetAnalysisRunsAsync(audit.Id);
                Assert.Equal(2, runHistory.Count);
                Assert.Equal(2, runHistory[0].RunNumber);
                Assert.Equal(1, runHistory[1].RunNumber);

                var historicalRun1 = await aiSvc.GetDraftBundleAsync(audit.Id, run1.RunId);
                Assert.Equal(1, historicalRun1.RunNumber);
                Assert.Equal(run1.LastRunSessionId, historicalRun1.LastRunSessionId);
                Assert.Equal(2, historicalRun1.Drafts.Count);
            }
            finally
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                        proc.WaitForExit(3000);
                    }
                }
                catch
                {
                }
            }
        }

        [Fact]
        public async Task ControlledLoopback_ReadyQwen3B_And_TruthfulRuleGuardClassification()
        {
            var (db, auditSvc, policySvc, _, storage) = BuildCoreServices();
            var (audit, qmId, unitId, _, r1, _, _) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);

            var pdfBytes = BuildSearchableMinimalPdf("Health Center infection control protocol approved 2026.");
            var ev = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r1, qmId, "EV-Q3B-01", "hc_protocol.pdf", "application/pdf", pdfBytes);

            var returnDegradedRuleGuardSpoof = false;

            await using var server = new LoopbackTestServer(async (ctx, _) =>
            {
                var path = ctx.Request.Url?.AbsolutePath ?? "/";
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-TEST";

                if (path == "/health")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, JsonSerializer.Serialize(new
                    {
                        status = "healthy",
                        process_healthy = true,
                        service = "ZU-AuditIntel",
                        version = "0.1.0",
                        air_gapped = true,
                        ollama_connected = true,
                        ollama_model_ready = true,
                        configured_model = "qwen2.5:3b",
                        available_models = new[] { "qwen2.5:3b" },
                        correlation_id = corr
                    }), corr);
                    return;
                }

                if (path == "/ready")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, JsonSerializer.Serialize(new
                    {
                        status = "ready",
                        service_ready = true,
                        db_ready = true,
                        inference_ready = true,
                        configured_model = "qwen2.5:3b",
                        available_models = new[] { "qwen2.5:3b" },
                        correlation_id = corr
                    }), corr);
                    return;
                }

                if (path == "/api/v1/analyze-audit")
                {
                    using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    var bodyStr = await sr.ReadToEndAsync();
                    using var doc = JsonDocument.Parse(bodyStr);
                    var sessionId = doc.RootElement.GetProperty("session_id").GetString() ?? "SESS";

                    var json = returnDegradedRuleGuardSpoof
                        ? CreateAnalyzeAuditJsonResponse(
                            sessionId, corr, "COMPLETED_WITH_LLM", usedLlmInference: true, degradedMode: true,
                            usedModelNames: new List<string> { "RULE_GUARD_NO_LLM" },
                            evaluatedVersionIds: new List<string> { ev.Id.ToString("D") },
                            scopeSnapshotSha256: audit.ScopeSnapshotSha256,
                            req1Id: r1, evidenceDocId: ev.Id.ToString("D"), evidenceSha: ev.Sha256Hash)
                        : CreateAnalyzeAuditJsonResponse(
                            sessionId, corr, "COMPLETED_WITH_LLM", usedLlmInference: true, degradedMode: false,
                            usedModelNames: new List<string> { "qwen2.5:3b" },
                            evaluatedVersionIds: new List<string> { ev.Id.ToString("D") },
                            scopeSnapshotSha256: audit.ScopeSnapshotSha256,
                            req1Id: r1, evidenceDocId: ev.Id.ToString("D"), evidenceSha: ev.Sha256Hash);

                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, json, corr);
                    return;
                }

                await LoopbackTestServer.WriteJsonAsync(ctx, 404, "{\"detail\":\"not found\"}", corr);
            });

            var settings = new AiServiceSettings { BaseUrl = server.BaseUrl, ServiceToken = "test-zu-ai-service-token", Enabled = true, TimeoutSeconds = 10 };
            var aiClient = CreateRealHttpAiClient(settings);
            var aiSvc = CreateAiAdvisoryService(db, aiClient, storage, policySvc, settings);

            // 1. Health & Readiness when qwen2.5:3b is available -> READY
            var status = await aiSvc.GetServiceStatusAsync();
            Assert.True(status.IsOnline);
            Assert.True(status.ProcessHealthy);
            Assert.True(status.ServiceReady);
            Assert.True(status.InferenceReady);
            Assert.Equal("READY", status.OperationalState);
            Assert.Equal("qwen2.5:3b", status.ConfiguredModel);

            // 2. Full LLM inference response preserves critic, locators, and epistemic details
            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.True(bundle.UsedLlmInference);
            Assert.False(bundle.DegradedMode);
            Assert.Equal("COMPLETED_WITH_LLM", bundle.ExecutionStatus);
            Assert.Contains("qwen2.5:3b", bundle.UsedModelNames);
            Assert.NotEmpty(server.CapturedCorrelationIds);

            var draft = Assert.Single(bundle.Drafts);
            Assert.Equal("PASS", draft.CriticVerdict);
            Assert.NotNull(draft.CriticNotes);
            Assert.Single(draft.MatchedLocators);
            Assert.Equal(ev.Sha256Hash, draft.MatchedLocators[0].FileHashSha256);
            Assert.NotNull(draft.EpistemicBreakdown);
            Assert.Single(draft.EpistemicBreakdown!.VerifiedFacts);

            // 3. Truthful enforcement: RULE_GUARD_NO_LLM or degraded_mode=true NEVER reported as LLM inference
            returnDegradedRuleGuardSpoof = true;
            var honestDegraded = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.False(honestDegraded.UsedLlmInference);
            Assert.True(honestDegraded.DegradedMode);
            Assert.Equal("DEGRADED_NO_LLM", honestDegraded.ExecutionStatus);
            Assert.Equal(2, db.Store.AiAnalysisRuns.Count);
        }

        [Fact]
        public async Task Resilience_RetryOn503_Timeout_MalformedAndUnsafeAdvisoryFalse_And_UnavailablePersistHistory()
        {
            var (db, auditSvc, policySvc, _, storage) = BuildCoreServices();
            var (audit, qmId, unitId, _, r1, _, _) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);
            var pdfBytes = BuildSearchableMinimalPdf("Resilience evidence.");
            var ev = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r1, qmId, "EV-RES-01", "res.pdf", "application/pdf", pdfBytes);

            var mode = "RETRY_503_THEN_OK";
            var analyzeAttempt = 0;

            await using var server = new LoopbackTestServer(async (ctx, _) =>
            {
                var path = ctx.Request.Url?.AbsolutePath ?? "/";
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-RES";

                if (path != "/api/v1/analyze-audit")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, "{\"status\":\"ok\"}", corr);
                    return;
                }

                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                var body = await sr.ReadToEndAsync();
                using var doc = JsonDocument.Parse(body);
                var sess = doc.RootElement.GetProperty("session_id").GetString() ?? "S";
                var attempt = Interlocked.Increment(ref analyzeAttempt);

                if (mode == "RETRY_503_THEN_OK" && attempt == 1)
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 503, "{\"detail\":\"temporary busy\"}", corr);
                    return;
                }

                if (mode == "RETRY_503_THEN_OK")
                {
                    var okJson = CreateAnalyzeAuditJsonResponse(
                        sess, corr, "COMPLETED_WITH_LLM", true, false,
                        new List<string> { "qwen2.5:3b" }, new List<string> { ev.Id.ToString("D") },
                        audit.ScopeSnapshotSha256, r1, ev.Id.ToString("D"), ev.Sha256Hash);
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, okJson, corr);
                    return;
                }

                if (mode == "TIMEOUT")
                {
                    await Task.Delay(3000);
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, "{}", corr);
                    return;
                }

                if (mode == "MALFORMED_JSON")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, "{not-valid-json", corr);
                    return;
                }

                if (mode == "UNSAFE_ADVISORY_FALSE")
                {
                    var unsafeJson = CreateAnalyzeAuditJsonResponse(
                        sess, corr, "COMPLETED_WITH_LLM", true, false,
                        new List<string> { "qwen2.5:3b" }, new List<string> { ev.Id.ToString("D") },
                        audit.ScopeSnapshotSha256, r1, ev.Id.ToString("D"), ev.Sha256Hash,
                        advisoryOnly: false);
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, unsafeJson, corr);
                }
            });

            var settings = new AiServiceSettings
            {
                BaseUrl = server.BaseUrl,
                ServiceToken = "test-zu-ai-service-token",
                Enabled = true,
                ConnectTimeoutSeconds = 2,
                HealthTimeoutSeconds = 2,
                TimeoutSeconds = 1,
                MaxRetries = 1,
                RetryBaseDelayMs = 50,
                CircuitBreakerFailureThreshold = 10, // Keep circuit closed across individual mode assertions
                CircuitBreakerOpenSeconds = 30
            };
            var breaker = new AiServiceCircuitBreaker();
            var aiClient = CreateRealHttpAiClient(settings, breaker);
            var aiSvc = CreateAiAdvisoryService(db, aiClient, storage, policySvc, settings);

            // 1. Transient 503 recovers cleanly on retry (2 calls observed, RunNumber = 1 succeeded)
            var okRun = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            Assert.Equal(1, okRun.RunNumber);
            Assert.Equal(2, analyzeAttempt);
            Assert.Equal("Closed", breaker.GetSnapshot().State);

            // 2. Timeout -> throws AiServiceUnavailableException(AI_TIMEOUT, TIMEOUT) AND persists failed run
            mode = "TIMEOUT";
            var timeoutEx = await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
                aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId));
            Assert.Equal("AI_TIMEOUT", timeoutEx.ErrorCode);
            Assert.Equal("TIMEOUT", timeoutEx.ExecutionStatus);

            // 3. Malformed JSON -> throws AI_MALFORMED_RESPONSE and persists failed run
            mode = "MALFORMED_JSON";
            var badJsonEx = await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
                aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId));
            Assert.Equal("AI_MALFORMED_RESPONSE", badJsonEx.ErrorCode);
            Assert.Equal("MALFORMED_RESPONSE", badJsonEx.ExecutionStatus);

            // 4. Contract violation advisory_only=false -> rejected as AI_MALFORMED_RESPONSE
            mode = "UNSAFE_ADVISORY_FALSE";
            var unsafeEx = await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
                aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId));
            Assert.Equal("AI_MALFORMED_RESPONSE", unsafeEx.ErrorCode);

            // 5. Offline/unreachable loopback port -> AI_SERVICE_UNAVAILABLE persisted cleanly
            var deadPort = GetFreeLoopbackPort();
            var offlineSettings = new AiServiceSettings
            {
                BaseUrl = $"http://127.0.0.1:{deadPort}",
                ServiceToken = "test-zu-ai-service-token",
                Enabled = true,
                ConnectTimeoutSeconds = 5,
                HealthTimeoutSeconds = 5,
                TimeoutSeconds = 10,
                MaxRetries = 0,
                CircuitBreakerFailureThreshold = 10,
                CircuitBreakerOpenSeconds = 30
            };
            var offlineSvc = CreateAiAdvisoryService(db, CreateRealHttpAiClient(offlineSettings), storage, policySvc, offlineSettings);
            var offlineEx = await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
                offlineSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId));
            Assert.Equal("AI_SERVICE_UNAVAILABLE", offlineEx.ErrorCode);
            Assert.Equal("SERVICE_UNAVAILABLE", offlineEx.ExecutionStatus);

            // All 5 attempts are preserved historically in AiAnalysisRuns!
            var runs = await aiSvc.GetAnalysisRunsAsync(audit.Id);
            Assert.Equal(5, runs.Count);
            Assert.Contains(runs, r => r.ExecutionStatus == "TIMEOUT" && r.ErrorCode == "AI_TIMEOUT");
            Assert.Contains(runs, r => r.ExecutionStatus == "MALFORMED_RESPONSE");
            Assert.Contains(runs, r => r.ExecutionStatus == "SERVICE_UNAVAILABLE" && r.ErrorCode == "AI_SERVICE_UNAVAILABLE");
        }

        [Fact]
        public async Task CircuitBreaker_ClosedOpenHalfOpenClosed_And_LoopbackValidation()
        {
            // 1. Loopback URL validation security policy
            Assert.False(AiAnalysisClient.TryValidateLoopbackBaseUri("", out _, out _));
            Assert.False(AiAnalysisClient.TryValidateLoopbackBaseUri("https://api.openai.com", out _, out _));
            Assert.False(AiAnalysisClient.TryValidateLoopbackBaseUri("http://10.0.0.15:8001", out _, out _));
            Assert.False(AiAnalysisClient.TryValidateLoopbackBaseUri("ftp://127.0.0.1:8001", out _, out _));
            Assert.True(AiAnalysisClient.TryValidateLoopbackBaseUri("http://127.0.0.1:8001/", out var loopbackUri, out _));
            Assert.Equal("http://127.0.0.1:8001", loopbackUri!.ToString().TrimEnd('/'));
            Assert.True(AiAnalysisClient.TryValidateLoopbackBaseUri("http://localhost:8001", out _, out _));
            Assert.True(AiAnalysisClient.TryValidateLoopbackBaseUri("http://[::1]:8001", out _, out _));

            // 2. Configuration error status cleanly reported without making outbound requests
            var badCfgClient = CreateRealHttpAiClient(new AiServiceSettings { BaseUrl = "https://external.invalid:8001", Enabled = true });
            var badCfgStatus = await badCfgClient.GetHealthAsync();
            Assert.Equal("CONFIGURATION_ERROR", badCfgStatus.OperationalState);
            Assert.False(badCfgStatus.IsOnline);

            // 3. Circuit breaker state transitions with deterministic clock
            var fakeNow = new DateTime(2026, 11, 13, 12, 0, 0, DateTimeKind.Utc);
            var breaker = new AiServiceCircuitBreaker(() => fakeNow);

            var shouldSucceed = false;
            var hitCount = 0;

            await using var server = new LoopbackTestServer(async (ctx, _) =>
            {
                Interlocked.Increment(ref hitCount);
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-CB";
                if (!shouldSucceed)
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 500, "{\"detail\":\"down\"}", corr);
                    return;
                }

                if (ctx.Request.Url?.AbsolutePath == "/health")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, "{\"status\":\"healthy\",\"process_healthy\":true,\"air_gapped\":true,\"ollama_connected\":false}", corr);
                    return;
                }

                if (ctx.Request.Url?.AbsolutePath == "/api/v1/analyze-audit")
                {
                    var probeOk = CreateAnalyzeAuditJsonResponse(
                        "SESS-CB", corr, "DEGRADED_NO_LLM", false, true,
                        new List<string> { "RULE_GUARD_NO_LLM" }, new List<string>(),
                        null, Guid.Empty, "DOC-CB", new string('0', 64));
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, probeOk, corr);
                    return;
                }

                await LoopbackTestServer.WriteJsonAsync(ctx, 200, "{\"service_ready\":true,\"db_ready\":true,\"inference_ready\":false}", corr);
            });

            var settings = new AiServiceSettings
            {
                BaseUrl = server.BaseUrl,
                ServiceToken = "test-zu-ai-service-token",
                Enabled = true,
                MaxRetries = 0,
                CircuitBreakerFailureThreshold = 2,
                CircuitBreakerOpenSeconds = 30
            };
            var client = CreateRealHttpAiClient(settings, breaker);

            // Two consecutive analyze failures trip the breaker (threshold = 2)
            var req = new FastApiAnalyzeAuditRequest
            {
                SessionId = "SESS-CB",
                AuditId = Guid.NewGuid().ToString("D"),
                CorrelationId = "CORR-CB-1",
                Items = new() { new() { CriterionId = "REQ-1", CriteriaText = "Test" } }
            };

            await Assert.ThrowsAsync<AiServiceUnavailableException>(() => client.AnalyzeAuditAsync(req));
            Assert.Equal("Closed", breaker.GetSnapshot().State);
            await Assert.ThrowsAsync<AiServiceUnavailableException>(() => client.AnalyzeAuditAsync(req));
            Assert.Equal("Open", breaker.GetSnapshot().State);
            Assert.Equal(2, hitCount);

            // During Open window, AnalyzeAuditAsync short-circuits immediately with ZERO HTTP traffic
            var openEx = await Assert.ThrowsAsync<AiServiceUnavailableException>(() => client.AnalyzeAuditAsync(req));
            Assert.Equal("AI_CIRCUIT_OPEN", openEx.ErrorCode);
            Assert.Equal("CIRCUIT_OPEN", openEx.ExecutionStatus);
            Assert.Equal(2, hitCount);

            var openHealth = await client.GetHealthAsync();
            Assert.Equal("CIRCUIT_OPEN", openHealth.OperationalState);
            Assert.Equal("Open", openHealth.CircuitBreakerState);

            // Advance deterministic clock past 30s -> HalfOpen probe recovers back to Closed!
            fakeNow = fakeNow.AddSeconds(31);
            Assert.Equal("HalfOpen", breaker.GetSnapshot().State);
            shouldSucceed = true;
            var recoveredHealth = await client.GetHealthAsync();
            Assert.True(recoveredHealth.IsOnline);

            var probeResp = await client.AnalyzeAuditAsync(req);
            Assert.NotNull(probeResp);
            Assert.Equal("Closed", breaker.GetSnapshot().State);
            Assert.Equal(0, breaker.GetSnapshot().ConsecutiveFailures);
        }

        [Fact]
        public async Task HumanInTheLoop_GovernanceDecisions_PreserveAiOriginal_AppendHistory_ExplicitPromotion_AndGuards()
        {
            var (db, auditSvc, policySvc, reportSvc, storage) = BuildCoreServices();
            var (audit, qmId, unitId, stdId, r1, r2, _) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);

            // Add an officer and non-Health-Center audit
            var officerId = Guid.NewGuid();
            db.Store.Users.Add(new User
            {
                Id = officerId,
                Username = "qo.hc",
                Email = "qo.hc@zu.edu.jo",
                FullNameAr = "ضابط جودة",
                FullNameEn = "Quality Officer",
                IsActive = true
            });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment { UserId = officerId, RoleName = "ROLE_QUALITY_OFFICER" });

            var nonPilotUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = nonPilotUnitId,
                Code = "PRESIDENCY",
                NameAr = "رئاسة الجامعة",
                NameEn = "University Presidency",
                UnitType = "Presidency",
                IsActive = true
            });
            var nonPilotAudit = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = nonPilotUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow,
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = qmId,
                CurrentStatus = "Assessment"
            };
            db.Store.Audits.Add(nonPilotAudit);
            db.Store.FixupNavigations();

            var pdfBytes = BuildSearchableMinimalPdf("Protocol governance test.");
            var ev = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r1, qmId, "EV-GOV-01", "gov.pdf", "application/pdf", pdfBytes);

            await using var server = new LoopbackTestServer(async (ctx, _) =>
            {
                using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                var body = await sr.ReadToEndAsync();
                using var doc = JsonDocument.Parse(body);
                var sess = doc.RootElement.GetProperty("session_id").GetString() ?? "S";
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-GOV";

                var json = CreateAnalyzeAuditJsonResponse(
                    sess, corr, "COMPLETED_WITH_LLM", true, false,
                    new List<string> { "qwen2.5:3b" }, new List<string> { ev.Id.ToString("D") },
                    audit.ScopeSnapshotSha256, r1, ev.Id.ToString("D"), ev.Sha256Hash);
                await LoopbackTestServer.WriteJsonAsync(ctx, 200, json, corr);
            });

            var settings = new AiServiceSettings { BaseUrl = server.BaseUrl, ServiceToken = "test-zu-ai-service-token", Enabled = true, TimeoutSeconds = 10 };
            var aiSvc = CreateAiAdvisoryService(db, CreateRealHttpAiClient(settings), storage, policySvc, settings);

            // Authorization & scope guards
            await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() =>
                aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), officerId));

            var nonPilotEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                aiSvc.RunAdvisoryAnalysisAsync(nonPilotAudit.Id, new TriggerAiAnalysisRequest(), qmId));
            Assert.Equal(AuditTransitionErrorCodes.ScopeViolation, nonPilotEx.ErrorCode);

            // Run AI analysis as QM
            var bundle = await aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);
            var draft = Assert.Single(bundle.Drafts);
            var originalAiSummary = draft.SummaryAr;
            var originalAiCategory = draft.AiConclusionCategory;
            Assert.Empty(db.Store.AuditFindings);

            // Missing required reasons / fields fail fast
            await Assert.ThrowsAsync<ArgumentException>(() => aiSvc.RecordQmDecisionAsync(audit.Id, draft.DraftId, new QmDraftDecisionRequest
            {
                Decision = "EditAndAccept",
                EditedSummaryAr = "صياغة بدون سبب"
            }, qmId));

            await Assert.ThrowsAsync<ArgumentException>(() => aiSvc.RecordQmDecisionAsync(audit.Id, draft.DraftId, new QmDraftDecisionRequest
            {
                Decision = "Override",
                QmFinalCategory = "CONFORMING"
            }, qmId));

            await Assert.ThrowsAsync<ArgumentException>(() => aiSvc.RecordQmDecisionAsync(audit.Id, draft.DraftId, new QmDraftDecisionRequest
            {
                Decision = "Reject",
                OverrideReason = "غير دقيق",
                RecordFormalFinding = true
            }, qmId));

            // 1. Accept without promotion creates zero formal findings
            var accepted = await aiSvc.RecordQmDecisionAsync(audit.Id, draft.DraftId, new QmDraftDecisionRequest
            {
                Decision = "Accept",
                OverrideReason = "مبدئياً مقبول للمراجعة",
                RecordFormalFinding = false
            }, qmId);
            Assert.Equal("AcceptedByQualityManager", accepted.ReviewState);
            Assert.Equal("Accepted", accepted.QmDecisionStatus);
            Assert.Equal(originalAiSummary, accepted.SummaryAr);
            Assert.Empty(db.Store.AuditFindings);

            // 2. EditAndAccept preserves AI original summary and promotes on explicit request ONLY
            var editedSummary = "عدم مطابقة معتمد من مدير الجودة بشأن سجل التعقيم المسائي.";
            var promoted = await aiSvc.RecordQmDecisionAsync(audit.Id, draft.DraftId, new QmDraftDecisionRequest
            {
                Decision = "EditAndAccept",
                EditedSummaryAr = editedSummary,
                OverrideReason = "تدقيق الصياغة المهنية واعتمادها كملاحظة رسمية.",
                RecordFormalFinding = true
            }, qmId);

            Assert.Equal("EditedAndAcceptedByQualityManager", promoted.ReviewState);
            Assert.Equal("EditedAndAccepted", promoted.QmDecisionStatus);
            Assert.Equal(originalAiSummary, promoted.SummaryAr);
            Assert.Equal(originalAiCategory, promoted.AiConclusionCategory);
            Assert.Equal(editedSummary, promoted.QmEditedSummaryAr);
            Assert.NotNull(promoted.PromotedFindingId);
            Assert.Single(db.Store.AuditFindings);

            var officialFinding = db.Store.AuditFindings.Single();
            Assert.Equal("NonConformance", officialFinding.FindingType);
            Assert.Contains(editedSummary, officialFinding.Description);

            // Verify entity AiSummaryAr remained strictly untouched
            var draftEntity = db.Store.AiFindingDrafts.Single();
            Assert.Equal(originalAiSummary, draftEntity.AiSummaryAr);
            Assert.Equal(editedSummary, draftEntity.QmEditedSummaryAr);

            // Append-only decision audit trail has 3 events: Accept(1), EditAndAccept(2), PromoteToFormalFinding(3)
            var history = await aiSvc.GetDraftDecisionHistoryAsync(audit.Id, draft.DraftId);
            Assert.Equal(3, history.Count);
            Assert.Equal(new[] { 1, 2, 3 }, history.Select(h => h.SequenceNumber).ToArray());
            Assert.Equal("Accept", history[0].DecisionAction);
            Assert.Equal("EditAndAccept", history[1].DecisionAction);
            Assert.Equal("PromoteToFormalFinding", history[2].DecisionAction);

            // 3. Re-running with RecordFormalFinding=true does NOT duplicate AuditFinding
            var overridden = await aiSvc.RecordQmDecisionAsync(audit.Id, draft.DraftId, new QmDraftDecisionRequest
            {
                Decision = "Override",
                QmFinalCategory = "CONFORMING",
                OverrideReason = "أُغلق الخلل لاحقاً بتحقق لاحق.",
                RecordFormalFinding = true
            }, qmId);
            Assert.Equal("OverriddenByQualityManager", overridden.ReviewState);
            Assert.Equal("CONFORMING", overridden.QmFinalCategory);
            Assert.Equal(originalAiCategory, overridden.AiConclusionCategory);
            Assert.Single(db.Store.AuditFindings);

            // 4. Close the audit -> Closed blocks AI trigger & QM decision mutations while reads remain open
            var auditEntity = db.Store.Audits.Single(a => a.Id == audit.Id);
            auditEntity.CurrentStatus = "Closed";
            await db.SaveChangesAsync();

            var closedAnalyzeEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                aiSvc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditNotEditable, closedAnalyzeEx.ErrorCode);

            var closedDecideEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                aiSvc.RecordQmDecisionAsync(audit.Id, draft.DraftId, new QmDraftDecisionRequest
                {
                    Decision = "Reject",
                    OverrideReason = "Attempt after close"
                }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditNotEditable, closedDecideEx.ErrorCode);

            // Historical read still works on Closed audit
            var closedRead = await aiSvc.GetDraftBundleAsync(audit.Id);
            Assert.Single(closedRead.Drafts);

            // Build report works cleanly with EditedAndAccepted / Overridden drafts
            var preview = await reportSvc.BuildOfficialReportAsync(audit.Id, qmId);
            Assert.NotNull(preview);
        }

        [Fact]
        public async Task HttpPipeline_JwtRoles_AllEndpoints_CorrelationHeader_And_503FailurePersistence()
        {
            var failPython = false;
            var expectedCorrelationId = string.Empty;

            await using var pythonMock = new LoopbackTestServer(async (ctx, _) =>
            {
                var path = ctx.Request.Url?.AbsolutePath ?? "/";
                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-HTTP";

                if (failPython && path == "/api/v1/analyze-audit")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 503, "{\"detail\":\"simulated outage\"}", corr);
                    return;
                }

                if (path == "/health")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, JsonSerializer.Serialize(new
                    {
                        status = "healthy",
                        process_healthy = true,
                        service = "ZU-AuditIntel",
                        air_gapped = true,
                        ollama_connected = false,
                        ollama_model_ready = false,
                        configured_model = "qwen2.5:3b",
                        available_models = Array.Empty<string>(),
                        correlation_id = corr
                    }), corr);
                    return;
                }

                if (path == "/ready")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, JsonSerializer.Serialize(new
                    {
                        status = "degraded_no_inference",
                        service_ready = true,
                        db_ready = true,
                        inference_ready = false,
                        configured_model = "qwen2.5:3b",
                        available_models = Array.Empty<string>(),
                        correlation_id = corr
                    }), corr);
                    return;
                }

                if (path == "/api/v1/analyze-audit")
                {
                    using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    var body = await sr.ReadToEndAsync();
                    using var doc = JsonDocument.Parse(body);
                    var sess = doc.RootElement.GetProperty("session_id").GetString() ?? "S";
                    var reqIdStr = doc.RootElement.GetProperty("items")[0].GetProperty("iso_requirement_id").GetString()!;
                    var json = CreateAnalyzeAuditJsonResponse(
                        sess, corr, "DEGRADED_NO_LLM", false, true,
                        new List<string> { "RULE_GUARD_NO_LLM" }, new List<string>(),
                        doc.RootElement.GetProperty("scope_snapshot_sha256").GetString(),
                        Guid.Parse(reqIdStr), "DOC-HTTP", new string('a', 64));
                    expectedCorrelationId = corr;
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, json, corr);
                }
            });

            using var baseFactory = new InMemoryApiWebApplicationFactory();
            using var factory = baseFactory.WithWebHostBuilder(b =>
            {
                b.UseSetting("AiServiceSettings:BaseUrl", pythonMock.BaseUrl);
                b.UseSetting("AiServiceSettings:ServiceToken", "test-zu-ai-service-token");
                b.UseSetting("AiServiceSettings:Enabled", "true");
                b.UseSetting("AiServiceSettings:MaxRetries", "0");
                b.UseSetting("AiServiceSettings:CircuitBreakerFailureThreshold", "5");
                b.UseSetting("AiServiceSettings:TimeoutSeconds", "10");
            });

            var db = new InMemoryIsoDbContext(baseFactory.Store);
            var (auditSvc, compliance) = (new AuditService(db, new InstitutionalCompliancePolicy()), new InstitutionalCompliancePolicy());
            _ = compliance;
            var (audit, qmId, _, _, _, _, _) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);

            var officerId = Guid.NewGuid();
            baseFactory.Store.Users.Add(new User
            {
                Id = officerId,
                Username = "qo.http",
                Email = "qo.http@zu.edu.jo",
                FullNameAr = "ضابط",
                FullNameEn = "Officer",
                IsActive = true
            });
            baseFactory.Store.UserRoleAssignments.Add(new UserRoleAssignment { UserId = officerId, RoleName = "ROLE_QUALITY_OFFICER" });
            baseFactory.Store.FixupNavigations();

            var client = factory.CreateClient();

            // 1. Unauthenticated -> 401
            var unauth = await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-status");
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

            // 2. Quality Officer -> 403 on all AI endpoints
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(officerId, "ROLE_QUALITY_OFFICER"));
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-status")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/ai-analyze", new TriggerAiAnalysisRequest())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-runs")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-drafts")).StatusCode);

            // 3. Quality Manager -> full lifecycle over real ASP.NET Core HTTP pipeline
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var statusResp = await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-status");
            Assert.Equal(HttpStatusCode.OK, statusResp.StatusCode);
            Assert.True(statusResp.Headers.Contains("X-Correlation-ID"));
            var statusDto = await statusResp.Content.ReadFromJsonAsync<AiServiceStatusDto>();
            Assert.NotNull(statusDto);
            Assert.Equal("DEGRADED_NO_INFERENCE", statusDto!.OperationalState);

            var analyzeResp = await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/ai-analyze", new TriggerAiAnalysisRequest());
            Assert.Equal(HttpStatusCode.OK, analyzeResp.StatusCode);
            Assert.True(analyzeResp.Headers.TryGetValues("X-Correlation-ID", out var corrValues));
            Assert.Equal(expectedCorrelationId, corrValues!.Single());

            var bundle = await analyzeResp.Content.ReadFromJsonAsync<AiAuditDraftBundleDto>();
            Assert.NotNull(bundle);
            Assert.Single(bundle!.Drafts);
            var draftId = bundle.Drafts[0].DraftId;
            var runId = bundle.RunId!.Value;

            // History & run-scoped draft endpoints
            var runsResp = await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-runs");
            Assert.Equal(HttpStatusCode.OK, runsResp.StatusCode);
            var runs = await runsResp.Content.ReadFromJsonAsync<List<AiAnalysisRunSummaryDto>>();
            Assert.Single(runs!);

            var specificRunResp = await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-runs/{runId}");
            Assert.Equal(HttpStatusCode.OK, specificRunResp.StatusCode);

            var draftsQueryResp = await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-drafts?runId={runId}");
            Assert.Equal(HttpStatusCode.OK, draftsQueryResp.StatusCode);

            // Bad decision (Reject without reason) -> 400 BadRequest
            var badDecResp = await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/ai-drafts/{draftId}/decision", new QmDraftDecisionRequest
            {
                Decision = "Reject"
            });
            Assert.Equal(HttpStatusCode.BadRequest, badDecResp.StatusCode);

            // EditAndAccept + Promote -> 200 OK + 2 decision history records
            var goodDecResp = await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/ai-drafts/{draftId}/decision", new QmDraftDecisionRequest
            {
                Decision = "EditAndAccept",
                EditedSummaryAr = "نص مراجع ومعتمد رسمياً",
                OverrideReason = "اعتماد الصياغة الرسمية",
                RecordFormalFinding = true
            });
            Assert.Equal(HttpStatusCode.OK, goodDecResp.StatusCode);

            var decHistResp = await client.GetAsync($"/api/v1/audits/{audit.Id}/ai-drafts/{draftId}/decisions");
            Assert.Equal(HttpStatusCode.OK, decHistResp.StatusCode);
            var decHist = await decHistResp.Content.ReadFromJsonAsync<List<AiDraftReviewDecisionDto>>();
            Assert.Equal(2, decHist!.Count);

            // 4. Simulated Python outage -> 503 ServiceUnavailable + X-Correlation-ID + persisted failed run in GET ai-runs
            failPython = true;
            var failResp = await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/ai-analyze", new TriggerAiAnalysisRequest());
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failResp.StatusCode);
            Assert.True(failResp.Headers.Contains("X-Correlation-ID"));
            var errDto = await failResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.Equal("AI_SERVICE_UNAVAILABLE", errDto!.ErrorCode);

            var runsAfterFail = await client.GetFromJsonAsync<List<AiAnalysisRunSummaryDto>>($"/api/v1/audits/{audit.Id}/ai-runs");
            Assert.Equal(2, runsAfterFail!.Count);
            Assert.Equal("SERVICE_UNAVAILABLE", runsAfterFail[0].ExecutionStatus);

            // 5. Closed audit -> 409 Conflict
            baseFactory.Store.Audits.Single(a => a.Id == audit.Id).CurrentStatus = "Closed";
            var closedResp = await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/ai-analyze", new TriggerAiAnalysisRequest());
            Assert.Equal(HttpStatusCode.Conflict, closedResp.StatusCode);
        }

        [Fact]
        public void StaticSqlVerification_Dev06MigrationsPreserveInvariants_And_V14_1_PostflightRemainsUntouched()
        {
            var repoRoot = LocateIsoRepoRoot();
            var migrationsDir = Path.Combine(repoRoot, "database", "migrations");

            var dev06Up = Path.Combine(migrationsDir, "DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql");
            var dev06Down = Path.Combine(migrationsDir, "DEV06_V1_AI_ADVISORY_TRACEABILITY_ROLLBACK.sql");
            var v14Postflight = Path.Combine(migrationsDir, "V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql");

            Assert.True(File.Exists(dev06Up));
            Assert.True(File.Exists(dev06Down));
            Assert.True(File.Exists(v14Postflight));

            var upSql = File.ReadAllText(dev06Up, Encoding.UTF8);
            var downSql = File.ReadAllText(dev06Down, Encoding.UTF8);
            var postflightSql = File.ReadAllText(v14Postflight, Encoding.UTF8);

            // DEV-06 ordering warning & tables
            Assert.Contains("V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql", upSql);
            Assert.Contains("DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql", upSql);
            Assert.Contains("CREATE TABLE IF NOT EXISTS public.ai_analysis_runs", upSql);
            Assert.Contains("CREATE TABLE IF NOT EXISTS public.ai_analysis_run_evidence_versions", upSql);
            Assert.Contains("CREATE TABLE IF NOT EXISTS public.ai_finding_drafts", upSql);
            Assert.Contains("CREATE TABLE IF NOT EXISTS public.ai_agent_traces", upSql);
            Assert.Contains("CREATE TABLE IF NOT EXISTS public.ai_draft_review_decisions", upSql);

            // Safety constraints & trigger immutability
            Assert.Contains("ON DELETE RESTRICT", upSql);
            Assert.Contains("CHECK (advisory_only = TRUE)", upSql);
            Assert.Contains("SET search_path = pg_catalog, pg_temp", upSql);
            Assert.Contains("fn_ai_block_destructive_delete", upSql);
            Assert.Contains("fn_ai_append_only_guard", upSql);
            Assert.Contains("fn_ai_finding_draft_preserve_ai_origin", upSql);

            // Rollback safety guard
            Assert.Contains("ROLLBACK_ABORTED_NON_EMPTY_TABLES", downSql);
            Assert.Contains("DROP TABLE IF EXISTS public.ai_draft_review_decisions", downSql);
            Assert.Contains("DROP TABLE IF EXISTS public.ai_analysis_runs", downSql);

            // Existing V14.1 postflight file retains anchored scanner SHA-256 regex & POST-ASSERT-02
            Assert.Contains("POST-ASSERT-02", postflightSql);
            Assert.Contains("^[0-9a-f]{64}$", postflightSql);
        }

        [Fact]
        public async Task NetPayloadBuilder_SeparatesMetadataFromText_AndRejectsZeroOrMismatchedSha256()
        {
            var (db, auditSvc, policySvc, _, storage) = BuildCoreServices();
            var (audit, qmId, unitId, _, r1, _, _) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);

            // 1. Valid PDF
            var validPdfBytes = BuildSearchableMinimalPdf("Valid sterile protocol 2026");
            var validVer = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-VALID-01", "valid.pdf", "application/pdf", validPdfBytes);
            validVer.EvidenceDocument.Title = "Decoy PDF Title";
            validVer.RevisionReason = "Decoy Revision Reason";
            validVer.ValidationNotes = "Decoy Validation Notes";

            // 2. Zero-placeholder SHA-256
            var zeroPdfBytes = BuildSearchableMinimalPdf("Zero SHA decoy content");
            var zeroVer = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-ZERO-01", "zero_sha.pdf", "application/pdf", zeroPdfBytes);
            zeroVer.Sha256Hash = new string('0', 64);

            // 3. Mismatched SHA-256
            var mismatchPdfBytes = BuildSearchableMinimalPdf("Tampered file bytes");
            var mismatchVer = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-MISMATCH-01", "mismatch.pdf", "application/pdf", mismatchPdfBytes);
            mismatchVer.Sha256Hash = new string('f', 64);

            db.Store.FixupNavigations();

            string? capturedRequestJson = null;
            await using var server = new LoopbackTestServer(async (ctx, _) =>
            {
                if (ctx.Request.Url!.AbsolutePath == "/health")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, "{\"status\":\"healthy\",\"air_gapped\":true}");
                    return;
                }

                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-TEST";
                using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedRequestJson = await reader.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedRequestJson);
                var sessionId = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                var okJson = CreateAnalyzeAuditJsonResponse(
                    sessionId,
                    corr,
                    "DEGRADED_NO_LLM",
                    false,
                    true,
                    new List<string>(),
                    new List<string> { validVer.Id.ToString("D") },
                    audit.ScopeSnapshotSha256,
                    r1,
                    validVer.Id.ToString("D"),
                    validVer.Sha256Hash);
                await LoopbackTestServer.WriteJsonAsync(ctx, 200, okJson, corr);
            });

            var aiSettings = new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "test-zu-ai-service-token",
                ConnectTimeoutSeconds = 5,
                HealthTimeoutSeconds = 5,
                TimeoutSeconds = 30
            };
            var aiClient = CreateRealHttpAiClient(aiSettings);
            var svc = CreateAiAdvisoryService(db, aiClient, storage, policySvc, aiSettings);
            var note = "QM explicit supplemental observation 2026";
            await svc.RunAdvisoryAnalysisAsync(
                audit.Id,
                new TriggerAiAnalysisRequest { SupplementalEvidenceText = note },
                qmId);

            Assert.NotNull(capturedRequestJson);
            using var captured = JsonDocument.Parse(capturedRequestJson!);
            var evidences = captured.RootElement.GetProperty("evidences").EnumerateArray().ToList();

            var validEv = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-VALID-01");
            Assert.Equal(string.Empty, validEv.GetProperty("text").GetString());
            Assert.False(string.IsNullOrWhiteSpace(validEv.GetProperty("content_base64").GetString()));
            Assert.Equal("Decoy PDF Title", validEv.GetProperty("metadata").GetProperty("title").GetString());
            Assert.Equal("Base64File", validEv.GetProperty("metadata").GetProperty("transmission_mode").GetString());

            var zeroEv = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-ZERO-01");
            Assert.Equal(string.Empty, zeroEv.GetProperty("text").GetString());
            Assert.Equal(JsonValueKind.Null, zeroEv.GetProperty("content_base64").ValueKind);
            Assert.Equal(string.Empty, zeroEv.GetProperty("sha256_hash").GetString());
            Assert.Equal("Skipped", zeroEv.GetProperty("metadata").GetProperty("transmission_mode").GetString());

            var mismatchEv = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-MISMATCH-01");
            Assert.Equal(string.Empty, mismatchEv.GetProperty("text").GetString());
            Assert.Equal(JsonValueKind.Null, mismatchEv.GetProperty("content_base64").ValueKind);
            Assert.Equal("Skipped", mismatchEv.GetProperty("metadata").GetProperty("transmission_mode").GetString());

            var suppEv = evidences.Single(e => e.GetProperty("document_code").GetString() == "QM-NOTE");
            Assert.Equal(note, suppEv.GetProperty("text").GetString());
            var expectedNoteSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(note))).ToLowerInvariant();
            Assert.Equal(expectedNoteSha, suppEv.GetProperty("sha256_hash").GetString());
        }

        [Fact]
        public async Task NetToPythonAiService_EndToEnd_ScannedPdfAndMetadataOnlyNeverBecomeVerifiedCitations()
        {
            var repoRoot = LocateIsoRepoRoot();
            var aiServiceDir = Path.Combine(repoRoot, "ai-service");
            var (pythonExe, pythonPrefixArgs) = ResolvePythonInterpreter(aiServiceDir);

            var port = GetFreeLoopbackPort();
            var baseUrl = $"http://127.0.0.1:{port}";
            var tempSqlitePath = Path.Combine(_tempRoot, "mas_provenance_e2e.db");

            var apiArgs = string.IsNullOrEmpty(pythonPrefixArgs)
                ? $"-m src.api --host 127.0.0.1 --port {port}"
                : $"{pythonPrefixArgs} -m src.api --host 127.0.0.1 --port {port}";
            var psi = new ProcessStartInfo
            {
                FileName = pythonExe,
                Arguments = apiArgs,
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
            psi.Environment["ZU_DB_PATH"] = tempSqlitePath;
            psi.Environment["ZU_AI_SERVICE_TOKEN"] = "test-zu-ai-service-token";

            using var proc = new Process { StartInfo = psi };
            Assert.True(proc.Start(), "Failed to start ai-service FastAPI subprocess.");

            try
            {
                using (var probeHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                {
                    var ready = false;
                    var deadline = DateTime.UtcNow.AddSeconds(20);
                    while (DateTime.UtcNow < deadline && !proc.HasExited)
                    {
                        try
                        {
                            var resp = await probeHttp.GetAsync($"{baseUrl}/health");
                            if (resp.IsSuccessStatusCode)
                            {
                                ready = true;
                                break;
                            }
                        }
                        catch { }
                        await Task.Delay(250);
                    }
                    Assert.True(ready, "ai-service FastAPI did not become healthy in time.");
                }

                var (db, auditSvc, policySvc, _, storage) = BuildCoreServices();
                var (audit, qmId, unitId, _, r1, _, _) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);

                // Minimal blank PDF (0 text streams -> OCR_REQUIRED) with decoy metadata matching criterion keywords
                const string blankPdfAscii =
                    "%PDF-1.4\n" +
                    "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n" +
                    "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n" +
                    "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >> endobj\n" +
                    "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n0000000115 00000 n \n" +
                    "trailer << /Size 4 /Root 1 0 R >>\nstartxref\n190\n%%EOF\n";
                var scannedBytes = Encoding.ASCII.GetBytes(blankPdfAscii);

                var scanVer = await AddEvidenceVersionAsync(
                    db, storage, unitId, audit.Id, r1, qmId, "EV-SCAN-DECOY", "decoy_infection_control_scan.pdf",
                    "application/pdf", scannedBytes);
                scanVer.EvidenceDocument.Title = "ضبط العدوى والسلامة المهنية في المركز الصحي";
                scanVer.RevisionReason = "ضبط العدوى والسلامة المهنية في المركز الصحي";
                scanVer.ValidationNotes = "ضبط العدوى والسلامة المهنية في المركز الصحي";

                // Also add a zero-SHA file that must be skipped by .NET
                var zeroBytes = BuildSearchableMinimalPdf("Should never be trusted due to zero SHA");
                var zeroVer = await AddEvidenceVersionAsync(
                    db, storage, unitId, audit.Id, r1, qmId, "EV-ZERO-E2E", "zero_e2e.pdf",
                    "application/pdf", zeroBytes);
                zeroVer.Sha256Hash = new string('0', 64);

                db.Store.FixupNavigations();

                var aiSettings = new AiServiceSettings
                {
                    Enabled = true,
                    BaseUrl = baseUrl,
                    ServiceToken = "test-zu-ai-service-token",
                    ConnectTimeoutSeconds = 5,
                    HealthTimeoutSeconds = 5,
                    TimeoutSeconds = 60
                };
                var aiClient = CreateRealHttpAiClient(aiSettings);
                var svc = CreateAiAdvisoryService(db, aiClient, storage, policySvc, aiSettings);
                var result = await svc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);

                Assert.NotNull(result);
                Assert.Equal("DEGRADED_NO_LLM", result.ExecutionStatus);
                Assert.Contains(result.ExtractionWarnings, w => w.Contains("OCR", StringComparison.OrdinalIgnoreCase));
                Assert.Contains(result.ExtractionWarnings, w => w.Contains("SHA-256", StringComparison.OrdinalIgnoreCase));
                Assert.All(result.Drafts, d =>
                {
                    Assert.Empty(d.MatchedLocators);
                    Assert.NotEqual("COMPLIANT", d.AiConclusionCategory);
                });
            }
            finally
            {
                if (!proc.HasExited)
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                }
            }
        }

        [Fact]
        public async Task AiAdvisory_EvidenceTransmission_AllowsOnlyPdfDocxTxt_AndKeepsUnsupportedFormatsMetadataOnly()
        {
            var (db, auditSvc, policySvc, _, storage) = BuildCoreServices();
            var (audit, qmId, unitId, _, r1, r2, _) = await SetupHealthCenterAuditInAssessmentAsync(db, auditSvc);

            var pdfVer = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-ALLOW-PDF", "policy.pdf", "application/pdf",
                BuildSearchableMinimalPdf("Allowed PDF evidence"));
            var docxVer = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-ALLOW-DOCX", "manual.docx",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                BuildMinimalDocx("Allowed DOCX evidence"));
            var txtVer = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-ALLOW-TXT", "notes.txt", "text/plain",
                Encoding.UTF8.GetBytes("Allowed plain text evidence"));

            var unsupportedSpecs = new[]
            {
                ("EV-UNSUP-MD", "readme.md", "text/markdown", new byte[128]),
                ("EV-UNSUP-CSV", "metrics.csv", "text/csv", Encoding.UTF8.GetBytes("a,b\n1,2\n")),
                ("EV-UNSUP-JSON", "export.json", "application/json", new byte[70000]),
                ("EV-UNSUP-XML", "config.xml", "application/xml", Encoding.UTF8.GetBytes("<root/>")),
                ("EV-UNSUP-YAML", "spec.yaml", "application/yaml", Encoding.UTF8.GetBytes("k: v\n")),
                ("EV-UNSUP-YML", "spec2.yml", "application/yaml", Encoding.UTF8.GetBytes("k2: v2\n")),
                ("EV-UNSUP-LOG", "audit.log", "text/plain", Encoding.UTF8.GetBytes("2026-11-21 OK")),
                ("EV-UNSUP-PNG", "scan.png", "image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
            };

            var unsupportedVers = new List<(string Code, string Ext, EvidenceVersion Ver)>();
            foreach (var (code, filename, mime, bytes) in unsupportedSpecs)
            {
                var ver = await AddEvidenceVersionAsync(db, storage, unitId, audit.Id, r2, qmId, code, filename, mime, bytes);
                unsupportedVers.Add((code, Path.GetExtension(filename), ver));
            }

            // Verify SHA-256 verification and cumulative byte budget remain active for extractable TXT
            var tamperedTxt = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-TAMPER-TXT", "tampered.txt", "text/plain",
                Encoding.UTF8.GetBytes("tampered text content"));
            tamperedTxt.Sha256Hash = new string('a', 64);

            var secondTxtOverBudget = await AddEvidenceVersionAsync(
                db, storage, unitId, audit.Id, r1, qmId, "EV-OVER-TXT", "overbudget.txt", "text/plain",
                new byte[65500]);

            db.Store.FixupNavigations();

            string? capturedRequestJson = null;
            await using var server = new LoopbackTestServer(async (ctx, _) =>
            {
                if (ctx.Request.Url!.AbsolutePath == "/health")
                {
                    await LoopbackTestServer.WriteJsonAsync(ctx, 200, "{\"status\":\"healthy\",\"air_gapped\":true}");
                    return;
                }

                var corr = ctx.Request.Headers["X-Correlation-ID"] ?? "CORR-FMT";
                using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                capturedRequestJson = await reader.ReadToEndAsync();
                using var reqDoc = JsonDocument.Parse(capturedRequestJson);
                var sessionId = reqDoc.RootElement.GetProperty("session_id").GetString() ?? "SESS";
                var okJson = CreateAnalyzeAuditJsonResponse(
                    sessionId,
                    corr,
                    "DEGRADED_NO_LLM",
                    false,
                    true,
                    new List<string>(),
                    new List<string> { pdfVer.Id.ToString("D"), docxVer.Id.ToString("D"), txtVer.Id.ToString("D") },
                    audit.ScopeSnapshotSha256,
                    r1,
                    pdfVer.Id.ToString("D"),
                    pdfVer.Sha256Hash);
                await LoopbackTestServer.WriteJsonAsync(ctx, 200, okJson, corr);
            });

            var aiSettings = new AiServiceSettings
            {
                Enabled = true,
                BaseUrl = server.BaseUrl,
                ServiceToken = "test-zu-ai-service-token",
                MaxEvidencePayloadBytes = 65536,
                MaxCumulativeEvidenceBytes = 65536,
                ConnectTimeoutSeconds = 5,
                HealthTimeoutSeconds = 5,
                TimeoutSeconds = 30
            };
            var aiClient = CreateRealHttpAiClient(aiSettings);
            var svc = CreateAiAdvisoryService(db, aiClient, storage, policySvc, aiSettings);
            var run = await svc.RunAdvisoryAnalysisAsync(audit.Id, new TriggerAiAnalysisRequest(), qmId);

            Assert.NotNull(capturedRequestJson);
            using var captured = JsonDocument.Parse(capturedRequestJson!);
            var evidences = captured.RootElement.GetProperty("evidences").EnumerateArray().ToList();

            // Eligible PDF, DOCX, and TXT must transmit content_base64 (note export.json 70KB must NOT exhaust budget)
            var evPdf = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-ALLOW-PDF");
            Assert.False(string.IsNullOrWhiteSpace(evPdf.GetProperty("content_base64").GetString()));
            Assert.Equal("Base64File", evPdf.GetProperty("metadata").GetProperty("transmission_mode").GetString());
            Assert.Equal(JsonValueKind.Null, evPdf.GetProperty("source_extraction_note").ValueKind);

            var evDocx = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-ALLOW-DOCX");
            Assert.False(string.IsNullOrWhiteSpace(evDocx.GetProperty("content_base64").GetString()));
            Assert.Equal("Base64File", evDocx.GetProperty("metadata").GetProperty("transmission_mode").GetString());
            Assert.Equal(JsonValueKind.Null, evDocx.GetProperty("source_extraction_note").ValueKind);

            var evTxt = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-ALLOW-TXT");
            Assert.False(string.IsNullOrWhiteSpace(evTxt.GetProperty("content_base64").GetString()));
            Assert.Equal("Utf8Text", evTxt.GetProperty("metadata").GetProperty("transmission_mode").GetString());
            Assert.Equal(JsonValueKind.Null, evTxt.GetProperty("source_extraction_note").ValueKind);

            // All unsupported extensions (.md/.csv/.json/.xml/.yaml/.yml/.log/.png) must remain MetadataOnly with note and null content_base64
            foreach (var (code, ext, ver) in unsupportedVers)
            {
                var ev = evidences.Single(e => e.GetProperty("document_code").GetString() == code);
                Assert.Equal(JsonValueKind.Null, ev.GetProperty("content_base64").ValueKind);
                Assert.Equal(string.Empty, ev.GetProperty("text").GetString());
                Assert.Equal("MetadataOnly", ev.GetProperty("metadata").GetProperty("transmission_mode").GetString());
                Assert.Equal(ver.Sha256Hash, ev.GetProperty("sha256_hash").GetString());
                var note = ev.GetProperty("source_extraction_note").GetString();
                Assert.Contains("غير قابل للاستخراج النصي الآلي", note);
                Assert.Contains(ext, note);

                Assert.Contains(run.EvaluatedEvidenceVersions, v =>
                    v.EvidenceVersionId == ver.Id &&
                    v.TransmissionMode == "MetadataOnly" &&
                    v.ExtractionNote == note);
            }

            // SHA-256 verification and cumulative budget checks still protect extractable TXT
            var evTamper = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-TAMPER-TXT");
            Assert.Equal(JsonValueKind.Null, evTamper.GetProperty("content_base64").ValueKind);
            Assert.Equal("Skipped", evTamper.GetProperty("metadata").GetProperty("transmission_mode").GetString());

            var evOver = evidences.Single(e => e.GetProperty("document_code").GetString() == "EV-OVER-TXT");
            Assert.Equal(JsonValueKind.Null, evOver.GetProperty("content_base64").ValueKind);
            Assert.Equal("MetadataOnly", evOver.GetProperty("metadata").GetProperty("transmission_mode").GetString());
            Assert.Contains("تجاوز حجم الملف", evOver.GetProperty("source_extraction_note").GetString());
        }
    }
}
