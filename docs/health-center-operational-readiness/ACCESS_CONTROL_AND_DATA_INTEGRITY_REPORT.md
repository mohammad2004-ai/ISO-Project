# Access Control & Data Integrity Report (Workstream E)

**Repository:** `C:\Users\moham\Desktop\ISO Frontend`  
**Phase:** DEV-08 — Health Center Operational Readiness & Authorization Gate  

---

## 1. Role-Based Access Control (V1 Binding Model)

1. **`ROLE_QUALITY_MANAGER` Sole Operational Authority:**
   - Inspected controllers (`AuditsController`, `AuditReportsController`, `InstitutionalChecklistController`, `EvidenceController`, `CapController`, `PoliciesController`, `QualityOfficersController`, `StandardsController`): every mutating endpoint requires `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` (plus policy/resource checks).
   - Verified in live Chromium Playwright (`01-auth-and-governance.spec.ts`): non-QM accounts (`LEAD_AUDITOR 42015`, `QO_IT 43108`) receive restricted UI and `HTTP 403 Forbidden` on QM-only APIs.
2. **Health Center Sole Operational Pilot Unit (`HEALTH_CENTER`):**
   - Verified in `.NET` integration tests (`AuditTransitionTests`, `ApiIntegrationTests`) and live Chromium (`01-auth-and-governance.spec.ts`): non-pilot units (`PRESIDENCY`, `FAC_IT`) render in V1 read-only mode and receive `HTTP 403` on operational audit/evidence/CAP/report/checklist mutations.
3. **University-Wide Quality Officer Governance Authority:**
   - Quality Manager exclusively appoints, replaces, and removes Quality Officers university-wide (including non-pilot units such as `FAC_IT`), recording immutable `Terminated` / `Active` appointment lineage without affecting operational audit unit restrictions (`QualityOfficerTests`, Playwright `01` & `05`).

---

## 2. Data Integrity, Ownership & Concurrency Verification

1. **Historical Record Immutability:**
   - `institutional_historical_records` (`7` baseline rows) is read-only; no operational POST/PUT/DELETE endpoint exposes mutation.
2. **Evidence & Audit History Non-Destructive Preservation:**
   - `evidence_versions` and `evidence_security_scan_events` follow append-only / non-destructive lifecycle guarantees; `PendingScan` items cannot be marked `Sufficient` or close an audit (`V14_1_ScannerPostgreSqlIntegrationTests`, `EvidenceHardeningAndConcurrencyTests`, `EvidenceManagementTests`).
3. **Cross-Audit & Cross-Unit Ownership Enforcement:**
   - Verified in `InstitutionalChecklistService`, `EvidenceService`, and `CapService`: linking an evidence version or creating checklist findings validates that `evidenceVersion` belongs to the target `auditId` and rejects cross-audit references (`400 BadRequest` / `403`, verified by `Dev07OfficialChecklistTests` and `Dev07PostgreSqlChecklistIntegrationTests`).
4. **Exclusive-OR Finding Source Attribution (`DEV08-01`):**
   - `chk_audit_findings_req_or_question` (`CHECK ((iso_requirement_id IS NOT NULL) <> (checklist_question_id IS NOT NULL))`) guarantees in PostgreSQL that every finding attributes cleanly to either one ISO requirement OR one official checklist question—never both and never neither.
5. **Server-Side Audit State Machine & Optimistic Concurrency:**
   - Transitions `T-01` through `T-10` validate prerequisites server-side (`AuditTransitionTests`: 36/36 PG tests passed), including frozen SHA-256 scope snapshots, CAP closure checks, sufficiency checks, and the new DEV-08 `T-10` formal authorization gate check.
   - Concurrency controls verified across `EvidenceHardeningAndConcurrencyTests` (`11 / 11` PG tests passed).
6. **Least-Privilege PostgreSQL Roles (`V14.1`):**
   - Verified live on PostgreSQL 18.6 (`127.0.0.1:55438`) in `V14_1_ScannerPostgreSqlIntegrationTests` (`3 / 3` passed):
     - Ordinary app role (`zu_iso_test_user`) received `SQLSTATE 42501 (InsufficientPrivilege)` when attempting direct `fn_record_authoritative_security_scan(...)`, direct `UPDATE evidence_versions SET file_security_scan_status = ...`, or direct `INSERT INTO evidence_security_scan_events`.
     - Dedicated scanner role (`zu_iso_scanner_worker` inheriting `zu_iso_scanner_service`, mapped to `zu-clamav-daemon` / `ClamAV` in `trusted_security_scanner_identities`) executed scan recording transactionally.

