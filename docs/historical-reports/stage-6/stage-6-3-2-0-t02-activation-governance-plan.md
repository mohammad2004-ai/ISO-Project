# Stage 6.3.2.0 — T-02 Activation Governance & Implementation Plan

**Stage Type:** Architecture, Domain Governance & Implementation Planning  
**Execution Mode:** STRICT READ-ONLY (No code, database, or workflow changes)  
**Target Transition:** T-02 (`Ready → EvidenceCollection`)  
**Integrated Subsystem:** Evidence Subsystem (Completed & Hardened in Stages 6.3.1.1 – 6.3.1.3.2)  
**Production DB Status:** `zu_iso_db` 100% Untouched (0 audits, 0 versions, 0 transitions)

---

## 1. Governance Decision Register & DEC-01 Foundation

### 1.1 Governance Decision Register Summary

| Decision ID | Domain & Scope | Approved Project Choice | Institutional Status |
| :--- | :--- | :--- | :--- |
| **DEC-01** | Transition T-02 Authority (`Ready → EvidenceCollection`) | **Option A:** Initiated **exclusively** by `ROLE_QUALITY_MANAGER`. Lead Auditors and Quality Officers are strictly prohibited. | **Project Design Decision** (Pending formal university approval) |
| **DEC-02** | Evidence Sufficiency Evaluation Authority | Lead Auditor exclusively owns technical sufficiency evaluations (`Sufficient`, `PartiallySufficient`, `Insufficient`). Quality Manager has read-only visibility. | **Project Design Decision** (Enforced in Evidence Service) |
| **DEC-03** | Evidence Upload Authority | Quality Officers may upload evidence **only** during `EvidenceCollection` and **only** for their actively assigned organizational unit. | **Project Design Decision** (Enforced in Evidence Service) |
| **DEC-04** | Cumulative Audit Storage Limit | Audit-level ceiling fixed at 250 MB ($262,144,000\text{ bytes}$) per audit. Single file ceiling fixed at 15 MB ($15,728,640\text{ bytes}$). | Engineering Default (Subject to university IT policy) |
| **DEC-05** | Storage Deduplication & Versioning | Hash-based duplicate detection (SHA-256) per document; strict sequential integer versioning under row-level lock. | Architecture Specification (Implemented) |
| **DEC-06** | File Validation & Antivirus Guard | Strict magic-byte detection, extension whitelist, double-extension blocking, zip bomb guard (50 MB decompressed limit). | Security Specification (Implemented) |
| **DEC-07** | Storage Architecture & Provider | `IEvidenceStorageProvider` with `LocalFileSystemStorageProvider` storing binaries under deterministic hierarchical path. | Infrastructure Specification (Implemented) |
| **DEC-08** | Legacy Record Handling (`audit_id = NULL`) | 28 legacy unlinked versions preserved as `NULL` for forensic integrity; zero arbitrary attribution; zero cross-audit leakage. | Data Integrity Policy (Verified in 6.3.1.3.2) |
| **DEC-09** | Concurrency & Lock Acquisition Hierarchy | Strict row-level lock hierarchy: `audits` FOR UPDATE $\to$ `evidence_documents` FOR UPDATE. Deadlock-free guarantee. | Concurrency Specification (Verified in 6.3.1.3.2) |
| **DEC-10** | Downstream Transitions (T-03..T-10) | Transitions T-03 through T-10 remain **strictly disabled** returning HTTP 409 Conflict until corresponding modules are accepted. | Lifecycle Governance Mandate |

### 1.2 Mandatory Clarification on DEC-01 Legal Status

> [!IMPORTANT]
> **Institutional Status of DEC-01:**  
> DEC-01 is a **project design decision** adopted to unblock technical implementation and establish unambiguous authorization boundaries within the software architecture. It **must not** be described, cited, or represented as an officially enacted Zagazig University administrative regulation or approved institutional policy until formal ratification is granted by the University Quality Assurance Council and the Vice President for Academic Affairs.

---

## 2. Transition T-02 Contract Specification

### 2.1 Endpoint & Transport Contract

- **HTTP Verb & Route:** `POST /api/v1/audits/{id}/transitions`
- **Controller Method:** [`AuditsController.TransitionAudit(Guid id, [FromBody] TransitionAuditRequest request)`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L160-L249)
- **Content-Type:** `application/json`
- **Request Headers:**
  - `Authorization: Bearer <JWT_TOKEN>` (Mandatory)
  - `Idempotency-Key: <STRING>` (Optional in header if provided in request body; fallback to header if omitted in body)

### 2.2 Request & Response DTOs

#### Request Payload (`TransitionAuditRequest`):
```json
{
  "toStatus": "EvidenceCollection",
  "reason": "اعتماد بدء جمع الأدلة التشغيلية والمستندات الداعمة للتدقيق وفق الخطة المعتمدة.",
  "idempotencyKey": "T02_d4c9c4be-7b5f-4024-a980-b81efb0218c1_550e8400-e29b-41d4-a716-446655440000"
}
```

- `toStatus` (*string*, required, max 50 chars): Must equal `"EvidenceCollection"`.
- `reason` (*string*, optional, max 500 chars): Operational rationale for starting evidence collection.
- `idempotencyKey` (*string*, required via body or header, max 100 chars): Unique caller-generated idempotency token.

#### Response Payload (`AuditDetailDto` — HTTP 200 OK):
Returns the complete updated audit entity with `currentStatus: "EvidenceCollection"` and the appended transition record in the `transitions` collection.
- Response Header on Replay: `Idempotency-Replayed: true`

### 2.3 Authentication, Actor Identity & Authorization Guards

```
[Incoming Request]
       │
       ▼
1. Authentication Check: Valid JWT Bearer? ── No ──► HTTP 401 Unauthorized
       │ Yes
       ▼
2. Role Check: Roles contains "ROLE_QUALITY_MANAGER"? ── No ──► HTTP 403 Forbidden
       │ Yes (Lead Auditor & Quality Officer BLOCKED here)
       ▼
3. Active Account Check: User active in DB? ── No ──► HTTP 401 Unauthorized
       │ Yes
       ▼
4. Target Audit Exists: Audit in DB? ── No ──► HTTP 404 Not Found
       │ Yes
       ▼
5. State Machine Invariant: CurrentStatus == "Ready"? ── No ──► HTTP 409 Conflict
       │ Yes
       ▼
[Execute Transition T-02 under Audit Row Lock]
```

### 2.4 Idempotency & Replay Engine

1. **Fingerprint Calculation:** Canonical length-prefixed SHA-256 fingerprint generated via [`AuditService.ComputeTransitionFingerprint`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L584-L597):
   $$\text{Canonical} = \text{len}(A):A \,|\, \text{len}(S):S \,|\, \text{len}(R):R \,|\, \text{len}(U):U$$
2. **Pre-Lock & Post-Lock Idempotency Evaluation:**
   - Evaluated before acquiring row lock for high-throughput replay detection.
   - Re-evaluated inside the database transaction under the row lock to eliminate race conditions between concurrent requests sharing identical keys.
3. **Replay vs Conflict Scenarios:**
   - **Exact Match (Replay):** Same `idempotency_key` + identical fingerprint $\implies$ Returns existing audit state (`HTTP 200 OK`) with header `Idempotency-Replayed: true`. No state mutation occurs; no duplicate transition record is written.
   - **Payload Mismatch:** Same `idempotency_key` + different reason, target status, or actor $\implies$ Returns `HTTP 409 Conflict` with error code `IDEMPOTENCY_KEY_PAYLOAD_MISMATCH`.
   - **Cross-Entity Collision:** Same `idempotency_key` previously used on a different audit $\implies$ Returns `HTTP 409 Conflict` with error code `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES`.

### 2.5 Transaction & Locking Hierarchy

```sql
BEGIN TRANSACTION;

-- 1. Exclusively lock target audit row
SELECT id, current_status, lead_auditor_user_id, start_date, end_date 
FROM audits 
WHERE id = @id 
FOR UPDATE;

-- 2. Validate current_status is 'Ready' and target is 'EvidenceCollection'
-- 3. Update audit status
UPDATE audits 
SET current_status = 'EvidenceCollection' 
WHERE id = @id;

-- 4. Persist workflow audit trail
INSERT INTO workflow_transitions (
    id, audit_id, from_status, to_status, triggered_by_user_id, 
    transitioned_at_utc, reason, idempotency_key, metadata
) VALUES (...);

COMMIT;
```

---

## 3. Evidence Subsystem Integration & Invariant Boundary

### 3.1 Strict Separation of Concerns

```
+----------------------------------------------------------------------------------------------------+
|                                    T-02 TRANSITION BOUNDARY                                        |
+----------------------------------------------------------------------------------------------------+
| What T-02 DOES:                                                                                    |
|  [x] Transitions audits.current_status from 'Ready' to 'EvidenceCollection'.                       |
|  [x] Appends a historical record to workflow_transitions with actor identity and timestamp.         |
|  [x] Unlocks upload eligibility for the unit's active Quality Officer in EvidenceService.        |
+----------------------------------------------------------------------------------------------------+
| What T-02 MUST NOT DO (Strictly Prohibited):                                                       |
|  [ ] Must NOT create synthetic evidence documents, versions, or files.                            |
|  [ ] Must NOT assign or alter Quality Officer appointments (ADR-12 boundary).                     |
|  [ ] Must NOT generate mock requirement mappings or evaluations.                                  |
|  [ ] Must NOT modify existing evidence versions, hashes, or cumulative sizes.                      |
|  [ ] Must NOT enable transitions T-03 through T-10.                                                |
+----------------------------------------------------------------------------------------------------+
```

### 3.2 Evidence Upload State Gate

In [`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L243-L250), evidence uploads are gated by audit status:
```csharp
if (audit.CurrentStatus != "EvidenceCollection")
{
    throw new EvidenceValidationException(
        EvidenceErrorCodes.AuditNotCollectingEvidence,
        "لا يمكن رفع أدلة لهذا التدقيق؛ جمع الأدلة متاح فقط عندما يكون التدقيق في مرحلة 'EvidenceCollection'.");
}
```
- **Before T-02:** When audit is in `Draft` or `Ready`, any upload attempt fails with `422 Unprocessable Entity` (`AuditNotCollectingEvidence`).
- **After T-02:** The audit enters `EvidenceCollection`, which satisfies this gate and permits legitimate uploads by the authorized Quality Officer.

---

## 4. Security, Architecture & Data Risk Analysis

### 4.1 Application-Level Encryption Gap
- **Current Architecture:** Physical evidence files are stored as raw binaries on the server filesystem (`storage/evidence/...`) relying upon OS-level DACLs and underlying volume encryption (BitLocker / LUKS / dm-crypt).
- **Security Assessment:** While meeting basic infrastructure baselines, files are not encrypted at the application layer with per-tenant or per-file cryptographic envelopes (AES-GCM/KMS).
- **Mandate:** Documented as an engineering default. Application-level envelope encryption must be evaluated as an independent security hardening phase before enterprise rollout.

### 4.2 Legacy Unlinked Records (`audit_id = NULL`)
- **Current State:** 28 legacy versions ($11,528\text{ bytes}$) in `zu_iso_test_db` have `audit_id = NULL` from early baseline tests.
- **Forensic Protection:** These records remain `NULL` because assigning them to an audit would fabricate operational history.
- **Budget Isolation:** Cumulative storage accounting explicitly filters on `v.AuditId == auditId || mappings.Any(...)`. Records with `NULL` audit ID and 0 mappings cannot leak into any audit's storage budget.

### 4.3 Database Isolation & Security Hardening
- **Production DB (`zu_iso_db`):** Verified completely clean (0 audits, 0 versions, 0 transitions). Must remain strictly isolated.
- **PostgreSQL SUPERUSER Privilege Risk:** The application development identity `zu_iso_user` currently holds PostgreSQL `SUPERUSER` privileges.
  > [!WARNING]
  > **Production Deployment Blocker:** Prior to university production deployment, the operational database identity must have `SUPERUSER` revoked and be restricted to least-privilege DML (`SELECT`, `INSERT`, `UPDATE`, `DELETE`) on application tables, with DDL restricted to administrative migration scripts.

---

## 5. T-02 Implementation Plan & Authorized File Scope

```mermaid
flowchart TD
    subgraph Phase 1: Backend Service Layer
        B1["AuditService.cs: Replace T-02 Guard with State Machine Rule"]
        B2["AuditTransitionTests.cs: Add T-02 Positive & Negative Test Suite"]
    end

    subgraph Phase 2: Frontend Client Layer
        F1["StartEvidenceCollectionModal.tsx: Build Confirmation & Idempotency Modal"]
        F2["QualityManagerAuditList.tsx: Add 'Start Evidence' Action Button for Ready Audits"]
        F3["App.tsx: Wire Modal State & Success Synchronization"]
        F4["StartEvidenceCollectionModal.test.tsx: Add Vitest Component Unit Tests"]
    end

    subgraph Phase 3: Integration Verification
        V1["Execute Backend Integration Tests (xUnit)"]
        V2["Execute Frontend Unit Tests (Vitest)"]
        V3["Verify T-03..T-10 Remain Disabled (409)"]
        V4["Re-verify zu_iso_db Untouched"]
    end

    B1 --> B2 --> F1 --> F2 --> F3 --> F4 --> V1 --> V2 --> V3 --> V4
```

### 5.1 Authorized File Scope

Only the following 6 files are authorized for modification or creation in Stage 6.3.2.1:

| Component | File Path | Nature of Change |
| :--- | :--- | :--- |
| **Backend Service** | [`backend/ZU.IsoSystem.Api/Services/AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs) | Modify `ValidateTransitionRulesAsync` to permit `Ready → EvidenceCollection`. |
| **Backend Tests** | [`backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs) | Add T-02 test suite (success, 403 checks, replay, 409 sequence checks). |
| **Frontend Modal** | `frontend/src/components/modals/StartEvidenceCollectionModal.tsx` | Create 2-step modal for QM to initiate T-02 with Arabic RTL / English LTR. |
| **Frontend Tests** | `frontend/src/components/modals/StartEvidenceCollectionModal.test.tsx` | Create Vitest unit tests verifying rendering, permissions, validation, and submission. |
| **Frontend Audit List** | [`frontend/src/components/audits/QualityManagerAuditList.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditList.tsx) | Render "Start Evidence Collection" button for `Ready` audits when `isQualityManager`. |
| **Frontend Entrypoint** | [`frontend/src/App.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx) | Wire modal state, trigger handler, and audit list refresh. |

---

## 6. Backend & Frontend Change Proposals

### 6.1 Backend Changes (`AuditService.cs`)

In [`AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L705-L712), replace the disabled guard:

```csharp
// BEFORE (Disabled Guard in Stage 6.3.1.3.2):
// T-02: Ready -> EvidenceCollection
if (string.Equals(currentStatus, "Ready", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(toStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase))
{
    throw new TransitionDisabledException(
        AuditTransitionErrorCodes.TransitionDisabledUnresolvedGovernance,
        "الانتقال إلى جمع الأدلة معطل لعدم وجود تفويض مؤسسي معتمد وتأجيل منظومة الأدلة (ARCH-PLAN-01).");
}

// AFTER (Proposed in Stage 6.3.2.1):
// T-02: Ready -> EvidenceCollection
if (string.Equals(currentStatus, "Ready", StringComparison.OrdinalIgnoreCase))
{
    if (string.Equals(toStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase))
    {
        // DEC-01 Invariant: Lead Auditor assigned check (established during T-01)
        if (!leadAuditorUserId.HasValue)
        {
            throw new TransitionValidationException(
                AuditTransitionErrorCodes.LeadAuditorRequired,
                "لا يمكن بدء جمع الأدلة لتدقيق غير معين له مدقق رئيس.");
        }

        // Target state reached successfully
        return;
    }

    throw new TransitionDisabledException(
        AuditTransitionErrorCodes.InvalidTransitionSequence,
        $"لا يمكن الانتقال من حالة الجاهزية (Ready) إلى '{toStatus}' مباشرة؛ الانتقال المسموح به هو 'EvidenceCollection' فقط.");
}
```

### 6.2 Frontend Component Architecture

1. **New Component:** `StartEvidenceCollectionModal.tsx`
   - **Step 1 (Confirmation & Rationale):** Displays audit metadata (Unit, ISO Standard, Lead Auditor, Schedule Dates). Requires mandatory rationale (minimum 5 non-whitespace characters, maximum 500). Displays institutional governance disclaimer noting DEC-01 project status.
   - **Step 2 (Idempotency & Final Approval):** Displays generated idempotency key (`T02_<auditId>_<uuid>`) with one-click copy. Explicit warning that initiating evidence collection unlocks the evidence upload window for the organizational unit.
2. **Quality Manager Audit List:**
   In [`QualityManagerAuditList.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditList.tsx#L328):
   ```tsx
   {/* T-02: Start Evidence Collection button: appears ONLY for Quality Manager and when currentStatus === 'Ready' */}
   {isQualityManager && a.currentStatus === 'Ready' && onStartEvidenceCollection && (
     <button
       onClick={() => onStartEvidenceCollection(a)}
       className="px-2.5 py-1.5 rounded-lg border border-blue-300 bg-blue-50 hover:bg-blue-100 text-blue-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
       title={isRtl ? 'بدء جمع الأدلة (T-02: جاهز للبدء ➔ جمع الأدلة)' : 'Start Evidence Collection (T-02)'}
     >
       <FolderPlus className="w-3.5 h-3.5 text-blue-600" />
       <span>{isRtl ? 'بدء جمع الأدلة' : 'Start Collection'}</span>
     </button>
   )}
   ```
3. **Role Visibility Gate:**
   - In Lead Auditor views: button is **omitted**.
   - In Quality Officer views: button is **omitted**.
   - Accessible **exclusively** to `ROLE_QUALITY_MANAGER`.

---

## 7. Role Authorization Matrix

| Operation / Capability | Quality Manager (`qm.dev`) | Lead Auditor (`auditor.lead`) | Quality Officer (`qo.it`) | Anonymous / Public |
| :--- | :---: | :---: | :---: | :---: |
| **Initiate T-01 (`Draft → Ready`)** | **YES** | NO (403) | NO (403) | NO (401) |
| **Initiate T-02 (`Ready → EvidenceCollection`)** | **YES** (DEC-01) | **NO (403)** | **NO (403)** | **NO (401)** |
| **Upload Evidence in `Ready`** | NO (422) | NO (422) | NO (422) | NO (401) |
| **Upload Evidence in `EvidenceCollection`** | NO (Role Boundary) | NO (Role Boundary) | **YES** (Unit-scoped) | NO (401) |
| **Upload Evidence for Unassigned Unit** | NO | NO | NO (403 / 422) | NO (401) |
| **Evaluate Evidence Sufficiency** | NO (DEC-02 Read-Only) | **YES** (Assigned Only) | NO (403) | NO (401) |
| **Inspect Evidence Files & Summary** | **YES** (Institution-wide) | **YES** (Assigned Audits) | **YES** (Assigned Unit) | NO (401) |
| **Initiate T-03 through T-10** | **DISABLED (409)** | **DISABLED (409)** | **DISABLED (409)** | **NO (401)** |

---

## 8. Verification & Test Plan for Stage 6.3.2.1

### 8.1 Idempotency & Concurrency Test Plan

1. **T02_Idempotency_IdenticalReplay_Returns200WithReplayHeader:**
   - Submit T-02 with `IdempotencyKey: K1`. Assert `200 OK`, `currentStatus: EvidenceCollection`.
   - Re-submit identical T-02 with `IdempotencyKey: K1`. Assert `200 OK`, header `Idempotency-Replayed: true`.
   - Assert in database that `workflow_transitions` contains **exactly 1** record for `K1`.
2. **T02_Idempotency_PayloadMismatch_Returns409:**
   - Submit T-02 with `IdempotencyKey: K2`, reason `Reason A`. Assert `200 OK`.
   - Submit T-02 with `IdempotencyKey: K2`, reason `Reason B`. Assert `409 Conflict` (`IDEMPOTENCY_KEY_PAYLOAD_MISMATCH`).
3. **T02_Idempotency_CrossEntityReuse_Returns409:**
   - Submit T-02 on Audit 1 with `IdempotencyKey: K3`. Assert `200 OK`.
   - Submit T-02 on Audit 2 with `IdempotencyKey: K3`. Assert `409 Conflict` (`IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES`).
4. **T02_Concurrency_TwoParallelTransitions_ExactlyOneSucceeds_OtherFailsWith409:**
   - Dispatch 2 parallel requests on the same `Ready` audit with different idempotency keys.
   - Assert under PostgreSQL `FOR UPDATE` lock that exactly one request transitions the audit (`200 OK`), and the second request is rejected with `409 Conflict` (`INVALID_TRANSITION_SEQUENCE`) because the audit is no longer `Ready`.

### 8.2 Evidence Subsystem Integration Regression Plan

1. **Pre-Transition Gate:** Verify upload attempt by Quality Officer on `Ready` audit fails with `422 Unprocessable Entity` (`AuditNotCollectingEvidence`).
2. **Post-Transition Gate:** Execute T-02. Verify upload attempt by Quality Officer succeeds (`200 OK`).
3. **Cross-Unit Gate:** Verify Quality Officer from another unit cannot upload to this audit (`403 Forbidden` / `422 DocumentUnitMismatch`).
4. **Zero-Side-Effect Gate:** Verify T-02 does not create any evidence documents, evidence versions, or requirement mappings.

---

## 9. Rollback & Failure Handling Plan

1. **Transactional Rollback:** All operations in [`AuditService.TransitionAuditAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L457) execute within an explicit database transaction. Any runtime exception triggers `await tx.RollbackAsync()`, restoring audit status to `Ready` without partial writes.
2. **Implementation Rollback Trigger:**
   If any integration test fails during Stage 6.3.2.1:
   - Revert `AuditService.cs` lines 705–712 back to the `TransitionDisabledException` guard.
   - Revert frontend UI additions.
   - Operational database remains unaffected as all tests execute on `zu_iso_test_db`.

---

## 10. Downstream Transition Guard Register (T-03 through T-10)

The following transitions **must remain strictly disabled** in Stage 6.3.2.1 and return HTTP 409 Conflict:

| Code | Transition Name | State Sequence | Target Status in DB | Enforced Error Code |
| :--- | :--- | :--- | :---: | :--- |
| **T-03** | Close Evidence & Start Assessment | `EvidenceCollection → Assessment` | **DISABLED** | `TRANSITION_BLOCKED_PENDING_MODULE` |
| **T-04** | Submit Audit for Quality Review | `Assessment → QualityReview` | **DISABLED** | `TRANSITION_BLOCKED_PENDING_MODULE` |
| **T-05** | Return for Assessment Revision | `QualityReview → Assessment` | **DISABLED** | `TRANSITION_DISABLED_SEMANTIC_AMBIGUITY` |
| **T-06** | Issue Corrective Action Plan Request | `QualityReview → CapPlanRequired` | **DISABLED** | `TRANSITION_BLOCKED_PENDING_MODULE` |
| **T-07** | Approve Audit for Closure | `QualityReview → ReadyForClosure` | **DISABLED** | `TRANSITION_BLOCKED_PENDING_MODULE` |
| **T-08** | Submit CAP Plan Actions | `CapPlanRequired → CorrectiveActions` | **DISABLED** | `TRANSITION_BLOCKED_PENDING_MODULE` |
| **T-09** | Resubmit CAP for Review | `CorrectiveActions → QualityReview` | **DISABLED** | `TRANSITION_BLOCKED_PENDING_MODULE` |
| **T-10** | Final Administrative Audit Closure | `ReadyForClosure → Closed` | **DISABLED** | `TRANSITION_BLOCKED_PENDING_INSTITUTIONAL_DECISION` |

---

## 11. Conclusion & Stop Condition Compliance

This implementation plan establishes complete architectural, security, and governance readiness for the activation of transition T-02 (`Ready → EvidenceCollection`).

In accordance with the strict instructions for **Stage 6.3.2.0**:
- No application code was modified.
- No database schema or records were modified.
- Production database `zu_iso_db` was not accessed.
- Zero Git commands were executed.
- Transitions T-02 through T-10 remain disabled.

**Stage 6.3.2.0 is COMPLETE and stopped.**
Implementation of Stage 6.3.2.1 will commence only upon explicit user approval.

