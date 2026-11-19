# ExternallyVerified SQL & API Bypass Tests (DEV-09.1)

**Verification Environment:** Disposable PostgreSQL 18.6 cluster on `127.0.0.1:55440`, database `zu_iso_test_db`, tested both via `psql` (`postgres` owner/superuser and `zu_iso_test_user` ordinary app role) and via live xUnit integration test `Dev09PostgreSqlProvenanceIntegrationTests.PostgreSql_Dev091_RejectsExternallyVerified_InsertAndUpdate_AndEnforcesEventLogAppPrivileges`.

---

## 1. Pre-DEV-09.1 Gap Identified

In DEV-09, `'ExternallyVerified'` existed as a reserved future provenance value in `chk_audit_auth_gate_provenance_enum`, `chk_audit_auth_gate_authorized_provenance`, `chk_official_report_finalized_auth_snapshot`, `fn_dev09_enforce_auth_gate_invariants`, `fn_dev08_require_authorized_gate_for_report`, `fn_dev08_require_authorized_gate_for_closure`, and `AuditAuthorizationGatePolicy.ValidAuthorizingProvenances` even though `ExternalVerificationSupported = false`. While the API DTO never allowed a client to request `ProvenanceStatus` directly, direct SQL `INSERT` or `UPDATE` setting `provenance_status = 'ExternallyVerified'` would have satisfied DEV-09 constraints and triggers.

---

## 2. Observed `psql` & Trigger/Constraint Bypass Results

All direct SQL attempts executed on `127.0.0.1:55440` (`zu_iso_test_db`) after applying [DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql):

| Test Case | DB Role | Operation Tested | Observed `SQLSTATE` | Observed Constraint / Function & Error Message | Outcome |
|---|---|---|---|---|---|
| `EV1_POSTGRES_UPDATE_AUTH` | `postgres` (owner/superuser) | `UPDATE audit_authorization_gates SET authorization_status='AuthorizedByReference', provenance_status='ExternallyVerified', ...` | **`23514`** | `fn_dev09_enforce_auth_gate_invariants()`: `DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED: provenance_status ExternallyVerified is disabled in V1 while ExternalVerificationSupported = false.` | **Blocked** |
| `EV2_POSTGRES_UPDATE_PENDING` | `postgres` (owner/superuser) | `UPDATE audit_authorization_gates SET provenance_status='ExternallyVerified'` (keeping `PendingCurrentAuthorization`) | **`23514`** | `fn_dev09_enforce_auth_gate_invariants()`: `DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED: provenance_status ExternallyVerified is disabled in V1 while ExternalVerificationSupported = false.` | **Blocked** |
| `EV3_POSTGRES_INSERT_GATE` | `postgres` (owner/superuser) | `INSERT INTO audit_authorization_gates (..., provenance_status='ExternallyVerified', ...)` | **`23514`** | `fn_dev09_enforce_auth_gate_invariants()`: `DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED` | **Blocked** |
| `EV4_APP_UPDATE_AUTH` | `zu_iso_test_user` (app role) | `UPDATE audit_authorization_gates SET provenance_status='ExternallyVerified'` | **`23514`** | `fn_dev09_enforce_auth_gate_invariants()`: `DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED` | **Blocked** |
| `EV5_POSTGRES_EVENT_INSERT` | `postgres` (owner/superuser) | `INSERT INTO audit_authorization_gate_events (..., new_provenance_status='ExternallyVerified', ...)` | **`23514`** | `CHECK` constraint `chk_audit_auth_gate_events_no_external_v1` violation | **Blocked** |
| `EV6_POSTGRES_REPORT_SNAPSHOT_EXT` | `postgres` (owner/superuser) | `INSERT INTO official_audit_reports (..., report_status='Finalized', authorization_provenance_snapshot='ExternallyVerified', ...)` | **`23514`** | `fn_dev08_require_authorized_gate_for_report()`: `DEV08_REPORT_FINALIZATION_REQUIRES_CURRENT_AUTHORIZATION: Audit ... lacks validated active-cycle QmAttestedWithSupportingDocument authorization.` | **Blocked** |
| Replica-Mode `UPDATE` on `audit_authorization_gates` (rolled back) | `postgres` (superuser with triggers suppressed) | `SET LOCAL session_replication_role = 'replica'; UPDATE audit_authorization_gates SET provenance_status = 'ExternallyVerified';` | **`23514`** | Table `CHECK` constraint `chk_audit_auth_gate_provenance_enum` (`new row for relation "audit_authorization_gates" violates check constraint`) | **Blocked** |
| Replica-Mode `INSERT` on `official_audit_reports` (rolled back) | `postgres` (superuser with triggers suppressed) | `SET LOCAL session_replication_role = 'replica'; INSERT INTO official_audit_reports (..., report_status='Finalized', authorization_provenance_snapshot='ExternallyVerified', ...)` | **`23514`** | Table `CHECK` constraint `chk_official_report_finalized_auth_snapshot` | **Blocked** |

---

## 3. Automated Regression Coverage (.NET Unit + Live PostgreSQL)

- **Offline Unit Test (`Dev09AuthorizationProvenanceTests.Dev091_ExternallyVerified_IsRejectedAsAuthorizingProvenance_AndTerminologyIsExplicit`):**  
  Simulates a tampered storage row containing `ProvenanceStatus = "ExternallyVerified"` and `AuthorizationStatus = "AuthorizedByReference"`. `AuditReportService.FinalizeOfficialReportAsync` fails closed with `AuditTransitionErrorCodes.AuditAuthorizationRequired` mentioning `'ExternallyVerified'`, and `GetAuditChecklistWorkspaceAsync` returns `ExternalVerificationSupported = false` with explicit `QM-attested document reference` disclosures in English and Arabic.
- **Live PostgreSQL Integration Test (`Dev09PostgreSqlProvenanceIntegrationTests.PostgreSql_Dev091_RejectsExternallyVerified_InsertAndUpdate_AndEnforcesEventLogAppPrivileges`):**  
  Executes against `zu_iso_test_db` on `127.0.0.1:55440` as `zu_iso_test_user` and asserts `PostgresException.SqlState == "23514"` on `UPDATE` (both `AuthorizedByReference` and `PendingCurrentAuthorization`), `INSERT` into `audit_authorization_gates`, and `INSERT` into `audit_authorization_gate_events`, while confirming normal `QmAttestedWithSupportingDocument` authorization and PDF/DOCX export continue to pass.

