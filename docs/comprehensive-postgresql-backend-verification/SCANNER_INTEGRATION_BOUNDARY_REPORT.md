# Security Scanner Integration Boundary Report — V1

**Status:** Fail-Closed Boundary Verified; Production University Scanner Integration Contract Pending  
**Relevant Files Examined:**
- `backend/ZU.IsoSystem.Api/Program.cs` (`L1-178`)
- `backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs` (`L375-474`)
- `backend/ZU.IsoSystem.Api/Services/Security/NpgsqlAuthoritativeSecurityScanGateway.cs` (`L1-195`)
- `backend/ZU.IsoSystem.Api/Models/Configuration/UniversityScannerHttpIntegrationSettings.cs` (`L1-28`)
- `backend/ZU.IsoSystem.Api/Models/Configuration/EvidenceSettings.cs` (`L1-17`)
- `backend/ZU.IsoSystem.Api.Tests/V14_1_ScannerPostgreSqlIntegrationTests.cs` (`L1-280`)
- `backend/ZU.IsoSystem.Api.Tests/EvidenceOptionBAndScannerTests.cs` (`L535`, `L567`, `L1392`)
- `backend/ZU.IsoSystem.Api.Tests/AdversarialRemediationTests.cs` (`L599`)

---

## 1. Fail-Closed Runtime Verification on Live API + PostgreSQL 18.6

Live HTTP calls to `POST /api/v1/evidence/versions/{id}/security-scan` were tested against `http://127.0.0.1:5199`:

1. **Unauthenticated Request:** Returned **HTTP `403`**, error code `EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED`:
   `مخطط المصادقة المخصص (UniversityScannerAuth) غير مسجل. حالة العقد: 'PENDING_UNIVERSITY_INTEGRATION_CONTRACT'.`
2. **Authenticated Quality Manager Request (`ROLE_QUALITY_MANAGER` JWT):** Returned **HTTP `403`**, error code `EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED` with the same fail-closed contract message.

### Code Inspection Verification (`EvidenceController.cs:375-474`, `Program.cs`, `UniversityScannerHttpIntegrationSettings.cs`)
- `UniversityScannerHttpIntegrationSettings.cs` defines `PendingContractStatus = "PENDING_UNIVERSITY_INTEGRATION_CONTRACT"` and `RequiredUniversityAuthenticationScheme = "UniversityScannerAuth"`.
- `Program.cs` registers `NpgsqlAuthoritativeSecurityScanGateway` as `IAuthoritativeSecurityScanGateway`, and intentionally does **NOT** register authentication scheme `UniversityScannerAuth`.
- `EvidenceController.cs` (`L375-474`) enforces `UniversityScannerAuth` + `ROLE_SECURITY_SCANNER_SERVICE` + absence of `employee_number` + `client_id`/`azp` validation, failing closed whenever `UniversityScannerAuth` is unregistered.
- `AuthService.cs` (`L1-170`) explicitly blocks `ROLE_SECURITY_SCANNER_SERVICE` from human login.

---

## 2. Database Gateway Privilege Separation & SQL Execution Blocker

### Gateway Code Inspection (`NpgsqlAuthoritativeSecurityScanGateway.cs:1-195`)
- Executes `public.fn_record_authoritative_security_scan(...)` strictly over a dedicated scanner connection (`ISO_SCANNER_DATABASE_CONNECTION_STRING`) bound to `zu_iso_scanner_service`.
- Explicitly rejects standard app/test/superuser usernames (`zu_iso_user`, `zu_iso_test_user`, `postgres`, `public`).

### Database Migration Gap (`V14_1` Aborted)
- The database schema additions required by the scanner contract (`evidence_versions.security_scanned_at_utc` and `V14_1` non-CAP history protections) reside in `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql`.
- Because `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` and `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` hardcode a `current_database() = 'zu_iso_test_db'` identity guard (`DB_IDENTITY_GUARD_ABORT`), `V14_1` could not execute on `zu_iso_v1_verify_20261113_2130`, leaving `evidence_versions.security_scanned_at_utc` absent in PostgreSQL during this run.

---

## 3. Clear Separation of Real PostgreSQL Verification vs Offline/Mocked Coverage

| Verification Layer | Observed Evidence | Classification |
|---|---|---|
| Live HTTP fail-closed auth boundary (`POST /api/v1/evidence/versions/{id}/security-scan`) | Tested live against `127.0.0.1:5199` (anonymous & QM JWT -> `HTTP 403 EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED`) | **PostgreSQL-Era Runtime Verified (Fail-Closed)** |
| `V14_1_ScannerPostgreSqlIntegrationTests` (`3` tests) | Failed on isolated PG with `SAFETY ABORT: Target database 'zu_iso_v1_verify_20261113_2130' is rejected` | **Unverified on Isolated PG (Guard Blocked)** |
| `EvidenceOptionBAndScannerTests` (`L535` `FakeAuthoritativeScanGateway`, `L567` `MockScannerDbConnection`, `L1392` `FakeDedicatedAuthService`) & `AdversarialRemediationTests` (`L599` `Fake...`) | Executed offline with in-memory/mock doubles during offline regression | **Test-Double / Offline Only (NOT PostgreSQL Proof)** |
| Real external University Scanner HTTP client (`UniversityScannerAuth` OIDC/mTLS contract) | Contract status `PENDING_UNIVERSITY_INTEGRATION_CONTRACT` | **Unimplemented / Pending University Integration Contract** |

