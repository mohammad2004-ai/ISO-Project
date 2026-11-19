using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class Dev09PostgreSqlProvenanceIntegrationTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        public Dev09PostgreSqlProvenanceIntegrationTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task PostgreSql_EnforcesCycleConfig_Provenance_Immutability_Freeze_AndSnapshotBinding()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var units = await (await qmClient.GetAsync("/api/v1/organization/units")).Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            var standards = await (await qmClient.GetAsync("/api/v1/standards")).Content.ReadFromJsonAsync<List<IsoStandardDto>>();
            var hcUnit = units!.Single(u => u.Code == "HEALTH_CENTER");
            var medUnit = units!.First(u => u.Code != "HEALTH_CENTER");
            var isoStd = standards!.FirstOrDefault(s => s.Code == "ISO_9001_2015") ?? standards!.First();

            var createResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnit.Id,
                IsoStandardId = isoStd.Id,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                ScopeDescription = "DEV-09 PostgreSQL Adversarial Provenance Verification",
                IdempotencyKey = $"DEV09_PG_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var audit = (await createResp.Content.ReadFromJsonAsync<AuditDetailDto>())!;
            var qmUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

            // 1. Reject fabricated codes WITHOUT provenance via API (409) AND direct SQL (23514)
            foreach (var fabricated in new[] { "ZU26AUDIT01", "QA2026HC01", "UNIV26AUTH01" })
            {
                var apiReject = await qmClient.PutAsJsonAsync(
                    $"/api/v1/audits/{audit.Id}/checklist/authorization",
                    new UpdateAuditAuthorizationGateRequest
                    {
                        AuthorizationStatus = "AuthorizedByReference",
                        ProgrammeReferenceCode = fabricated,
                        CycleLabel = "2026/2027"
                    });
                Assert.Equal(HttpStatusCode.Conflict, apiReject.StatusCode);
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.AuditAuthorizationGates.Add(new AuditAuthorizationGate
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    AuthorizationStatus = "AuthorizedByReference",
                    ProvenanceStatus = "Unverified",
                    ProgrammeReferenceCode = "ZU26AUDIT01",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    AuthorizedByUserId = qmUserId,
                    AuthorizedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                var sqlNoProvEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", sqlNoProvEx.SqlState);

                // Wrong cycle persistence bypass attempt
                db.AuditAuthorizationGates.Add(new AuditAuthorizationGate
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    AuthorizationStatus = "AuthorizedByReference",
                    ProvenanceStatus = "QmAttestedWithSupportingDocument",
                    ProgrammeReferenceCode = "QA2026HC01",
                    CycleLabel = "2027/2028",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "QAC",
                    DocumentTitle = "Charter Title Test",
                    IssueDate = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                    SourceDocumentId = "DOC-99",
                    AttestedByUserId = qmUserId,
                    AttestedAtUtc = DateTime.UtcNow,
                    AttestationStatement = "Valid length attestation statement here.",
                    AuthorizedByUserId = qmUserId,
                    AuthorizedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                var sqlWrongCycleEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", sqlWrongCycleEx.SqlState);

                // Wrong unit persistence bypass attempt
                db.AuditAuthorizationGates.Add(new AuditAuthorizationGate
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    AuthorizationStatus = "AuthorizedByReference",
                    ProvenanceStatus = "QmAttestedWithSupportingDocument",
                    ProgrammeReferenceCode = "UNIV26AUTH01",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = medUnit.Code,
                    IssuingAuthority = "QAC",
                    DocumentTitle = "Charter Title Test",
                    IssueDate = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                    SourceDocumentId = "DOC-99",
                    AttestedByUserId = qmUserId,
                    AttestedAtUtc = DateTime.UtcNow,
                    AttestationStatement = "Valid length attestation statement here.",
                    AuthorizedByUserId = qmUserId,
                    AuthorizedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                var sqlWrongUnitEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", sqlWrongUnitEx.SqlState);
            }

            // 2. Execute staged workflow: ReferenceEnteredPendingEvidence -> SupportingDocumentRecordedPendingAttestation -> QmAttestedWithSupportingDocument
            var s1Resp = await qmClient.PutAsJsonAsync($"/api/v1/audits/{audit.Id}/checklist/authorization", new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "PendingCurrentAuthorization",
                ProgrammeReferenceCode = "ZU-PG09-2026-01",
                CycleLabel = "2026/2027",
                Notes = "Stage 1 PG"
            });
            Assert.Equal(HttpStatusCode.OK, s1Resp.StatusCode);
            Assert.Equal("ReferenceEnteredPendingEvidence", (await s1Resp.Content.ReadFromJsonAsync<AuditAuthorizationGateDto>())!.ProvenanceStatus);

            var s2Resp = await qmClient.PutAsJsonAsync($"/api/v1/audits/{audit.Id}/checklist/authorization", new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "PendingCurrentAuthorization",
                ProgrammeReferenceCode = "ZU-PG09-2026-01",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "President / QA Council",
                DocumentTitle = "Signed Annual Audit Decree 2026/2027",
                IssueDate = new DateTime(2026, 10, 10),
                SourceDocumentId = "PG09-DEC-2026",
                Notes = "Stage 2 PG"
            });
            Assert.Equal(HttpStatusCode.OK, s2Resp.StatusCode);
            Assert.Equal("SupportingDocumentRecordedPendingAttestation", (await s2Resp.Content.ReadFromJsonAsync<AuditAuthorizationGateDto>())!.ProvenanceStatus);

            // Fail closed test: temporarily deactivate ACTIVE_ACADEMIC_CYCLE in DB and confirm Authorize fails (409)
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                try
                {
                    var cycleCfg = await db.InstitutionalCycleConfigs.FirstAsync(c => c.ConfigKey == "ACTIVE_ACADEMIC_CYCLE");
                    cycleCfg.IsActive = false;
                    await db.SaveChangesAsync();
                    var failClosedResp = await qmClient.PutAsJsonAsync($"/api/v1/audits/{audit.Id}/checklist/authorization", new UpdateAuditAuthorizationGateRequest
                    {
                        AuthorizationStatus = "AuthorizedByReference",
                        ProgrammeReferenceCode = "ZU-PG09-2026-01",
                        CycleLabel = "2026/2027",
                        ApplicableUnitCode = "HEALTH_CENTER",
                        IssuingAuthority = "President / QA Council",
                        DocumentTitle = "Signed Annual Audit Decree 2026/2027",
                        IssueDate = new DateTime(2026, 10, 10),
                        SourceDocumentId = "PG09-DEC-2026",
                        QmAttestationConfirmed = true,
                        AttestationStatement = "Should fail closed when active cycle config is disabled."
                    });
                    Assert.Equal(HttpStatusCode.Conflict, failClosedResp.StatusCode);
                }
                finally
                {
                    var cycleCfg = await db.InstitutionalCycleConfigs.FirstAsync(c => c.ConfigKey == "ACTIVE_ACADEMIC_CYCLE");
                    cycleCfg.IsActive = true;
                    await db.SaveChangesAsync();
                }
            }

            // Stage 3: Full valid authorization & attestation
            var s3Resp = await qmClient.PutAsJsonAsync($"/api/v1/audits/{audit.Id}/checklist/authorization", new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "AuthorizedByReference",
                ProgrammeReferenceCode = "ZU-PG09-2026-01",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "President / QA Council",
                DocumentTitle = "Signed Annual Audit Decree 2026/2027",
                IssueDate = new DateTime(2026, 10, 10),
                SourceDocumentId = "PG09-DEC-2026",
                SourceDocumentSha256 = new string('b', 64),
                QmAttestationConfirmed = true,
                AttestationStatement = "QM internal attestation confirming PG09-DEC-2026 applies to HEALTH_CENTER for 2026/2027."
            });
            Assert.Equal(HttpStatusCode.OK, s3Resp.StatusCode);
            var authorizedGate = (await s3Resp.Content.ReadFromJsonAsync<AuditAuthorizationGateDto>())!;
            Assert.Equal("QmAttestedWithSupportingDocument", authorizedGate.ProvenanceStatus);
            Assert.False(authorizedGate.ExternalVerificationSupported);

            // Verify immutable history endpoint returns 3 events and PG blocks UPDATE/DELETE on events
            var history = await (await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/checklist/authorization/history"))
                .Content.ReadFromJsonAsync<List<AuditAuthorizationGateEventDto>>();
            Assert.NotNull(history);
            Assert.Equal(3, history!.Count);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var targetEv = await db.AuditAuthorizationGateEvents.FirstAsync(e => e.AuditId == audit.Id);
                targetEv.ChangeReason = "tamper";
                var updEvEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.True(updEvEx.SqlState is "23514" or "42501", $"Expected SQLSTATE 23514 or 42501, got {updEvEx.SqlState}");

                var delTarget = await db.AuditAuthorizationGateEvents.FirstAsync(e => e.AuditId == audit.Id);
                db.AuditAuthorizationGateEvents.Remove(delTarget);
                var delEvEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.True(delEvEx.SqlState is "23514" or "42501", $"Expected SQLSTATE 23514 or 42501, got {delEvEx.SqlState}");
            }

            // 3. Finalize official report -> verify post-finalization freeze at BOTH API & SQL + mismatched snapshot block
            var finalizeResp = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/report/finalize", new FinalizeOfficialReportRequest
            {
                AuditType = "Periodic",
                ComplianceLevel = "PartiallyCompliant",
                InstitutionalRating = "مقبول",
                RiskLevel = "Medium"
            });
            Assert.Equal(HttpStatusCode.OK, finalizeResp.StatusCode);

            var postFreezeApiResp = await qmClient.PutAsJsonAsync($"/api/v1/audits/{audit.Id}/checklist/authorization", new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "AuthorizedByReference",
                ProgrammeReferenceCode = "ZU-PG09-TAMPER",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Tamper Authority",
                DocumentTitle = "Tamper Decree Title",
                IssueDate = new DateTime(2026, 10, 11),
                SourceDocumentId = "TAMPER-01",
                QmAttestationConfirmed = true,
                AttestationStatement = "Attempt post-finalization modification.",
                ChangeReason = "Tamper attempt"
            });
            Assert.Equal(HttpStatusCode.Conflict, postFreezeApiResp.StatusCode);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                // Direct storage mutation on frozen gate MUST hit 23514 (DEV09_GATE_FROZEN_AFTER_FINALIZATION)
                var frozenGate = await db.AuditAuthorizationGates.FirstAsync(g => g.AuditId == audit.Id);
                frozenGate.Notes = "Direct storage post-finalization tamper";
                var freezeSqlEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", freezeSqlEx.SqlState);

                // Direct storage mutation of finalized report snapshot MUST hit 23514
                var finalizedReport = await db.OfficialAuditReports.FirstAsync(r => r.AuditId == audit.Id);
                finalizedReport.AuthorizationRefSnapshot = "ZU-FAKE-SNAPSHOT";
                var snapSqlEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", snapSqlEx.SqlState);

                // Direct storage mutation of audit unit scope after finalized report MUST hit 23514
                var finalizedAudit = await db.Audits.FirstAsync(a => a.Id == audit.Id);
                finalizedAudit.OrganizationalUnitId = medUnit.Id;
                var scopeSqlEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", scopeSqlEx.SqlState);
            }
        }

        [Fact]
        public async Task PostgreSql_Dev091_RejectsExternallyVerified_InsertAndUpdate_AndEnforcesEventLogAppPrivileges()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var units = await (await qmClient.GetAsync("/api/v1/organization/units")).Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            var standards = await (await qmClient.GetAsync("/api/v1/standards")).Content.ReadFromJsonAsync<List<IsoStandardDto>>();
            var hcUnit = units!.Single(u => u.Code == "HEALTH_CENTER");
            var isoStd = standards!.FirstOrDefault(s => s.Code == "ISO_9001_2015") ?? standards!.First();
            var qmUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

            var createResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnit.Id,
                IsoStandardId = isoStd.Id,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                ScopeDescription = "DEV-09.1 Provenance Boundary Hardening PG Test",
                IdempotencyKey = $"DEV091_PG_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var audit = (await createResp.Content.ReadFromJsonAsync<AuditDetailDto>())!;

            // First create a legitimate PendingCurrentAuthorization row via API
            var pendingResp = await qmClient.PutAsJsonAsync($"/api/v1/audits/{audit.Id}/checklist/authorization", new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "PendingCurrentAuthorization",
                ProgrammeReferenceCode = "ZU-PRG-2026-DEV091",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER"
            });
            Assert.Equal(HttpStatusCode.OK, pendingResp.StatusCode);
            var pendingGate = (await pendingResp.Content.ReadFromJsonAsync<AuditAuthorizationGateDto>())!;
            Assert.False(pendingGate.ExternalVerificationSupported);
            Assert.Contains("QM-attested document reference", pendingGate.VerificationDisclosureEn);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

            // 1a. Direct persistence UPDATE promoting existing gate to ExternallyVerified MUST fail with 23514
            var gateToMutate = await db.AuditAuthorizationGates.FirstAsync(g => g.AuditId == audit.Id);
            gateToMutate.AuthorizationStatus = "AuthorizedByReference";
            gateToMutate.ProvenanceStatus = "ExternallyVerified";
            gateToMutate.IssuingAuthority = "Direct Authority";
            gateToMutate.DocumentTitle = "Direct Decree Title";
            gateToMutate.IssueDate = new DateTime(2026, 10, 15, 0, 0, 0, DateTimeKind.Utc);
            gateToMutate.SourceDocumentId = "EXT-01";
            gateToMutate.AttestedByUserId = qmUserId;
            gateToMutate.AttestedAtUtc = DateTime.UtcNow;
            gateToMutate.AttestationStatement = "Bypass attempt via ExternallyVerified UPDATE";
            gateToMutate.AuthorizedByUserId = qmUserId;
            gateToMutate.AuthorizedAtUtc = DateTime.UtcNow;
            var updExtEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
            Assert.Equal("23514", updExtEx.SqlState);

            // 1b. Direct persistence UPDATE setting provenance_status = ExternallyVerified even on PendingCurrentAuthorization MUST fail with 23514
            var gatePending = await db.AuditAuthorizationGates.FirstAsync(g => g.AuditId == audit.Id);
            gatePending.ProvenanceStatus = "ExternallyVerified";
            var updExtPendingEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
            Assert.Equal("23514", updExtPendingEx.SqlState);

            // 1c. Direct persistence INSERT with provenance_status = ExternallyVerified on a new audit MUST fail with 23514
            var createResp2 = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnit.Id,
                IsoStandardId = isoStd.Id,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                ScopeDescription = "DEV-09.1 INSERT ExternallyVerified Test",
                IdempotencyKey = $"DEV091_INS_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, createResp2.StatusCode);
            var audit2 = (await createResp2.Content.ReadFromJsonAsync<AuditDetailDto>())!;

            db.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = audit2.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "ExternallyVerified",
                ProgrammeReferenceCode = "ZU-EXT-2026",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "External Authority",
                DocumentTitle = "Bypass Insert Decree",
                IssueDate = new DateTime(2026, 10, 15, 0, 0, 0, DateTimeKind.Utc),
                SourceDocumentId = "EXT-02",
                AttestedByUserId = qmUserId,
                AttestedAtUtc = DateTime.UtcNow,
                AttestationStatement = "Bypass Insert Statement Test",
                AuthorizedByUserId = qmUserId,
                AuthorizedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            var insExtEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
            Assert.Equal("23514", insExtEx.SqlState);

            // 1d. Direct persistence INSERT into gate events log with ExternallyVerified MUST fail with 23514
            var pendingGateRowId = await db.AuditAuthorizationGates
                .Where(g => g.AuditId == audit.Id)
                .Select(g => g.Id)
                .SingleAsync();
            db.AuditAuthorizationGateEvents.Add(new AuditAuthorizationGateEvent
            {
                Id = Guid.NewGuid(),
                AuditAuthorizationGateId = pendingGateRowId,
                AuditId = audit.Id,
                RevisionNumber = 99,
                PreviousAuthorizationStatus = "PendingCurrentAuthorization",
                NewAuthorizationStatus = "AuthorizedByReference",
                PreviousProvenanceStatus = "ReferenceEnteredPendingEvidence",
                NewProvenanceStatus = "ExternallyVerified",
                ActorUserId = qmUserId,
                RecordedAtUtc = DateTime.UtcNow
            });
            var evExtEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
            Assert.Equal("23514", evExtEx.SqlState);

            // 3. Append-only ledger boundaries on audit_authorization_gate_events: UPDATE / DELETE rejected with 23514
            var existingGateEv = await db.AuditAuthorizationGateEvents.FirstAsync(e => e.AuditId == audit.Id);
            existingGateEv.ChangeReason = "app_tamper";
            var appUpdEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
            Assert.Equal("23514", appUpdEx.SqlState);

            var gateEvForDel = await db.AuditAuthorizationGateEvents.FirstAsync(e => e.AuditId == audit.Id);
            db.AuditAuthorizationGateEvents.Remove(gateEvForDel);
            var appDelEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
            Assert.Equal("23514", appDelEx.SqlState);
        }
    }
}

