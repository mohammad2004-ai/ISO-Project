# Scanner Integration Boundary Report (Workstream D)

**Repository:** `C:\Users\moham\Desktop\ISO Frontend`  
**Phase:** DEV-08 — Health Center Operational Readiness & Authorization Gate  
**External Integration Contract Status:** `PENDING_UNIVERSITY_INTEGRATION_CONTRACT`

---

## 1. Current Verified State of the Security Scanner Boundary

Inspection of `backend/ZU.IsoSystem.Api/Models/Configuration/UniversityScannerHttpIntegrationSettings.cs`, `Program.cs`, and `V14_1` database hardening confirms:

1. **Contract Status Remains Fail-Closed & Explicit:**
   - `UniversityScannerHttpIntegrationSettings.PendingContractStatus` equals `"PENDING_UNIVERSITY_INTEGRATION_CONTRACT"`.
   - `RequiredUniversityAuthenticationScheme` equals `"UniversityScannerAuth"`.
   - No speculative external endpoint URL, mock cloud API, or fabricated service credentials exist in source control.
2. **Evidence Upload Fail-Closed Gate:**
   - Uploaded files enter `PendingScan` (`EvidenceVersions`).
   - While in `PendingScan` (when the external university scanner has not recorded an authoritative `Passed` verdict via the trusted scanner DB role `zu_iso_scanner_service`), the system blocks sufficiency evaluation (`Sufficient`), requirement/evidence mapping reliance, and formal audit closure (`EvidenceOptionBAndScannerTests`, `EvidenceManagementTests`, `Playwright 03`).
3. **Simulation Boundaries Honored Honestly:**
   - In disposable E2E (`e2e/helpers/db.ts`), scanner completion is explicitly labeled as isolated test worker simulation (`SIMULATED_E2E_TEST_SCAN_ONLY: ClamAV worker simulation in isolated disposable DB`) connecting as `zu_iso_scanner_worker` to call `fn_record_authoritative_security_scan(...)`.
   - In `V14_1_ScannerPostgreSqlIntegrationTests` (`3 / 3` PG passed), transactional execution via `zu_iso_scanner_worker` and privilege denial against `zu_iso_test_user` were verified directly against PostgreSQL 18.6 without claiming live university HTTP AV connectivity.

---

## 2. Exact Prerequisites Required from Zarqa University IT Before Production Cutover

Before switching the external scanner boundary from `PENDING_UNIVERSITY_INTEGRATION_CONTRACT` to live university malware scanning:

1. **Approved Scanner Architecture & Endpoint Specification:**
   - Confirm push webhook/callback vs. pull worker daemon model, base URL(s), TLS requirements (internal CA/mTLS), timeout SLAs, and retry/idempotency headers.
2. **Authentication & Trusted Identity Registration:**
   - Provision non-human service authentication credentials (`UniversityScannerAuth` / mTLS client cert / signed HMAC or bearer token) and register the approved `scanner_identity` and `approved_scanner_name` inside `public.trusted_security_scanner_identities` bound strictly to a dedicated PostgreSQL role (`zu_iso_scanner_service` member) separate from the web application DB role.
3. **Scan Result Payload Contract & Verdict Taxonomy:**
   - Signed/correlatable JSON payload including `evidence_version_id`, `scanned_file_sha256` (must match stored SHA-256 or fail-closed), `scan_result` (`Passed` vs `Quarantined`/`Infected`/`Failed`), `scanner_engine_version`, `scanned_at_utc`, and `scan_report_correlation_id`.
4. **Quarantine & Incident Handling Policy:**
   - University IT SOC decision on quarantine file retention/disposal when a scan returns `Failed` / infected, plus operational monitoring alerts when scans exceed SLA latency.
5. **Isolated Staging Verification:**
   - End-to-end staging test with EICAR test payload + clean PDF payload proving `Quarantined` blocks download & sufficiency while `Passed` unlocks normal workflow.

