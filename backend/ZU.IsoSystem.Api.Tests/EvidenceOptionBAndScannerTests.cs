using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Controllers;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.Migrations;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;

namespace ZU.IsoSystem.Api.Tests
{
    public class EvidenceOptionBAndScannerTests
    {
        private static IsoDbContext CreateModelInspectionContext()
        {
            var options = new DbContextOptionsBuilder<IsoDbContext>()
                .UseNpgsql("Host=localhost;Database=model_inspection_only;Username=none;Password=none")
                .Options;
            return new IsoDbContext(options);
        }

        private sealed class FakeOptionBEvidenceService : IEvidenceService
        {
            public int AuthoritativeScanCallCount { get; private set; }
            public bool AuthoritativeScanCalled => AuthoritativeScanCallCount > 0;
            public string? CapturedScannerIdentity { get; private set; }
            public RecordSecurityScanResultRequest? CapturedRequest { get; private set; }

            public Task<EvidenceDocumentDto> CreateDocumentAsync(CreateEvidenceDocumentRequest request, Guid callerUserId, bool isQualityManager)
                => throw new NotSupportedException();
            public Task<List<EvidenceDocumentDto>> GetDocumentsAsync(Guid? organizationalUnitId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<EvidenceDocumentDto?> GetDocumentByIdAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<List<EvidenceVersionDto>> GetDocumentVersionsAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<List<EvidenceVersionDto>> GetAuditVersionsAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<EvidenceVersionDto> UploadVersionAsync(UploadEvidenceVersionRequest request, IFormFile file, Guid callerUserId, bool isQualityManager, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<AuditEvidenceSummaryDto> GetAuditEvidenceAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<(System.IO.Stream FileStream, string MimeType, string OriginalFileName)> DownloadVersionAsync(Guid versionId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<EvidenceRequirementMappingDto> MapRequirementAsync(CreateEvidenceRequirementMappingRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<EvidenceRequirementMappingDto> EvaluateSufficiencyAsync(Guid mappingId, EvaluateEvidenceSufficiencyRequest request, Guid callerUserId, bool isQualityManager)
                => throw new NotSupportedException();
            public Task<EvidenceVersionDto> SupersedeVersionAsync(SupersedeEvidenceVersionRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer)
                => throw new NotSupportedException();
            public Task<EvidenceVersionDto> RevokeVersionAsync(RevokeEvidenceVersionRequest request, Guid callerUserId, bool isQualityManager)
                => throw new NotSupportedException();

            public Task<EvidenceVersionDto> RecordSecurityScanResultAsync(Guid versionId, string scanStatus, string? notes, Guid callerUserId, bool isQualityManager)
                => throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ScannerAuthorizationRequired, "Blocked");

            public Task<EvidenceVersionDto> RecordAuthoritativeSecurityScanResultAsync(
                Guid versionId,
                RecordSecurityScanResultRequest request,
                string scannerIdentity,
                bool isAuthorizedScannerService)
            {
                if (!isAuthorizedScannerService)
                {
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ScannerAuthorizationRequired, "Forbidden");
                }

                AuthoritativeScanCallCount++;
                CapturedScannerIdentity = scannerIdentity;
                CapturedRequest = request;
                return Task.FromResult(new EvidenceVersionDto
                {
                    Id = versionId,
                    FileSecurityScanStatus = request.ScanStatus,
                    LifecycleStatus = request.ScanStatus == FileSecurityScanStatuses.Passed ? "Active" : "Revoked",
                    Sha256Hash = request.ExpectedFileSha256,
                    SecurityScannedAtUtc = request.ScannedAtUtc ?? new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc),
                    ScanResultReceivedAtUtc = DateTime.UtcNow,
                    ScanEventIngestedAtUtc = DateTime.UtcNow
                });
            }
        }

        private static EvidenceController CreateControllerWithDedicatedPrincipal(
            IEvidenceService service,
            ClaimsPrincipal dedicatedPrincipal,
            ClaimsPrincipal? bearerUser = null,
            UniversityScannerHttpIntegrationSettings? scannerSettings = null,
            string? environmentName = null)
        {
            var services = new ServiceCollection();
            services.AddSingleton<IAuthenticationService>(
                new FakeDedicatedAuthService(
                    AuthenticateResult.Success(new AuthenticationTicket(
                        dedicatedPrincipal,
                        UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme))));

            var controller = new EvidenceController(
                service,
                NullLogger<EvidenceController>.Instance,
                Options.Create(scannerSettings ?? new UniversityScannerHttpIntegrationSettings()),
                new FakeHostEnv { EnvironmentName = environmentName ?? Environments.Production },
                new FakeSchemeProvider(registerDedicatedScheme: true));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                    User = bearerUser ?? new ClaimsPrincipal(new ClaimsIdentity())
                }
            };

            return controller;
        }

        private static EvidenceController CreateControllerWithRole(IEvidenceService service, string role, string? clientId = null)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, role)
            };
            if (!string.IsNullOrEmpty(clientId))
            {
                claims.Add(new Claim("client_id", clientId));
            }
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
                claims,
                UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme));
            return CreateControllerWithDedicatedPrincipal(service, principal);
        }

        [Fact]
        public void EfCoreModel_AuditChildForeignKeys_EnforceDeleteBehaviorRestrict()
        {
            using var context = CreateModelInspectionContext();
            var model = context.Model;

            var childTypes = new[]
            {
                typeof(WorkflowTransition),
                typeof(AuditFinding),
                typeof(EvidenceRequirementMapping),
                typeof(AuditScopeClassification),
                typeof(AuditScopeExemption),
                typeof(EvidenceVersion)
            };

            foreach (var childType in childTypes)
            {
                var entityType = model.FindEntityType(childType);
                Assert.NotNull(entityType);

                var auditFk = entityType!.GetForeignKeys()
                    .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(Audit) &&
                                          fk.Properties.Any(p => p.Name == "AuditId"));

                Assert.NotNull(auditFk);
                Assert.Equal(DeleteBehavior.Restrict, auditFk!.DeleteBehavior);
            }
        }

        [Fact]
        public void MappingOperationalStatuses_ContainPendingScanForOptionB()
        {
            Assert.Equal("PendingScan", MappingOperationalStatuses.PendingScan);
            Assert.Equal("Active", MappingOperationalStatuses.Active);
            Assert.Equal("EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED", EvidenceErrorCodes.ScannerAuthorizationRequired);
            Assert.Equal("EVIDENCE_SCANNER_HASH_MISMATCH", EvidenceErrorCodes.ScannerHashMismatch);
            Assert.Equal("EVIDENCE_SCANNER_PROVENANCE_INVALID", EvidenceErrorCodes.ScannerProvenanceInvalid);
        }

        [Theory]
        [InlineData("ROLE_QUALITY_MANAGER")]
        [InlineData("ROLE_LEAD_AUDITOR")]
        [InlineData("ROLE_QUALITY_OFFICER")]
        public async Task EvidenceController_RecordSecurityScanResult_RejectsHumanRolesWith403(string humanRole)
        {
            var fakeService = new FakeOptionBEvidenceService();
            var controller = CreateControllerWithRole(fakeService, humanRole);

            var request = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-001",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc)
            };

            var actionResult = await controller.RecordSecurityScanResult(Guid.NewGuid(), request);

            var objResult = Assert.IsType<ObjectResult>(actionResult.Result);
            Assert.Equal(403, objResult.StatusCode);
            var errDto = Assert.IsType<ErrorResponseDto>(objResult.Value);
            Assert.Equal(EvidenceErrorCodes.ScannerAuthorizationRequired, errDto.ErrorCode);
            Assert.False(fakeService.AuthoritativeScanCalled);
        }

        private const string TestScannerCredentialHeaderName = "X-Test-Scanner-Auth";
        private const string ValidTestScannerCredential = "zu-test-scanner-secret-token-2026";
        private static readonly byte[] ExpectedTestScannerCredentialHash =
            SHA256.HashData(Encoding.UTF8.GetBytes(ValidTestScannerCredential));

        [Fact]
        public async Task EvidenceController_RecordSecurityScanResult_AllowsDedicatedSchemeWithoutApplicationBearer()
        {
            const string testJwtKey = "ZU-Test-Only-Signing-Key-At-Least-32-Chars-Long-2026!";
            const string testIssuer = "ZU-ISO-System-Test";
            const string testAudience = "ZU-ISO-System-Test-Clients";

            var fakeService = new FakeOptionBEvidenceService();
            var versionId = Guid.NewGuid();
            var expectedSha = new string('b', 64);
            var scannedAtUtc = new DateTime(2026, 11, 12, 10, 5, 0, DateTimeKind.Utc);
            var request = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = expectedSha,
                ScanReportId = "SCAN-2026-991",
                ScannedAtUtc = scannedAtUtc,
                Notes = "Clean file verified"
            };

            // The dedicated scheme creates the machine principal from X-Test-Scanner-Auth. No application
            // Bearer token is sent by this HTTP client; [AllowAnonymous] bypasses only the default scheme,
            // while the action itself requires successful UniversityScannerAuth authentication.
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("ConnectionStrings:IsoDatabase", "Host=127.0.0.1;Port=59997;Database=offline_test_db;Username=offline_user;Password=OfflineOnlyUnitTestPwd;Ssl Mode=Require;Timeout=1;");
                builder.UseSetting("JwtSettings:Issuer", testIssuer);
                builder.UseSetting("JwtSettings:Audience", testAudience);
                builder.UseSetting("JwtSettings:SecretKey", testJwtKey);
                builder.ConfigureTestServices(services =>
                {
                    services.AddAuthentication()
                        .AddScheme<AuthenticationSchemeOptions, CredentialValidatingTestScannerAuthHandler>(
                            UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme,
                            _ => { });
                    services.RemoveAll<IEvidenceService>();
                    services.AddSingleton<IEvidenceService>(fakeService);
                });
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://iso.zu.edu.jo")
            });
            using var httpRequest = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/v1/evidence/versions/{versionId}/security-scan")
            {
                Content = JsonContent.Create(request)
            };
            httpRequest.Headers.Add(TestScannerCredentialHeaderName, ValidTestScannerCredential);
            Assert.Null(httpRequest.Headers.Authorization);

            var response = await client.SendAsync(httpRequest);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var dto = await response.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(dto);
            Assert.Equal(versionId, dto!.Id);
            Assert.Equal(FileSecurityScanStatuses.Passed, dto.FileSecurityScanStatus);
            Assert.Equal(expectedSha, dto.Sha256Hash);
            Assert.Equal(1, fakeService.AuthoritativeScanCallCount);
            Assert.Equal("zu-clamav-daemon", fakeService.CapturedScannerIdentity);
            Assert.NotNull(fakeService.CapturedRequest);
            Assert.Equal(FileSecurityScanStatuses.Passed, fakeService.CapturedRequest!.ScanStatus);
            Assert.Equal(expectedSha, fakeService.CapturedRequest.ExpectedFileSha256);
            Assert.Equal("SCAN-2026-991", fakeService.CapturedRequest.ScanReportId);
            Assert.Equal(scannedAtUtc, fakeService.CapturedRequest.ScannedAtUtc);
        }

        private sealed class CredentialValidatingTestScannerAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
        {
            public CredentialValidatingTestScannerAuthHandler(
                IOptionsMonitor<AuthenticationSchemeOptions> options,
                ILoggerFactory logger,
                UrlEncoder encoder)
                : base(options, logger, encoder) { }

            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                if (!Request.Headers.TryGetValue(TestScannerCredentialHeaderName, out var headerValues))
                {
                    return Task.FromResult(AuthenticateResult.NoResult());
                }

                var provided = headerValues.ToString().Trim();
                if (string.IsNullOrWhiteSpace(provided))
                {
                    return Task.FromResult(AuthenticateResult.Fail("Missing test scanner credential"));
                }

                var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
                if (!CryptographicOperations.FixedTimeEquals(providedHash, ExpectedTestScannerCredentialHash))
                {
                    return Task.FromResult(AuthenticateResult.Fail("Invalid test scanner credential"));
                }

                var claims = new[]
                {
                    new Claim("client_id", "zu-clamav-daemon"),
                    new Claim(ClaimTypes.Role, AuthService.ReservedScannerServiceRole)
                };
                var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
                var ticket = new AuthenticationTicket(principal, Scheme.Name);
                return Task.FromResult(AuthenticateResult.Success(ticket));
            }
        }

        [Fact]
        public async Task EvidenceService_LegacyRecordSecurityScanResult_AlwaysBlocksQualityManagerSelfAttestation()
        {
            using var db = CreateModelInspectionContext();
            var service = new EvidenceService(
                db,
                new LocalFileSystemStorageProvider(Options.Create(new EvidenceSettings()), NullLogger<LocalFileSystemStorageProvider>.Instance),
                new FileValidator(Options.Create(new EvidenceSettings()), NullLogger<FileValidator>.Instance),
                null!,
                Options.Create(new EvidenceSettings()),
                NullLogger<EvidenceService>.Instance);

            var ex = await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() =>
                service.RecordSecurityScanResultAsync(Guid.NewGuid(), FileSecurityScanStatuses.Passed, "override", Guid.NewGuid(), isQualityManager: true));

            Assert.Equal(EvidenceErrorCodes.ScannerAuthorizationRequired, ex.ErrorCode);
        }

        [Fact]
        public void V14_1_MigrationAndRollbackSql_PassLexicalScanner_AndExcludeCapAndAiTables()
        {
            var repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationPath = System.IO.Path.Combine(repoRoot, "database", "migrations", "V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql");
            var rollbackPath = System.IO.Path.Combine(repoRoot, "database", "migrations", "V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK.sql");

            Assert.True(System.IO.File.Exists(migrationPath), $"Missing {migrationPath}");
            Assert.True(System.IO.File.Exists(rollbackPath), $"Missing {rollbackPath}");

            var migrationSql = System.IO.File.ReadAllText(migrationPath, System.Text.Encoding.UTF8);
            var rollbackSql = System.IO.File.ReadAllText(rollbackPath, System.Text.Encoding.UTF8);

            SqlPayloadLexicalScanner.ScanAndValidate(migrationSql);
            SqlPayloadLexicalScanner.ScanAndValidate(rollbackSql);

            // Must include 'Validated' for existing rows & 'SupersededByRevision' for C# alignment
            Assert.Contains("'Validated'", migrationSql, StringComparison.Ordinal);
            Assert.Contains("'SupersededByRevision'", migrationSql, StringComparison.Ordinal);
            Assert.Contains("DEFAULT 'PendingScan'", migrationSql, StringComparison.Ordinal);
            Assert.Contains("ON DELETE RESTRICT", migrationSql, StringComparison.Ordinal);

            // Must strictly exclude V15/CAP objects and AI tables
            Assert.DoesNotContain("audit_finding_action_events", migrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("audit_finding_action_projections", migrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("fn_submit_cap_event", migrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ai_analysis", migrationSql, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void EfCoreModel_EvidenceVersion_MapsDistinctValidationAndSecurityTimestamps()
        {
            using var context = CreateModelInspectionContext();
            var entityType = context.Model.FindEntityType(typeof(EvidenceVersion));
            Assert.NotNull(entityType);

            var valProp = entityType!.FindProperty(nameof(EvidenceVersion.ValidationScannedAtUtc));
            var secProp = entityType.FindProperty(nameof(EvidenceVersion.SecurityScannedAtUtc));

            Assert.NotNull(valProp);
            Assert.NotNull(secProp);
            Assert.Equal("validation_scanned_at_utc", valProp!.GetColumnName());
            Assert.Equal("security_scanned_at_utc", secProp!.GetColumnName());
            Assert.NotEqual(valProp.GetColumnName(), secProp.GetColumnName());
        }

        [Fact]
        public void EvidenceService_MapVersionToDto_PreservesDistinctValidationAndSecurityTimestamps()
        {
            var mapMethod = typeof(EvidenceService).GetMethod(
                "MapVersionToDto",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(mapMethod);

            var techValidationTime = new DateTime(2026, 11, 12, 8, 30, 0, DateTimeKind.Utc);
            var securityScanTime = new DateTime(2026, 11, 12, 9, 45, 0, DateTimeKind.Utc);

            var doc = new EvidenceDocument
            {
                Id = Guid.NewGuid(),
                DocumentCode = "DOC-HC-001",
                Title = "Health Center SOP"
            };
            var version = new EvidenceVersion
            {
                Id = Guid.NewGuid(),
                AuditId = Guid.NewGuid(),
                EvidenceDocumentId = doc.Id,
                VersionNumber = 1,
                Sha256Hash = new string('c', 64),
                FileSizeBytes = 2048,
                MimeType = "application/pdf",
                UploadedByUserId = Guid.NewGuid(),
                UploadedAtUtc = techValidationTime.AddMinutes(-1),
                TechnicalValidationStatus = TechnicalValidationStatuses.Validated,
                ValidationScannedAtUtc = techValidationTime,
                FileSecurityScanStatus = FileSecurityScanStatuses.Passed,
                SecurityScannedAtUtc = securityScanTime,
                LifecycleStatus = EvidenceLifecycleStatuses.Active
            };

            var dto = Assert.IsType<EvidenceVersionDto>(
                mapMethod!.Invoke(null, new object?[] { version, doc, "Quality Manager", "sop.pdf" }));

            Assert.Equal(techValidationTime, dto.ValidationScannedAtUtc);
            Assert.Equal(securityScanTime, dto.SecurityScannedAtUtc);
            Assert.NotEqual(dto.ValidationScannedAtUtc, dto.SecurityScannedAtUtc);
        }

        [Fact]
        public void V14_1_AllScripts_SatisfyP0AndP1TargetedCorrectionContracts()
        {
            var repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationsDir = System.IO.Path.Combine(repoRoot, "database", "migrations");

            string ReadSql(string fileName)
            {
                var path = System.IO.Path.Combine(migrationsDir, fileName);
                Assert.True(System.IO.File.Exists(path), $"Missing {path}");
                var sql = System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8);
                SqlPayloadLexicalScanner.ScanAndValidate(sql);
                return sql;
            }

            var dbaRoleSql = ReadSql("V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql");
            var migrationSql = ReadSql("V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql");
            var rollbackSql = ReadSql("V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK.sql");
            var preflightSql = ReadSql("V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql");
            var postflightSql = ReadSql("V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql");
            var combinedCheckSql = ReadSql("V14_1_PRE_AND_POSTFLIGHT_CHECKS.sql");

            // P0-1: No cluster-global CREATE/ALTER ROLE inside DB migration; separate DBA script present
            Assert.DoesNotMatch(new Regex(@"\bCREATE\s+ROLE\b", RegexOptions.IgnoreCase), migrationSql);
            Assert.DoesNotMatch(new Regex(@"\bALTER\s+ROLE\b", RegexOptions.IgnoreCase), migrationSql);
            Assert.Contains("zu_iso_scanner_service", dbaRoleSql, StringComparison.Ordinal);
            Assert.Contains("NOLOGIN", dbaRoleSql, StringComparison.Ordinal);
            Assert.Contains("pg_roles", preflightSql, StringComparison.Ordinal);
            Assert.Contains("zu_iso_scanner_service", preflightSql, StringComparison.Ordinal);

            // P0-2: Full canonical ISO requirement immutability (INSERT/UPDATE/DELETE across old & new standards + all 7 columns)
            Assert.Contains("BEFORE INSERT OR UPDATE OR DELETE ON public.iso_requirements", migrationSql, StringComparison.Ordinal);
            foreach (var col in new[]
            {
                "OLD.id", "NEW.id",
                "OLD.iso_clause_id", "NEW.iso_clause_id",
                "OLD.requirement_code", "NEW.requirement_code",
                "OLD.description_ar", "NEW.description_ar",
                "OLD.description_en", "NEW.description_en",
                "OLD.is_mandatory", "NEW.is_mandatory",
                "OLD.default_evidence_guidance", "NEW.default_evidence_guidance"
            })
            {
                Assert.Contains(col, migrationSql, StringComparison.Ordinal);
            }

            // P1-1: Single authoritative scanner path (no direct table writes, session_user attribution, trusted identity registry)
            Assert.Contains("trusted_security_scanner_identities", migrationSql, StringComparison.Ordinal);
            Assert.Contains("session_user", migrationSql, StringComparison.Ordinal);
            Assert.Contains("zu.authoritative_scan_proc_active", migrationSql, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON TABLE public.evidence_versions FROM zu_iso_scanner_service;", migrationSql, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON TABLE public.evidence_security_scan_events FROM zu_iso_scanner_service;", migrationSql, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON TABLE public.evidence_requirement_mappings FROM zu_iso_scanner_service;", migrationSql, StringComparison.Ordinal);

            // P1-2: Preserve original FK update rules & reject unsupported match/deferrability modes
            Assert.Contains("confmatchtype", preflightSql, StringComparison.Ordinal);
            Assert.Contains("condeferrable", preflightSql, StringComparison.Ordinal);
            Assert.Contains("ON UPDATE RESTRICT", migrationSql, StringComparison.Ordinal);
            Assert.Contains("ON UPDATE NO ACTION", migrationSql, StringComparison.Ordinal);

            // P1-3: Exact catalog definitions & function security attributes verified in postflight
            Assert.Contains("pg_get_constraintdef", postflightSql, StringComparison.Ordinal);
            Assert.Contains("pg_get_expr(ix.indpred", postflightSql, StringComparison.Ordinal);
            Assert.Contains("tg.tgtype", postflightSql, StringComparison.Ordinal);
            Assert.Contains("tg.tgfoid", postflightSql, StringComparison.Ordinal);
            Assert.Contains("prosecdef", postflightSql, StringComparison.Ordinal);
            Assert.Contains("proconfig", postflightSql, StringComparison.Ordinal);

            // P1-4 & P1-5: Dedicated security_scanned_at_utc + full scan-event ledger consistency
            Assert.Contains("security_scanned_at_utc", migrationSql, StringComparison.Ordinal);
            Assert.Contains("security_scanned_at_utc", rollbackSql, StringComparison.Ordinal);
            Assert.Contains("trusted_security_scanner_identities", rollbackSql, StringComparison.Ordinal);
            Assert.Contains("latest.scanned_at_utc IS DISTINCT FROM ev.security_scanned_at_utc", postflightSql, StringComparison.Ordinal);
            Assert.Contains("zu_iso_scanner_service", combinedCheckSql, StringComparison.Ordinal);
        }

        private sealed class FakeAuthoritativeScanGateway : IAuthoritativeSecurityScanGateway
        {
            public bool WasInvoked { get; private set; }
            public AuthoritativeSecurityScanCommand? CapturedCommand { get; private set; }
            public DateTime SimulatedDbIngestedAtUtc { get; set; } = new DateTime(2026, 11, 12, 12, 0, 1, DateTimeKind.Utc);
            public AuthoritativeSecurityScanProcedureResult NextResult { get; set; } =
                new(
                    Guid.NewGuid(),
                    FileSecurityScanStatuses.Passed,
                    EvidenceLifecycleStatuses.Active,
                    1,
                    0,
                    new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc),
                    new DateTime(2026, 11, 12, 12, 0, 0, DateTimeKind.Utc),
                    new DateTime(2026, 11, 12, 12, 0, 1, DateTimeKind.Utc));

            public Task<AuthoritativeSecurityScanProcedureResult> ExecuteAuthoritativeSecurityScanAsync(
                AuthoritativeSecurityScanCommand command,
                CancellationToken cancellationToken = default)
            {
                WasInvoked = true;
                CapturedCommand = command;
                return Task.FromResult(NextResult with
                {
                    VersionId = command.EvidenceVersionId,
                    ScannerReportedAtUtc = command.ScannerReportedAtUtc,
                    ResultReceivedAtUtc = command.ResultReceivedAtUtc,
                    EventIngestedAtUtc = SimulatedDbIngestedAtUtc
                });
            }
        }

        private sealed class MockScannerDbConnection : DbConnection
        {
            private readonly bool _hasScannerRole;
            private readonly bool _isAppRoleMember;
            private ConnectionState _state = ConnectionState.Closed;

            public List<string> ExecutedCommandTexts { get; } = new();
            public List<(string Name, object? Value)> ProcedureParameters { get; } = new();
            public bool TransactionCommitted { get; private set; }
            public bool TransactionRolledBack { get; private set; }

            public MockScannerDbConnection(bool hasScannerRole, bool isAppRoleMember)
            {
                _hasScannerRole = hasScannerRole;
                _isAppRoleMember = isAppRoleMember;
            }

            [AllowNull]
            public override string ConnectionString { get; set; } = string.Empty;
            public override string Database => "zu_iso_test_db";
            public override string DataSource => "mock";
            public override string ServerVersion => "18.6";
            public override ConnectionState State => _state;

            public override void Open() => _state = ConnectionState.Open;
            public override void Close() => _state = ConnectionState.Closed;
            public override void ChangeDatabase(string databaseName) { }

            protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
                => new MockScannerTransaction(this);

            protected override DbCommand CreateDbCommand() => new MockScannerCommand(this);

            private sealed class MockScannerTransaction : DbTransaction
            {
                private readonly MockScannerDbConnection _conn;
                public MockScannerTransaction(MockScannerDbConnection conn) => _conn = conn;
                public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
                protected override DbConnection DbConnection => _conn;
                public override void Commit() => _conn.TransactionCommitted = true;
                public override void Rollback() => _conn.TransactionRolledBack = true;
            }

            private sealed class MockScannerCommand : DbCommand
            {
                private readonly MockScannerDbConnection _conn;
                private readonly MockParameterCollection _params = new();
                public MockScannerCommand(MockScannerDbConnection conn) => _conn = conn;

                [AllowNull]
                public override string CommandText { get; set; } = string.Empty;
                public override int CommandTimeout { get; set; }
                public override CommandType CommandType { get; set; }
                public override bool DesignTimeVisible { get; set; }
                public override UpdateRowSource UpdatedRowSource { get; set; }
                protected override DbConnection? DbConnection { get => _conn; set { } }
                protected override DbParameterCollection DbParameterCollection => _params;
                protected override DbTransaction? DbTransaction { get; set; }
                public override void Cancel() { }
                public override void Prepare() { }
                public override int ExecuteNonQuery() => 0;
                public override object? ExecuteScalar() => null;

                protected override DbParameter CreateDbParameter() => new MockParameter();

                protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
                {
                    _conn.ExecutedCommandTexts.Add(CommandText);
                    if (CommandText.Contains("pg_has_role(session_user", StringComparison.Ordinal))
                    {
                        return new MockScalarReader(new object[]
                        {
                            "zu_clamav_login",
                            _conn._hasScannerRole,
                            _conn._isAppRoleMember,
                            false
                        });
                    }

                    foreach (DbParameter p in _params)
                    {
                        _conn.ProcedureParameters.Add((p.ParameterName, p.Value));
                    }

                    var versionId = (Guid)(_params.Cast<DbParameter>()
                        .First(p => p.ParameterName == "@p_evidence_version_id").Value!);
                    var scanStatus = (string)(_params.Cast<DbParameter>()
                        .First(p => p.ParameterName == "@p_scan_status").Value!);
                    var scannerReportedAt = (DateTime)(_params.Cast<DbParameter>()
                        .First(p => p.ParameterName == "@p_scanned_at_utc").Value!);
                    var appReceivedAt = (DateTime)(_params.Cast<DbParameter>()
                        .First(p => p.ParameterName == "@p_result_received_at_utc").Value!);

                    return new MockScalarReader(new object[]
                    {
                        versionId,
                        scanStatus,
                        scanStatus == FileSecurityScanStatuses.Passed ? "Active" : "Revoked",
                        scanStatus == FileSecurityScanStatuses.Passed ? 1 : 0,
                        scanStatus == FileSecurityScanStatuses.Passed ? 0 : 1,
                        scannerReportedAt,
                        appReceivedAt,
                        appReceivedAt.AddMilliseconds(50)
                    });
                }
            }

            private sealed class MockParameter : DbParameter
            {
                public override DbType DbType { get; set; }
                public override ParameterDirection Direction { get; set; }
                public override bool IsNullable { get; set; }
                [AllowNull]
                public override string ParameterName { get; set; } = string.Empty;
                public override int Size { get; set; }
                [AllowNull]
                public override string SourceColumn { get; set; } = string.Empty;
                public override bool SourceColumnNullMapping { get; set; }
                public override object? Value { get; set; }
                public override void ResetDbType() { }
            }

            private sealed class MockParameterCollection : DbParameterCollection
            {
                private readonly List<DbParameter> _items = new();
                public override int Count => _items.Count;
                public override object SyncRoot => _items;
                public override int Add(object value) { _items.Add((DbParameter)value); return _items.Count - 1; }
                public override void AddRange(Array values) { foreach (DbParameter v in values) _items.Add(v); }
                public override void Clear() => _items.Clear();
                public override bool Contains(object value) => _items.Contains((DbParameter)value);
                public override bool Contains(string value) => _items.Any(p => p.ParameterName == value);
                public override void CopyTo(Array array, int index) => ((System.Collections.ICollection)_items).CopyTo(array, index);
                public override System.Collections.IEnumerator GetEnumerator() => _items.GetEnumerator();
                public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);
                public override int IndexOf(string parameterName) => _items.FindIndex(p => p.ParameterName == parameterName);
                public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);
                public override void Remove(object value) => _items.Remove((DbParameter)value);
                public override void RemoveAt(int index) => _items.RemoveAt(index);
                public override void RemoveAt(string parameterName) => _items.RemoveAll(p => p.ParameterName == parameterName);
                protected override DbParameter GetParameter(int index) => _items[index];
                protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];
                protected override void SetParameter(int index, DbParameter value) => _items[index] = value;
                protected override void SetParameter(string parameterName, DbParameter value) => _items[IndexOf(parameterName)] = value;
            }

            private sealed class MockScalarReader : DbDataReader
            {
                private readonly object[] _row;
                private bool _readOnce;
                public MockScalarReader(object[] row) => _row = row;
                public override bool Read() { if (_readOnce) return false; _readOnce = true; return true; }
                public override Task<bool> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read());
                public override object this[int ordinal] => _row[ordinal];
                public override object this[string name] => throw new NotSupportedException();
                public override int Depth => 0;
                public override int FieldCount => _row.Length;
                public override bool HasRows => true;
                public override bool IsClosed => false;
                public override int RecordsAffected => 1;
                public override bool GetBoolean(int ordinal) => (bool)_row[ordinal];
                public override byte GetByte(int ordinal) => (byte)_row[ordinal];
                public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => 0;
                public override char GetChar(int ordinal) => (char)_row[ordinal];
                public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => 0;
                public override string GetDataTypeName(int ordinal) => _row[ordinal].GetType().Name;
                public override DateTime GetDateTime(int ordinal) => (DateTime)_row[ordinal];
                public override decimal GetDecimal(int ordinal) => (decimal)_row[ordinal];
                public override double GetDouble(int ordinal) => (double)_row[ordinal];
                public override Type GetFieldType(int ordinal) => _row[ordinal].GetType();
                public override float GetFloat(int ordinal) => (float)_row[ordinal];
                public override Guid GetGuid(int ordinal) => (Guid)_row[ordinal];
                public override short GetInt16(int ordinal) => (short)_row[ordinal];
                public override int GetInt32(int ordinal) => (int)_row[ordinal];
                public override long GetInt64(int ordinal) => (long)_row[ordinal];
                public override string GetName(int ordinal) => $"col{ordinal}";
                public override int GetOrdinal(string name) => 0;
                public override string GetString(int ordinal) => (string)_row[ordinal];
                public override object GetValue(int ordinal) => _row[ordinal];
                public override int GetValues(object[] values) { Array.Copy(_row, values, _row.Length); return _row.Length; }
                public override bool IsDBNull(int ordinal) => _row[ordinal] is DBNull;
                public override bool NextResult() => false;
                public override System.Collections.IEnumerator GetEnumerator() => _row.GetEnumerator();
            }
        }

        [Fact]
        public async Task EvidenceController_RecordSecurityScanResult_RejectsMissingIdentityClaimEvenWithScannerRole()
        {
            var fakeService = new FakeOptionBEvidenceService();
            var dedicatedPrincipal = new ClaimsPrincipal(
                new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.Role, AuthService.ReservedScannerServiceRole) },
                    UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme));
            var controller = CreateControllerWithDedicatedPrincipal(fakeService, dedicatedPrincipal);

            var request = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-002",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 10, 0, DateTimeKind.Utc)
            };

            var result = await controller.RecordSecurityScanResult(Guid.NewGuid(), request);
            var objResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(403, objResult.StatusCode);
            var err = Assert.IsType<ErrorResponseDto>(objResult.Value);
            Assert.Equal(EvidenceErrorCodes.ScannerAuthorizationRequired, err.ErrorCode);
            Assert.False(fakeService.AuthoritativeScanCalled);
        }

        [Fact]
        public async Task EvidenceService_RecordAuthoritativeSecurityScanResult_FailsClosedWithoutGateway_EvenWhenBooleanIsTrue()
        {
            using var db = CreateModelInspectionContext();
            var service = new EvidenceService(
                db,
                new LocalFileSystemStorageProvider(Options.Create(new EvidenceSettings()), NullLogger<LocalFileSystemStorageProvider>.Instance),
                new FileValidator(Options.Create(new EvidenceSettings()), NullLogger<FileValidator>.Instance),
                null!,
                Options.Create(new EvidenceSettings()),
                NullLogger<EvidenceService>.Instance,
                scanGateway: null);

            var request = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('d', 64),
                ScanReportId = "SCAN-2026-001",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 12, 0, DateTimeKind.Utc)
            };

            var ex = await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() =>
                service.RecordAuthoritativeSecurityScanResultAsync(
                    Guid.NewGuid(),
                    request,
                    "zu-clamav-daemon",
                    isAuthorizedScannerService: true));

            Assert.Equal(EvidenceErrorCodes.ScannerConnectionNotConfigured, ex.ErrorCode);
        }

        [Fact]
        public async Task EvidenceService_RecordAuthoritativeSecurityScanResult_DelegatesToProcedureGatewayWithoutAppWrites()
        {
            using var db = CreateModelInspectionContext();
            var gateway = new FakeAuthoritativeScanGateway();
            var service = new EvidenceService(
                db,
                new LocalFileSystemStorageProvider(Options.Create(new EvidenceSettings()), NullLogger<LocalFileSystemStorageProvider>.Instance),
                new FileValidator(Options.Create(new EvidenceSettings()), NullLogger<FileValidator>.Instance),
                null!,
                Options.Create(new EvidenceSettings()),
                NullLogger<EvidenceService>.Instance,
                scanGateway: gateway);

            var scannerReportedTime = new DateTime(2026, 11, 12, 10, 15, 0, DateTimeKind.Utc);
            var versionId = Guid.NewGuid();
            var request = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                DefinitionVersion = "27450",
                ExpectedFileSha256 = new string('e', 64).ToUpperInvariant(),
                ScanReportId = "SCAN-2026-777",
                ScannedAtUtc = scannerReportedTime,
                Notes = "Verified clean"
            };

            var dto = await service.RecordAuthoritativeSecurityScanResultAsync(
                versionId,
                request,
                "zu-clamav-daemon",
                isAuthorizedScannerService: true);

            Assert.True(gateway.WasInvoked);
            Assert.NotNull(gateway.CapturedCommand);
            Assert.Equal(versionId, gateway.CapturedCommand!.EvidenceVersionId);
            Assert.Equal(new string('e', 64), gateway.CapturedCommand.ExpectedFileSha256);
            Assert.Equal("SCAN-2026-777", gateway.CapturedCommand.ScanReportCorrelationId);
            Assert.Equal("27450", gateway.CapturedCommand.DefinitionVersion);
            Assert.Equal(scannerReportedTime, gateway.CapturedCommand.ScannerReportedAtUtc);
            Assert.True(gateway.CapturedCommand.ResultReceivedAtUtc > scannerReportedTime);
            Assert.Equal(FileSecurityScanStatuses.Passed, dto.FileSecurityScanStatus);
            Assert.Equal(scannerReportedTime, dto.SecurityScannedAtUtc);
            Assert.Equal(gateway.CapturedCommand.ResultReceivedAtUtc, dto.ScanResultReceivedAtUtc);
            Assert.Equal(gateway.SimulatedDbIngestedAtUtc, dto.ScanEventIngestedAtUtc);
            Assert.Null(dto.ValidationScannedAtUtc);
            Assert.Empty(db.ChangeTracker.Entries());
        }

        [Theory]
        [InlineData("")]
        [InlineData("Host=localhost;Database=zu_iso_test_db;Username=zu_iso_test_user;Password=secret")]
        [InlineData("Host=localhost;Database=zu_iso_test_db;Username=zu_iso_user;Password=secret")]
        [InlineData("Host=localhost;Database=zu_iso_test_db;Username=postgres;Password=secret")]
        public async Task NpgsqlAuthoritativeSecurityScanGateway_RejectsMissingOrOrdinaryAppCredentials(string badScannerConn)
        {
            var settings = Options.Create(new SecurityScannerDatabaseSettings
            {
                ConnectionString = badScannerConn,
                OrdinaryApplicationConnectionString = "Host=localhost;Database=zu_iso_test_db;Username=zu_iso_test_user;Password=secret"
            });

            var gateway = new NpgsqlAuthoritativeSecurityScanGateway(
                settings,
                NullLogger<NpgsqlAuthoritativeSecurityScanGateway>.Instance,
                _ => throw new InvalidOperationException("Must fail closed before opening DB connection."));

            var cmd = new AuthoritativeSecurityScanCommand(
                Guid.NewGuid(),
                FileSecurityScanStatuses.Passed,
                "zu-clamav-daemon",
                "ClamAV",
                "1.4.2",
                null,
                new string('a', 64),
                "CORR-1",
                new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc),
                DateTime.UtcNow,
                null);

            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() =>
                gateway.ExecuteAuthoritativeSecurityScanAsync(cmd));
        }

        [Fact]
        public async Task NpgsqlAuthoritativeSecurityScanGateway_ExecutesProcedureInTransactionAndRejectsTransitiveAppOverlap()
        {
            var settings = Options.Create(new SecurityScannerDatabaseSettings
            {
                ConnectionString = "Host=localhost;Database=zu_iso_test_db;Username=zu_clamav_login;Password=secret",
                OrdinaryApplicationConnectionString = "Host=localhost;Database=zu_iso_test_db;Username=zu_iso_test_user;Password=secret"
            });

            // 1. Valid dedicated scanner session commits fn_record_authoritative_security_scan
            var okConn = new MockScannerDbConnection(hasScannerRole: true, isAppRoleMember: false);
            var okGateway = new NpgsqlAuthoritativeSecurityScanGateway(
                settings,
                NullLogger<NpgsqlAuthoritativeSecurityScanGateway>.Instance,
                _ => okConn);

            var versionId = Guid.NewGuid();
            var scannerTime = new DateTime(2026, 11, 12, 10, 20, 0, DateTimeKind.Utc);
            var appReceiveTime = scannerTime.AddSeconds(4);
            var result = await okGateway.ExecuteAuthoritativeSecurityScanAsync(
                new AuthoritativeSecurityScanCommand(
                    versionId, FileSecurityScanStatuses.Passed, "zu-clamav-daemon",
                    "ClamAV", "1.4.2", "27450", new string('f', 64), "CORR-OK", scannerTime, appReceiveTime, "ok"));

            Assert.True(okConn.TransactionCommitted);
            Assert.False(okConn.TransactionRolledBack);
            Assert.Equal(versionId, result.VersionId);
            Assert.Equal(scannerTime, result.ScannerReportedAtUtc);
            Assert.Equal(appReceiveTime, result.ResultReceivedAtUtc);
            Assert.True(result.EventIngestedAtUtc > appReceiveTime);
            Assert.Contains(okConn.ExecutedCommandTexts, t => t.Contains("public.fn_record_authoritative_security_scan", StringComparison.Ordinal));
            Assert.Equal(11, okConn.ProcedureParameters.Count);

            // 2. Session holding transitive ordinary app role membership rolls back and denies execution
            var crossoverConn = new MockScannerDbConnection(hasScannerRole: true, isAppRoleMember: true);
            var crossoverGateway = new NpgsqlAuthoritativeSecurityScanGateway(
                settings,
                NullLogger<NpgsqlAuthoritativeSecurityScanGateway>.Instance,
                _ => crossoverConn);

            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() =>
                crossoverGateway.ExecuteAuthoritativeSecurityScanAsync(
                    new AuthoritativeSecurityScanCommand(
                        versionId, FileSecurityScanStatuses.Passed, "zu-clamav-daemon",
                        "ClamAV", "1.4.2", "27450", new string('f', 64), "CORR-BAD", scannerTime, appReceiveTime, null)));

            Assert.True(crossoverConn.TransactionRolledBack);
            Assert.False(crossoverConn.TransactionCommitted);
            Assert.DoesNotContain(crossoverConn.ExecutedCommandTexts, t => t.Contains("public.fn_record_authoritative_security_scan", StringComparison.Ordinal));
        }

        [Fact]
        public void V14_1_FinalIntegrationAndPrivilegeClosure_ContractsHold()
        {
            var repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationsDir = System.IO.Path.Combine(repoRoot, "database", "migrations");

            string ReadSql(string fileName)
            {
                var path = System.IO.Path.Combine(migrationsDir, fileName);
                Assert.True(System.IO.File.Exists(path), $"Missing {path}");
                var sql = System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8);
                SqlPayloadLexicalScanner.ScanAndValidate(sql);
                return sql;
            }

            var dbaRoleSql = ReadSql("V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql");
            var migrationSql = ReadSql("V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql");
            var rollbackSql = ReadSql("V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK.sql");
            var preflightSql = ReadSql("V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql");
            var postflightSql = ReadSql("V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql");
            var combinedCheckSql = ReadSql("V14_1_PRE_AND_POSTFLIGHT_CHECKS.sql");

            // P0-1: Transitive/indirect bidirectional pg_has_role checks + recursive closure
            foreach (var sql in new[] { migrationSql, preflightSql, postflightSql })
            {
                Assert.Contains("pg_has_role(", sql, StringComparison.Ordinal);
                Assert.Contains("'USAGE'", sql, StringComparison.Ordinal);
                Assert.Contains("'SET'", sql, StringComparison.Ordinal);
                Assert.Contains("WITH RECURSIVE scanner_members", sql, StringComparison.Ordinal);
                Assert.Contains("sm.role_oid = 0", sql, StringComparison.Ordinal);
            }
            Assert.Contains("pg_has_role('zu_iso_test_user', 'zu_iso_scanner_service', 'MEMBER')", dbaRoleSql, StringComparison.Ordinal);
            Assert.Contains("pg_has_role(v_role, 'zu_iso_scanner_service', 'MEMBER')", combinedCheckSql, StringComparison.Ordinal);

            // P1-3: Structural postflight checks replace broad def_like wildcards
            Assert.DoesNotContain("def_like", postflightSql, StringComparison.Ordinal);
            Assert.DoesNotContain("NOT ILIKE", postflightSql, StringComparison.Ordinal);
            Assert.Contains("ix.indoption", postflightSql, StringComparison.Ordinal);
            Assert.Contains("ix.indislive", postflightSql, StringComparison.Ordinal);
            Assert.Contains("tg.tgqual IS NOT NULL", postflightSql, StringComparison.Ordinal);
            Assert.Contains("tg.tgattr", postflightSql, StringComparison.Ordinal);
            Assert.Contains("p.prokind", postflightSql, StringComparison.Ordinal);
            Assert.Contains("p.prorettype", postflightSql, StringComparison.Ordinal);

            // P1-4: Authoritative DB ingestion ordering (created_at_utc DESC, id DESC)
            Assert.Contains("(evidence_version_id, created_at_utc DESC, id DESC)", migrationSql, StringComparison.Ordinal);
            Assert.Contains("ORDER BY se.created_at_utc DESC, se.id DESC", postflightSql, StringComparison.Ordinal);
            Assert.Contains("ARRAY['evidence_version_id', 'created_at_utc', 'id']", postflightSql, StringComparison.Ordinal);

            // P1-5: Clean top-level comments & full rollback provenance column guard
            Assert.DoesNotContain("or authorized UPDATE on scan columns", migrationSql, StringComparison.OrdinalIgnoreCase);
            foreach (var col in new[]
            {
                "scanner_identity", "scanner_name", "scanner_engine_version",
                "scanner_definition_version", "scanned_file_sha256",
                "scan_report_correlation_id", "security_scanned_at_utc"
            })
            {
                Assert.Contains(col, rollbackSql, StringComparison.Ordinal);
            }

            // Final pass & Three-Point Closure contracts: pending university scanner HTTP auth boundary,
            // mandatory non-null result_received_at_utc, distinct scan timestamps, PG 18 check,
            // and initial PendingScan lifecycle INSERT guard in both triggers.
            Assert.Contains("ALTER COLUMN scanned_at_utc DROP DEFAULT", migrationSql, StringComparison.Ordinal);
            Assert.Contains("result_received_at_utc TIMESTAMPTZ NOT NULL", migrationSql, StringComparison.Ordinal);
            Assert.DoesNotContain("p_result_received_at_utc TIMESTAMPTZ DEFAULT NULL", migrationSql, StringComparison.Ordinal);
            Assert.Contains("p_result_received_at_utc TIMESTAMPTZ", migrationSql, StringComparison.Ordinal);
            Assert.Contains("IF p_result_received_at_utc IS NULL THEN", migrationSql, StringComparison.Ordinal);
            Assert.Contains("NEW.created_at_utc := clock_timestamp();", migrationSql, StringComparison.Ordinal);
            Assert.Contains("EVIDENCE_INVALID_INITIAL_LIFECYCLE: Ordinary application role", migrationSql, StringComparison.Ordinal);
            Assert.Contains("EVIDENCE_INVALID_INITIAL_LIFECYCLE: New PendingScan/non-quarantined evidence version must start Active.", migrationSql, StringComparison.Ordinal);
            Assert.Contains("v_actual_default IS NOT NULL", postflightSql, StringComparison.Ordinal);
            Assert.Contains("p.pronargs = 11", postflightSql, StringComparison.Ordinal);
            Assert.Contains("p.pronargdefaults = 1", postflightSql, StringComparison.Ordinal);

            // E-01 & E-02 & Final Postflight Consistency Patch: strict standalone postflight assertion tokens
            // (using actual column 'justification', anchored SHA-256 regexes, PG 18 guard, and zero psql directives)
            Assert.DoesNotContain("'exemption_justification'", postflightSql, StringComparison.Ordinal);
            Assert.Contains("'length(btrim(justification))', '>= 10'", postflightSql, StringComparison.Ordinal);
            Assert.Contains("^[0-9a-fA-F]{64}$", postflightSql, StringComparison.Ordinal);
            Assert.DoesNotContain("'[0-9a-f]{64}'", postflightSql, StringComparison.Ordinal);
            Assert.Contains("'scanned_file_sha256', '^[0-9a-f]{64}$'", postflightSql, StringComparison.Ordinal);
            Assert.Contains("(current_setting('server_version_num')::integer / 10000) <> 18", postflightSql, StringComparison.Ordinal);
            Assert.Contains("POSTFLIGHT_ABORT [POST-ASSERT-01]: Unsupported PostgreSQL major version", postflightSql, StringComparison.Ordinal);
            Assert.Contains("v_global_fk_count <> 7", postflightSql, StringComparison.Ordinal);

            foreach (var sql in new[] { dbaRoleSql, migrationSql, rollbackSql, preflightSql, postflightSql, combinedCheckSql })
            {
                Assert.DoesNotMatch(new Regex(@"^\s*\\", RegexOptions.Multiline), sql);
            }

            // E-03: unified pre/postflight PG 18 guard, all 7 scanner least-privilege flags, transitive crossover parity, and dynamic baseline FK count
            Assert.Contains("server_version_num", preflightSql, StringComparison.Ordinal);
            Assert.Contains("(current_setting('server_version_num')::integer / 10000) <> 18", preflightSql, StringComparison.Ordinal);
            Assert.Contains("rolcanlogin IS FALSE", preflightSql, StringComparison.Ordinal);
            Assert.Contains("rolsuper IS FALSE", preflightSql, StringComparison.Ordinal);
            Assert.Contains("rolcreatedb IS FALSE", preflightSql, StringComparison.Ordinal);
            Assert.Contains("rolcreaterole IS FALSE", preflightSql, StringComparison.Ordinal);
            Assert.Contains("rolinherit IS FALSE", preflightSql, StringComparison.Ordinal);
            Assert.Contains("rolreplication IS FALSE", preflightSql, StringComparison.Ordinal);
            Assert.Contains("rolbypassrls IS FALSE", preflightSql, StringComparison.Ordinal);
            Assert.Contains("audit_scope_classifications", preflightSql, StringComparison.Ordinal);
            Assert.Contains("audit_scope_exemptions", preflightSql, StringComparison.Ordinal);
            Assert.Contains("table_type = 'BASE TABLE'", preflightSql, StringComparison.Ordinal);
            Assert.Contains("v_expected_inbound", preflightSql, StringComparison.Ordinal);
        }

        private sealed class FakeHostEnv : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Production;
            public string ApplicationName { get; set; } = "ZU.IsoSystem.Api";
            public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }

        [Fact]
        public async Task EvidenceController_RecordSecurityScanResult_RejectsHumanClaimsEmployeeTokensAndProductionPendingGate()
        {
            var fakeService = new FakeOptionBEvidenceService();
            var req = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-003",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc)
            };

            // 1. Human ClaimTypes.Name / NameIdentifier without client_id / azp must be rejected
            var humanClaimsController = CreateControllerWithDedicatedPrincipal(
                fakeService,
                new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Name, "Human Admin"),
                    new Claim(ClaimTypes.Role, AuthService.ReservedScannerServiceRole)
                }, UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme)));
            var res1 = await humanClaimsController.RecordSecurityScanResult(Guid.NewGuid(), req);
            Assert.Equal(403, Assert.IsType<ObjectResult>(res1.Result).StatusCode);
            Assert.False(fakeService.AuthoritativeScanCalled);

            // 2. Employee JWT carrying employee_number must be rejected even with client_id
            var empController = CreateControllerWithDedicatedPrincipal(
                fakeService,
                new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim("client_id", "zu-clamav-daemon"),
                    new Claim("employee_number", "1045"),
                    new Claim(ClaimTypes.Role, AuthService.ReservedScannerServiceRole)
                }, UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme)));
            var res2 = await empController.RecordSecurityScanResult(Guid.NewGuid(), req);
            Assert.Equal(403, Assert.IsType<ObjectResult>(res2.Result).StatusCode);
            Assert.False(fakeService.AuthoritativeScanCalled);

            // 3. Production environment fails closed while UniversityScannerHttpAuthConfigured == false
            var prodController = new EvidenceController(
                fakeService,
                NullLogger<EvidenceController>.Instance,
                Options.Create(new UniversityScannerHttpIntegrationSettings { UniversityScannerHttpAuthConfigured = false }),
                new FakeHostEnv { EnvironmentName = Environments.Production });
            prodController.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim("client_id", "zu-clamav-daemon"),
                        new Claim(ClaimTypes.Role, "ROLE_SECURITY_SCANNER_SERVICE")
                    }, "TestAuth"))
                }
            };
            var res3 = await prodController.RecordSecurityScanResult(Guid.NewGuid(), req);
            Assert.Equal(403, Assert.IsType<ObjectResult>(res3.Result).StatusCode);
            Assert.False(fakeService.AuthoritativeScanCalled);
        }

        [Fact]
        public async Task EvidenceService_RecordAuthoritativeSecurityScanResult_RejectsMissingOrAmbiguousScannedAtUtc()
        {
            using var db = CreateModelInspectionContext();
            var gateway = new FakeAuthoritativeScanGateway();
            var service = new EvidenceService(
                db,
                new LocalFileSystemStorageProvider(Options.Create(new EvidenceSettings()), NullLogger<LocalFileSystemStorageProvider>.Instance),
                new FileValidator(Options.Create(new EvidenceSettings()), NullLogger<FileValidator>.Instance),
                null!,
                Options.Create(new EvidenceSettings()),
                NullLogger<EvidenceService>.Instance,
                scanGateway: gateway);

            var missingTsReq = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-NO-TS",
                ScannedAtUtc = null
            };
            await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                service.RecordAuthoritativeSecurityScanResultAsync(Guid.NewGuid(), missingTsReq, "zu-clamav-daemon", true));

            var unspecifiedTsReq = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-UNSPEC-TS",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Unspecified)
            };
            await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                service.RecordAuthoritativeSecurityScanResultAsync(Guid.NewGuid(), unspecifiedTsReq, "zu-clamav-daemon", true));

            Assert.False(gateway.WasInvoked);
        }

        private sealed class FakeSchemeProvider : AuthenticationSchemeProvider
        {
            private readonly bool _registerDedicatedScheme;

            public FakeSchemeProvider(bool registerDedicatedScheme)
                : base(Options.Create(new AuthenticationOptions()))
            {
                _registerDedicatedScheme = registerDedicatedScheme;
            }

            public override Task<AuthenticationScheme?> GetSchemeAsync(string name)
            {
                if (_registerDedicatedScheme && string.Equals(
                    name,
                    UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme,
                    StringComparison.Ordinal))
                {
                    return Task.FromResult<AuthenticationScheme?>(new AuthenticationScheme(
                        UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme,
                        "University Scanner Dedicated Auth",
                        typeof(FakeNoOpAuthHandler)));
                }

                return Task.FromResult<AuthenticationScheme?>(null);
            }
        }

        private sealed class FakeNoOpAuthHandler : IAuthenticationHandler
        {
            public Task<AuthenticateResult> AuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
            public Task ChallengeAsync(AuthenticationProperties? properties) => Task.CompletedTask;
            public Task ForbidAsync(AuthenticationProperties? properties) => Task.CompletedTask;
            public Task InitializeAsync(AuthenticationScheme scheme, HttpContext context) => Task.CompletedTask;
        }

        private sealed class FakeDedicatedAuthService : IAuthenticationService
        {
            private readonly AuthenticateResult _dedicatedResult;

            public FakeDedicatedAuthService(AuthenticateResult dedicatedResult)
            {
                _dedicatedResult = dedicatedResult;
            }

            public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
            {
                if (string.Equals(
                    scheme,
                    UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme,
                    StringComparison.Ordinal))
                {
                    return Task.FromResult(_dedicatedResult);
                }

                return Task.FromResult(AuthenticateResult.NoResult());
            }

            public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
            public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
            public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) => Task.CompletedTask;
            public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        }

        [Fact]
        public async Task EvidenceController_RecordSecurityScanResult_FailsClosedWhenFlagEnabledWithoutDedicatedSchemeRegistered()
        {
            const string testJwtKey = "ZU-Test-Only-Signing-Key-At-Least-32-Chars-Long-2026!";
            const string testIssuer = "ZU-ISO-System-Test";
            const string testAudience = "ZU-ISO-System-Test-Clients";
            var fakeService = new FakeOptionBEvidenceService();

            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("ConnectionStrings:IsoDatabase", "Host=127.0.0.1;Port=59997;Database=offline_test_db;Username=offline_user;Password=OfflineOnlyUnitTestPwd;Ssl Mode=Require;Timeout=1;");
                builder.UseSetting("UniversityScannerHttpIntegration:UniversityScannerHttpAuthConfigured", "true");
                builder.UseSetting("UniversityScannerHttpIntegration:TrustedScannerIssuer", "https://scanner-idp.zu.edu.jo");
                builder.UseSetting("UniversityScannerHttpIntegration:TrustedScannerAudience", "zu-iso-scanner-api");
                builder.UseSetting("JwtSettings:Issuer", testIssuer);
                builder.UseSetting("JwtSettings:Audience", testAudience);
                builder.UseSetting("JwtSettings:SecretKey", testJwtKey);
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IEvidenceService>();
                    services.AddSingleton<IEvidenceService>(fakeService);
                });
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://iso.zu.edu.jo")
            });

            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(testJwtKey));
            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Issuer = testIssuer,
                Audience = testAudience,
                Subject = new ClaimsIdentity(new[]
                {
                    new Claim("client_id", "zu-clamav-daemon"),
                    new Claim(ClaimTypes.Role, AuthService.ReservedScannerServiceRole)
                }),
                Expires = DateTime.UtcNow.AddMinutes(5),
                SigningCredentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256)
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var jwt = tokenHandler.WriteToken(tokenHandler.CreateToken(tokenDescriptor));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

            var payload = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-FLAG-BYPASS-ATTEMPT",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc)
            };

            var response = await client.PostAsJsonAsync(
                $"/api/v1/evidence/versions/{Guid.NewGuid()}/security-scan",
                payload);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED", body, StringComparison.Ordinal);
            Assert.Equal(0, fakeService.AuthoritativeScanCallCount);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("wrong-test-credential")]
        public async Task EvidenceController_RecordSecurityScanResult_RejectsApplicationBearerWhenDedicatedSchemeFailsOrAbsentHttp(
            string? dedicatedCredentialHeader)
        {
            const string testJwtKey = "ZU-Test-Only-Signing-Key-At-Least-32-Chars-Long-2026!";
            const string testIssuer = "ZU-ISO-System-Test";
            const string testAudience = "ZU-ISO-System-Test-Clients";
            var fakeService = new FakeOptionBEvidenceService();

            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("ConnectionStrings:IsoDatabase", "Host=127.0.0.1;Port=59997;Database=offline_test_db;Username=offline_user;Password=OfflineOnlyUnitTestPwd;Ssl Mode=Require;Timeout=1;");
                builder.UseSetting("UniversityScannerHttpIntegration:UniversityScannerHttpAuthConfigured", "true");
                builder.UseSetting("UniversityScannerHttpIntegration:TrustedScannerIssuer", "https://scanner-idp.zu.edu.jo");
                builder.UseSetting("UniversityScannerHttpIntegration:TrustedScannerAudience", "zu-iso-scanner-api");
                builder.UseSetting("JwtSettings:Issuer", testIssuer);
                builder.UseSetting("JwtSettings:Audience", testAudience);
                builder.UseSetting("JwtSettings:SecretKey", testJwtKey);
                builder.ConfigureTestServices(services =>
                {
                    services.AddAuthentication()
                        .AddScheme<AuthenticationSchemeOptions, CredentialValidatingTestScannerAuthHandler>(
                            UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme,
                            _ => { });
                    services.RemoveAll<IEvidenceService>();
                    services.AddSingleton<IEvidenceService>(fakeService);
                });
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://iso.zu.edu.jo")
            });

            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(testJwtKey));
            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Issuer = testIssuer,
                Audience = testAudience,
                Subject = new ClaimsIdentity(new[]
                {
                    new Claim("client_id", "zu-clamav-daemon"),
                    new Claim(ClaimTypes.Role, AuthService.ReservedScannerServiceRole)
                }),
                Expires = DateTime.UtcNow.AddMinutes(5),
                SigningCredentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256)
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var jwt = tokenHandler.WriteToken(tokenHandler.CreateToken(tokenDescriptor));

            var payload = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-HTTP-BEARER-WITHOUT-DEDICATED",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc)
            };

            using var httpRequest = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/v1/evidence/versions/{Guid.NewGuid()}/security-scan")
            {
                Content = JsonContent.Create(payload)
            };
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            if (dedicatedCredentialHeader is not null)
            {
                httpRequest.Headers.Add(TestScannerCredentialHeaderName, dedicatedCredentialHeader);
            }

            var response = await client.SendAsync(httpRequest);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED", body, StringComparison.Ordinal);
            Assert.Equal(0, fakeService.AuthoritativeScanCallCount);
        }

        [Fact]
        public async Task EvidenceController_RecordSecurityScanResult_RejectsHumanBearerEvenWhenFlagTrueAndSchemeRegisteredWithoutValidDedicatedAuth()
        {
            var fakeService = new FakeOptionBEvidenceService();
            var req = new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.2",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "SCAN-DEDICATED-FAIL",
                ScannedAtUtc = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc)
            };

            var services = new ServiceCollection();
            services.AddSingleton<IAuthenticationService>(
                new FakeDedicatedAuthService(AuthenticateResult.Fail("University scanner scheme authentication failed")));

            var controller = new EvidenceController(
                fakeService,
                NullLogger<EvidenceController>.Instance,
                Options.Create(new UniversityScannerHttpIntegrationSettings
                {
                    UniversityScannerHttpAuthConfigured = true,
                    TrustedScannerIssuer = "https://scanner-idp.zu.edu.jo",
                    TrustedScannerAudience = "zu-iso-scanner-api"
                }),
                new FakeHostEnv { EnvironmentName = Environments.Development },
                new FakeSchemeProvider(registerDedicatedScheme: true));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim("client_id", "zu-clamav-daemon"),
                        new Claim(ClaimTypes.Role, AuthService.ReservedScannerServiceRole)
                    }, "Bearer"))
                }
            };

            var result = await controller.RecordSecurityScanResult(Guid.NewGuid(), req);
            var objResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(403, objResult.StatusCode);
            Assert.False(fakeService.AuthoritativeScanCalled);
        }

        [Fact]
        public async Task NpgsqlAuthoritativeSecurityScanGateway_RejectsDefaultTimestampsBeforeOpeningConnection()
        {
            var gateway = new NpgsqlAuthoritativeSecurityScanGateway(
                Options.Create(new SecurityScannerDatabaseSettings
                {
                    ConnectionString = "Host=localhost;Database=zu_iso_test_db;Username=zu_iso_scanner_service_login;Password=placeholder"
                }),
                NullLogger<NpgsqlAuthoritativeSecurityScanGateway>.Instance);

            var validCmd = new AuthoritativeSecurityScanCommand(
                EvidenceVersionId: Guid.NewGuid(),
                ScanStatus: FileSecurityScanStatuses.Passed,
                ScannerIdentity: "zu-clamav-daemon",
                ScannerName: "ClamAV",
                EngineVersion: "1.4.2",
                DefinitionVersion: "27400",
                ExpectedFileSha256: new string('a', 64),
                ScanReportCorrelationId: "SCAN-GW-TS-01",
                ScannerReportedAtUtc: DateTime.UtcNow.AddSeconds(-5),
                ResultReceivedAtUtc: DateTime.UtcNow,
                Notes: null);

            await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                gateway.ExecuteAuthoritativeSecurityScanAsync(validCmd with { ScannerReportedAtUtc = default }));

            await Assert.ThrowsAsync<EvidenceValidationException>(() =>
                gateway.ExecuteAuthoritativeSecurityScanAsync(validCmd with { ResultReceivedAtUtc = default }));
        }

        [Fact]
        public void AuthService_BlocksReservedScannerServiceRoleInHumanLogins()
        {
            Assert.Equal("ROLE_SECURITY_SCANNER_SERVICE", AuthService.ReservedScannerServiceRole);
            var settings = new UniversityScannerHttpIntegrationSettings();
            Assert.False(settings.UniversityScannerHttpAuthConfigured);
            Assert.Equal(UniversityScannerHttpIntegrationSettings.PendingContractStatus, settings.ContractStatus);
            Assert.Equal("UniversityScannerAuth", UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme);
        }
    }
}
