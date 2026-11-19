# PostgreSQL Concurrency, Locking & Data Integrity Report — V1

**Target Engine:** PostgreSQL `18.6` (`127.0.0.1:55432`, `zu_iso_v1_verify_20261113_2130`)  
**API Instance:** `ZU.IsoSystem.Api` (`http://127.0.0.1:5199`)  
**Scope Statement:** Concurrency checks below reflect targeted **5-way parallel request races** per scenario executed in Phase 6. They establish locking/uniqueness/idempotency correctness at `n=5` concurrency and are **NOT** high-load benchmark or throughput stress proof.

---

## 1. Parallel API Concurrency Tests on PostgreSQL 18.6 (`n = 5`)

| Scenario ID | Operation Raced (5 Parallel Requests) | Result Breakdown | PostgreSQL Mechanism Exercised | Verdict |
|---|---|---|---|---|
| `P6-02` | `T-03` (`EvidenceCollection` -> `Assessment`) transition on the same Audit | **1 succeeded (`HTTP 200`)**<br>**4 rejected (`HTTP 409 INVALID_TRANSITION_SEQUENCE`)** | Optimistic/atomic transition serialization in `AuditService` + PostgreSQL row update | **PASS** |
| `P6-03` | Create duplicate evidence document code `HC-CONC-UNIQUE-01` | **1 succeeded (`HTTP 201`)**<br>**4 rejected (`HTTP 409 EVIDENCE_DUPLICATE_DOCUMENT_CODE`)** | Unique index `uq_unit_doc_code` conflict handling | **PASS** |
| `P6-04` | `POST /api/v1/cap/events` (`ActionPlanSubmitted`) on Finding `#2` with 5 distinct idempotency keys | **1 succeeded (`HTTP 200`, `seq=2`, `replay=False`)**<br>**4 rejected (`HTTP 409 CAP_ILLEGAL_STATE_TRANSITION`)** | Advisory lock & serialization inside PL/pgSQL `fn_submit_cap_event` | **PASS** |
| `P6-05` | `POST /api/v1/cap/events` (`ActionPlanApproved`) on Finding `#2` with identical idempotency key `f2-approve-same-key` | **1 committed (`HTTP 200`, `seq=3`, `replay=False`, `eventId=e1fdbf8d-13d9-495a-bbe2-b96fd89e90d0`)**<br>**4 replayed idempotently (`HTTP 200`, `seq=3`, `replay=True`, same `eventId`)** | Advisory lock + idempotency key deduplication inside `fn_submit_cap_event` | **PASS** |

---

## 2. Direct PostgreSQL Trigger, FK & Transaction Rollback Integrity (`P6-06`–`P6-12`)

Direct SQL statements executed against PostgreSQL `18.6` (`phase6_triggers.log`) verified:

1. **CAP Event Store Immutability (`P6-06`/`P6-07`):**
   - Direct `UPDATE` and `DELETE` on `audit_finding_action_events` were blocked by trigger `trg_enforce_cap_event_store_integrity` with error `CAP_DIRECT_BYPASS_REJECTED`.
2. **Quality Policy Immutability (`P6-08`/`P6-09`):**
   - Direct `DELETE` on `quality_policies` and `quality_policy_versions` was blocked by delete-protection triggers with error `DESTRUCTIVE_HISTORY_DELETE_FORBIDDEN`.
3. **DEV04 Controlled Rollback Protection (`P6-10`):**
   - Running `DEV04_V1_SCOPE_POLICY_AND_REPORT_ROLLBACK.sql` when persisted data existed aborted safely with:
     `ERROR: ROLLBACK_ABORTED_NON_EMPTY_TABLES: Controlled rollback refused because persisted records exist [quality_policies=2 quality_policy_versions=4 quality_policy_requirement_links=1 quality_policy_audit_links=1]`.
4. **Audit Deletion Restriction (`P6-11`):**
   - Direct `DELETE` on `audits` was blocked by PostgreSQL FK constraint:
     `update or delete on table "audits" violates RESTRICT setting of foreign key constraint "audit_scope_classifications_audit_id_fkey"`.
   - **Important Nuance (from Phase 2):** Because `TASK_02_A12_FINAL_MIGRATION.sql` failed compilation at `L376`, `workflow_transitions_audit_id_fkey`, `audit_findings_audit_id_fkey`, and `evidence_requirement_mappings_audit_id_fkey` still remain `ON DELETE CASCADE` (`confdeltype='c'`) and `audits_previous_audit_id_fkey` remains `ON DELETE SET NULL` (`confdeltype='n'`); only newer `RESTRICT` constraints prevented `audits` deletion here.
5. **Transaction Atomicity (`P6-12`):**
   - Explicit SQL `BEGIN; INSERT ...; ROLLBACK;` executed as `zu_iso_v1_verify_role` cleanly rolled back and left `0` persisted rows.

