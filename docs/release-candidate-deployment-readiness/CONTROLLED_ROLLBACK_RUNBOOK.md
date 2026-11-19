# ZU-ISO-System — Controlled Rollback Runbook (DEV-10)

**Scope:** Reversing failed application deployments or schema upgrades without violating append-only audit integrity or re-exposing security boundaries.

---

## 1. Critical Governance & Security Invariants During Rollback

> [!CAUTION]
> **NEVER Execute `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql` Alone on a Running DEV-09.1 System:**  
> Rolling back DEV-09.1 SQL while leaving the DEV-09.1/future application active restores PostgreSQL acceptance of `provenance_status = 'ExternallyVerified'`, reopening the exact trust boundary sealed in DEV-09.1. Application rollback and DB rollback must always remain lock-step.

> [!IMPORTANT]
> **Append-Only Ledger Preservation:**  
> Production databases contain append-only ledger tables (`workflow_transitions`, `audit_finding_action_events`, `evidence_security_scan_events`, `audit_authorization_gate_events`) protected against `UPDATE`, `DELETE`, and `TRUNCATE`. Rollbacks must never silently purge audit history from live databases; restore pre-cutover backups on failed major upgrades, and capture pre-rollback forensics first.

---

## 2. Scenario A — Application-Only Rollback (No Schema Change)

1. Put reverse proxy into maintenance mode (`503`).
2. Stop Kestrel backend service and capture logs + current storage metadata checksums.
3. Restore previous signed backend release folder (`/opt/zu-iso/api.prev`) and previous static `frontend/dist.prev`.
4. Verify environment configuration (`ISO_DATABASE_CONNECTION_STRING`, `JwtSettings__SecretKey`, `InstitutionalAuthorization__ActiveAcademicCycle`).
5. Start Kestrel service, verify `GET /api/v1/health` JSON reports `status == "Healthy"`, remove maintenance mode.

---

## 3. Scenario B — Cutover Upgrade Rollback (Before Production Traffic)

If a freshly executed migration fails postflight assertions prior to traffic cutover:
1. Keep traffic offline (maintenance mode active).
2. Restore the pre-cutover PostgreSQL binary/logical snapshot (`pg_restore`) + matching filesystem snapshot (`EvidenceRootPath`, `V1WorkspaceSettings:StorageRootPath`).
3. Alternatively, for localized surgical step reversal validated in DEV-10 (`DEV-09.1` -> re-apply verified on port `55441`), execute reverse rollback scripts **strictly in reverse chronological order** (`*_ROLLBACK.sql`):
   1. `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql` *(pair strictly with rolling back DEV-09.1 binaries)*
   2. `DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_ROLLBACK.sql`
   3. `DEV08_OPERATIONAL_READINESS_AND_GATE_ROLLBACK.sql`
   4. `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql`
   5. `DEV06_V1_AI_ADVISORY_TRACEABILITY_ROLLBACK.sql`
   6. `DEV04_V1_SCOPE_POLICY_AND_REPORT_ROLLBACK.sql`
   7. `V14_CAP_STAGE_AB_POST_V14_1_ROLLBACK.sql`
   8. `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK.sql`
   9. `TASK_02_A12_FINAL_ROLLBACK.sql`
   10. `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_ROLLBACK.sql`

> [!WARNING]
> Rolling back `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` removes V14.1 security scan ledger protections and triggers. If production data was already recorded after cutover, **full point-in-time / pre-cutover snapshot restore + forensic export** is mandatory rather than `*_ROLLBACK.sql` DDL teardown.

---

## 4. Rollback Verification Checklist

- [ ] Application health JSON confirms `status == "Healthy"` and `database == "Connected"`.
- [ ] `POST /api/v1/evidence/versions/<guid>/security-scan` still fails closed (`403`).
- [ ] Existing Quality Manager credentials authenticate cleanly.
- [ ] Table/trigger inventory matches target version (`46` base tables at DEV-09.1 baseline).

