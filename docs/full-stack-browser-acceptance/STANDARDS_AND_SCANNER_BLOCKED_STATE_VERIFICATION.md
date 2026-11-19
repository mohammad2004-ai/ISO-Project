# Standards Catalog Honesty & Security Scanner Fail-Closed Verification

**Mission Boundaries:**
1. Official `ISO_21001_2025` remains honestly unpopulated (`0` requirements) and unratifiable. No official clauses were fabricated.
2. No external university malware scanner HTTP contract exists (`PENDING_UNIVERSITY_INTEGRATION_CONTRACT`), and real institutional scanning is NOT claimed. All clean scan results on evidence `v1` were explicitly marked as isolated disposable-DB test-double simulations executed as `zu_iso_scanner_worker` (`SET LOCAL ROLE zu_iso_scanner_service`).

---

## 1. Standards Catalog Blocked States & Honesty Verification (`02-standards-and-scope.spec.ts`)

| Check ID | Target Standard | UI Behavior Observed | Backend HTTP / DB Behavior Verified | Classification |
|---|---|---|---|---|
| **STD-BLK-01** | `ISO_21001_2025` (`88888888-9999-9999-9999-999999999999`, `0` requirements) | Displays explicit honest empty-state notice (`zero requirements` / non-fabrication notice); ratify button disabled | `POST /api/v1/standards/{id}/ratify` rejected with `[400, 409, 422]`; `catalog_ratifications` contains **0** rows for `ISO_21001_2025` | Pass (Fail-Closed & Honest) |
| **STD-BLK-02** | `ISO_9001_2015` (`99999999-9999-9999-9999-999999999999`, `5` requirements) | Entering placeholder decree `'PENDING'` displays explicit validation error in Standards tab | `POST /api/v1/standards/{id}/ratify` with `{ ratificationDecreeRef: 'PENDING' }` returned **HTTP 400**; remains unratified (`NULL` in `catalog_ratifications`) | Pass (Placeholder Decree Blocked) |
| **STD-BLK-03** | Duplicate / Revoked Ratification (`BROWSER-DEF-02` fix + test) | Already-ratified (`Officially Ratified`) or `Revoked` standards disable re-ratification controls | Service/controller catches duplicate/revoked transition cleanly and returns **HTTP 409 Conflict** instead of PG `P0001` HTTP `500` (`DuplicateOrRevokedCatalogRatification_Returns409ConflictAtServiceAndController` passes) | Pass (Remediated & Verified) |
| **STD-BLK-04** | Incomplete Audit Scope Snapshot Ratification (`E2E_SYNTH_2026`) | Prior to classifying all requirements, `Ratify & Freeze` button stays disabled in `AuditScopeModal` | `POST /api/v1/audits/{id}/scope/ratify` returned `[400, 422]` until both `SYNTH-REQ-01` (`Applicable`) and `SYNTH-REQ-02` (`NotApplicable` + justification) were saved | Pass (Incomplete Scope Blocked) |
| **STD-PG-02** | Ordinal Snapshot Determinism on PostgreSQL | `AuditScopeModal` displays requirements in ordinal order after `.ToListAsync()` materialization | Explicit PG regression tests `V1_Pg02_ScopeRatify_*` (`2/2` pass) assert `REQ-A-01 < REQ-B-10 < REQ-a-02` sorted via `StringComparer.Ordinal` after materialization | Pass (PG Regression Verified) |

---

## 2. Security Scanner Fail-Closed Boundary Verification (`03-health-center-full-workflow-and-scanner.spec.ts` + `V14_1_ScannerPostgreSqlIntegrationTests`)

1. **Default `PendingScan` State on New Upload:**
   - Uploading Evidence `v2` (`5694a4e7-8086-42fd-a8ba-52146ef61007`, `sha256 = 7a640611a977c832dfdf752ba6f0aff19871798a2bf775423ce3d5c6129e356f`) persisted `file_security_scan_status = 'PendingScan'`, `scanner_identity = NULL`, and was never auto-promoted to `Passed` or `Sufficient`.
   - In `EvidenceWorkspaceModal`, `v2` visibly displays `PendingScan` status and gates sufficiency evaluation controls so QM cannot approve or mark an unscanned upload as sufficient.
2. **QM Impersonation & Direct Scanner Bypass Blocked:**
   - No UI control allows a human user (including `ROLE_QUALITY_MANAGER`) to self-assert a clean security scan.
   - `V14_1_ScannerPostgreSqlIntegrationTests` (`3/3` passed on disposable `55434/zu_iso_test_db`) directly verified against PostgreSQL `18.6` triggers/permissions that `zu_iso_test_user` receives `InsufficientPrivilege` (`42501`) on `fn_record_authoritative_security_scan` and direct scan-event writes, and cannot insert `PendingScan` rows with invalid lifecycles (`Revoked` / `Superseded`).
3. **External University Scanner Contract Remains Pending (`V1-PG-09`):**
   - `UniversityScannerHttpIntegrationSettings` keeps `ContractStatus = 'PENDING_UNIVERSITY_INTEGRATION_CONTRACT'` and scheme `'UniversityScannerAuth'` unregistered (fail-closed HTTP `403`).
4. **Test-Only Simulated Scan Step (Clearly Segregated):**
   - Strictly inside disposable test DB `127.0.0.1:55434/zu_iso_test_db`, `simulateAuthoritativeScannerPassed()` connected as `zu_iso_scanner_worker` (`SET LOCAL ROLE zu_iso_scanner_service`) to transition `v1` (`0c7e28af-7b88-4b39-809f-3011e87cfbf2`) to `Passed`, enabling legal completion of the downstream workflow test without weakening production scanner gates.

