# ZU-ISO-System — Remaining External University Dependencies (DEV-10)

The software release candidate has completed internal, PostgreSQL, and full-stack browser verification within isolated disposable infrastructure. The following **four (4) external dependencies** remain outside the codebase and depend strictly on Zarqa University decisions, credentials, and infrastructure before live production cutover and formal audit execution:

---

## Dependency 1 — University Security Scanner Service Contract (`PENDING_UNIVERSITY_INTEGRATION_CONTRACT`)

- **Current Codebase State:**
  - `UniversityScannerHttpIntegrationSettings.ContractStatus = "PENDING_UNIVERSITY_INTEGRATION_CONTRACT"`.
  - HTTP callback `POST /api/v1/evidence/versions/{versionId:guid}/security-scan` rejects all requests with HTTP `403` (`EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED`) until authentication scheme `"UniversityScannerAuth"` is registered in ASP.NET Core.
  - Database procedure `fn_record_authoritative_security_scan` is ready and verified with a simulated worker (`zu_iso_scanner_worker`), enforcing dedicated role `zu_iso_scanner_service`.
- **What Zarqa University Must Provide:**
  1. Malware/AV scanner engine deployment & service-to-service authentication protocol (IdP/JWKS issuer + audience, mTLS certificate authority, or signed service principal matching `UniversityScannerAuth`).
  2. Production PostgreSQL scanner service login credentials, role grant `GRANT zu_iso_scanner_service TO <prod_scanner_login>`, and row registration in `public.trusted_security_scanner_identities`.

---

## Dependency 2 — Real `2026/2027` Health Center Audit Authorization & Decree Document

- **Current Codebase State:**
  - `InstitutionalAuthorizationSettings.ActiveAcademicCycle = "2026/2027"` and DB provenance enforcement (`DEV-08`/`DEV-09`/`DEV-09.1`) block placeholder references (`TOP-0365`, `PENDING`) and historical cycles (`2025/2026`).
  - No fabricated institutional authorization document exists in the codebase.
- **What Zarqa University Must Provide:**
  1. Official university-issued formal internal audit authorization decree for `HEALTH_CENTER` in academic cycle `2026/2027`.
  2. The Quality Manager must record the real institutional reference code, externally archived decree metadata (`SourceDocumentId`, issuing authority, title, issue date, and optional metadata `SourceDocumentSha256`), and explicit QM attestation in the authorization gate before any formal Health Center audit report is finalized or closed (V1 does not provide a decree PDF upload/retrieval endpoint).

---

## Dependency 3 — Production Hosting Infrastructure, TLS, CORS & DB Cutover Decisions

- **Current Codebase State:**
  - `Program.cs` has hardcoded dev CORS origins (`localhost:5173`, `localhost:3000`, `127.0.0.1:5173`), `RequireHttpsMetadata = false`, and `appsettings.json` `"AllowedHosts": "*"`.
  - Five `V14_1_*` SQL scripts enforce `IF current_database() IS DISTINCT FROM 'zu_iso_test_db' THEN RAISE EXCEPTION`.
  - Repository working tree is uncommitted relative to `HEAD ab426c2cd1a368417f5838d8e9f8b994dea39b83`.
- **What Zarqa University IT Must Complete:**
  1. Approve production FQDN, TLS 1.2/1.3 certificates, reverse-proxy routing (same-origin `/api` proxy or production CORS update in `Program.cs`), and vault secrets (`ISO_DATABASE_CONNECTION_STRING`, `ISO_SCANNER_DATABASE_CONNECTION_STRING`, `JwtSettings__SecretKey`).
  2. Approve clean release-candidate Git commit & tag (excluding `secrete/`, `scratch/`, `database/backups/`, `diag*.txt`) and authorized adaptation of V14.1 DB-name guards if targeting `zu_iso_db`.
  3. Provision real Zarqa University organizational units, staff employee numbers, and initial Quality Manager credentials (zero test passwords).

---

## Dependency 4 — Optional AI Service Provisioning & Governance (Advisory-Only)

- **Current Codebase State:**
  - `appsettings.json` configures `AiServiceSettings:BaseUrl = "http://127.0.0.1:8001"` and `Enabled = true`.
  - AI remains strictly optional, decoupled, and non-authoritative (`DEV-06` traceability schema only).
- **What Zarqa University Must Decide:**
  - Either provision and accredit an internal AI sidecar service at the configured endpoint OR set `AiServiceSettings__Enabled=false` in production environment settings (recommended unless an approved internal AI endpoint is ready).

