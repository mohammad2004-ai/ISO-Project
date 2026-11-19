# ZU-ISO-System — Production Security Configuration & Hardening (DEV-10)

**Classification:** Release Engineering Security Baseline  
**Application Target:** .NET 10 Web API (`backend/ZU.IsoSystem.Api/`) + Vite/React SPA (`frontend/`)

---

## 1. Secret & Environment Variable Catalog

All secrets must be injected via environment variables, systemd/IIS encrypted environment stores, or a vault — **never** committed in `appsettings.json` or source control.

| Key / Env Variable | Source Code Consumer | Production Requirement |
| :--- | :--- | :--- |
| `ISO_DATABASE_CONNECTION_STRING` (fallback `ConnectionStrings:IsoDatabase`) | `Program.cs` L24–25 | Must point to `zu_iso_db` using least-privilege app login (e.g., `zu_iso_user`) with `Ssl Mode=Require` (or `VerifyFull`) in production; replace placeholder `YOUR_DATABASE_PASSWORD`. |
| `ISO_SCANNER_DATABASE_CONNECTION_STRING` (fallback `ConnectionStrings:SecurityScannerDatabase`) | `Program.cs` L29–30, `NpgsqlAuthoritativeSecurityScanGateway.cs` | Dedicated scanner PostgreSQL connection using university scanner login granted `zu_iso_scanner_service`. **Must NOT** use `zu_iso_user`, `zu_iso_test_user`, `postgres`, or `public` (enforced at runtime). |
| `JWT_SECRET_KEY` or `JwtSettings__SecretKey` | `Program.cs` L82–103 | Fail-closed at startup: must be `>= 32` characters/bytes; minimum 256-bit cryptographically random secret. |
| `ASPNETCORE_ENVIRONMENT` | ASP.NET Core Host | Must be `Production` (disables `MapOpenApi()` dev exposure from `Program.cs` L161–164). |
| `AllowedHosts` | `appsettings.json` L2 | Replace `*` with exact Zarqa University FQDN(s) (semicolon-separated). |
| `EvidenceSettings__EvidenceRootPath` | `EvidenceSettings.cs` | Dedicated non-web-root persistent volume outside `AppContext.BaseDirectory` (default relative `"storage/evidence"`, limits: `15 MB` file, `250 MB` audit cumulative, `50 MB` OpenXML decompressed, `500` zip entries). |
| `V1WorkspaceSettings__StorageRootPath` | `appsettings.json` L22 | Dedicated persistent directory for workspace artifacts (default `"App_Data/v1_workspace"`). |
| `InstitutionalAuthorization__ActiveAcademicCycle` | `InstitutionalAuthorizationSettings.cs` | Explicitly `"2026/2027"`; fail-closed if missing, blank, or historical (`2025/2026`). Must stay aligned with PG table `public.institutional_cycle_config`. |
| `AiServiceSettings__Enabled` / `BaseUrl` | `appsettings.json` L24–28 | Optional advisory-only service (`http://127.0.0.1:8001`); set `Enabled=false` if no AI sidecar is deployed in production. |

---

## 2. Production Hosting & Code-Level Prerequisites Observed

Direct inspection of `Program.cs` and `HealthController.cs` identified four concrete hosting configuration gaps that must be addressed before internet/intranet cutover:

1. **Hardcoded Dev CORS Origins (`Program.cs` L140–149):**
   - `AllowFrontend` currently allows `http://localhost:5173`, `http://localhost:3000`, `http://127.0.0.1:5173`. Production deployments **not** serving UI and `/api` from the same reverse-proxy origin require updating `Cors` via configuration before tag freeze, OR serving both UI and API through a single HTTPS same-origin reverse proxy (recommended).
2. **TLS / Reverse-Proxy Headers (`Program.cs` L119, L161–181):**
   - `options.RequireHttpsMetadata = false` is set in `Program.cs` L119, and `UseForwardedHeaders()`, `UseHttpsRedirection()`, and `UseHsts()` are not registered in `Program.cs`.
   - Production must terminate TLS 1.2/1.3 at the university reverse proxy (Nginx / IIS ARR) or enable HTTPS redirection/HSTS + forwarded headers in `Program.cs` prior to public exposure.
3. **Health Endpoint Status Code & Diagnostics (`HealthController.cs` L19–45):**
   - `GET /api/v1/health` returns **HTTP `200 OK`** even when DB connectivity fails (`{ "status": "Degraded", "database": "Disconnected", "error": ex.ToString() }`).
   - Operational monitoring probes **must** assert JSON body `.status == "Healthy"` rather than HTTP status code alone, and external reverse proxies should restrict or sanitize `/api/v1/health` responses so stack traces are never exposed externally.
4. **External Security Scanner HTTP Authentication Boundary (`EvidenceController.cs` L378–445, `UniversityScannerHttpIntegrationSettings.cs`):**
   - Route `POST /api/v1/evidence/versions/{versionId:guid}/security-scan` requires `UniversityScannerAuth` authentication scheme, `ROLE_SECURITY_SCANNER_SERVICE` role, and absence of `employee_number` claim.
   - Because `UniversityScannerAuth` is intentionally unregistered (`ContractStatus = "PENDING_UNIVERSITY_INTEGRATION_CONTRACT"`), any valid DTO request returns HTTP **`403`** (`EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED`, verified live on `127.0.0.1:5299`).

---

## 3. Defense-in-Depth Trust Layers (Verified DEV-09 / DEV-09.1)

| Layer | Enforced Boundary | Verification |
| :--- | :--- | :--- |
| **RBAC & V1 Scope** | Only `ROLE_QUALITY_MANAGER` performs operational writes; pilot audit/evidence/CAP/policy/report writes are restricted to `HEALTH_CENTER`. | `.NET` unit + PG + Playwright E2E `01`/`03` |
| **Evidence Scan Gate** | Uploads default to `PendingScan` / `PendingValidation`; ordinary app role cannot mark `Passed` or mutate scan ledger; only dedicated `zu_iso_scanner_service` role can call `fn_record_authoritative_security_scan`. | `V14_1_ScannerPostgreSqlIntegrationTests` (`3/3`) |
| **Formal Audit Gate Provenance (DEV-09 / DEV-09.1)** | Distinguishes format vs supporting SHA-256 document vs cycle/unit applicability; blocks placeholder refs (`TOP-0365`, `PENDING`) and historical cycles (`2025/2026`). | `Dev08`/`Dev09`/`Dev091` suites + PG `55441` |
| **Reserved Future Verification Guard (`ExternalVerificationSupported = false`)** | API policy + PostgreSQL `CHECK` constraints (`chk_audit_auth_gate_*_no_external_v1`) + `BEFORE INSERT OR UPDATE` trigger reject `ExternallyVerified` across API & raw SQL. | `Dev09AuthorizationProvenanceTests` + `Dev09PostgreSqlProvenanceIntegrationTests` |
| **Authorization Decree Reference Separation** | Authorization gate `SourceDocumentId` and optional metadata `SourceDocumentSha256` reference externally archived university decrees (no binary decree upload in V1) and remain strictly separated from `evidence_versions` evidence uploads (`V1WorkspaceSettings:StorageRootPath` stores workspace AI advisory/policy/workspace files). | DEV-09.1 + `AuditChecklistModal.tsx` L398–486 |
| **Ledger Immutability** | Append-only event tables (`workflow_transitions`, `audit_finding_action_events`, `evidence_security_scan_events`, `audit_authorization_gate_events`) block `UPDATE`, `DELETE`, and `TRUNCATE`. | PostgreSQL triggers verified in PG suites |

