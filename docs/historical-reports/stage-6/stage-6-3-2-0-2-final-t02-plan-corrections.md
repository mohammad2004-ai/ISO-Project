# Stage 6.3.2.0.2 — Final T-02 Plan Corrections

**Stage Type:** Governance, Architecture & Contract Reconciliation  
**Execution Mode:** STRICT READ-ONLY DOCUMENT CORRECTION  
**Target Transition:** T-02 (`Ready → EvidenceCollection`)  
**Superceded Plans:** Stage 6.3.2.0 & Stage 6.3.2.0.1  
**Target Implementation Stage:** Stage 6.3.2.1 (Awaiting explicit user approval)

---

## 1. Executive Summary & Required Corrections Addressed

This document establishes the definitive, corrected implementation and governance plan for transition **T-02 (`Ready → EvidenceCollection`)**, resolving all observations from Stage 6.3.2.0.1:

1. **Authorized Implementation Scope Count Corrected to Exactly Seven Files:**  
   The scope is explicitly defined and authorized as **exactly seven files** (3 backend, 4 frontend). All previous erroneous references to "six files" have been eliminated.
2. **DEC-10 Enforcement Clarification:**  
   Corrected claims regarding absolute finality. The PostgreSQL constraint `chk_audits_status` is documented accurately as a static domain vocabulary constraint (allowed status values), while state transition finality is enforced at the application service layer in [`AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L660-L666) (`AuditAlreadyClosed`). Absolute finality remains classified as a **project design decision** pending formal institutional governance ratification.
3. **Institutional Ratification Wording Reconciled:**  
   Fragmented references to individual university officers or bodies have been replaced with the standardized governance formulation:  
   *"Formal ratification by the competent university authorities according to the officially approved administrative governance structure."*
4. **Strict Idempotency Key Normalization & Conflict Resolution (TECH-DEC-09):**  
   Codified whitespace-tolerant `Trim()` normalization, treating null, empty, or whitespace-only inputs as absent. Conflicting non-empty keys strictly return `HTTP 400 Bad Request` (`INVALID_IDEMPOTENCY_KEY`). When the body is whitespace-only and a valid header exists, the system safely falls back to the header key.

---

## 2. Reconciled Institutional Governance Decision Register (DEC-01 through DEC-10)

The original ten institutional governance decisions from [Stage 6.3.0](file:///c:/Users/moham/Desktop/ISO%20Frontend/stage-6-3-0-audit-lifecycle-readiness-governance-review.md#L232-L248) are preserved with their authentic meanings and standardized institutional ratification authority:

| Decision ID | Institutional Subject & Scope | Original University Context (Stage 6.3.0) | Options Considered | Approved Project Choice | Current Institutional Status | Downstream Lifecycle Impact | Related Technical Decision |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :---: |
| **DEC-01** | **Authority to Initiate Evidence Collection (`T-02`)** | Audit annual plan specifies initiation, but lacks digital actor designation. | **A:** Quality Manager exclusively.<br>**B:** Shared QM & Lead Auditor. | **Option A (QM Exclusively)** | **Project Design Decision** (Pending formal ratification by the competent university authorities according to the officially approved administrative governance structure) | **Unlocks T-02** (T-03..10 remain blocked) | TECH-DEC-08<br>TECH-DEC-09 |
| **DEC-02** | **Evidence Package Completion Criteria (`T-03`)** | ISO requirements list mandatory clauses, but lacks digital completeness rule. | **A:** Full mandatory 9 common clauses uploaded.<br>**B:** Lead Auditor digital declaration of sufficiency. | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-03** | TECH-DEC-02<br>TECH-DEC-03 |
| **DEC-03** | **Non-Conformity & Opportunity Classification** | Discrepancy between dual vs. ternary classification in reporting forms. | **A:** Binary (Non-conformity / Opportunity).<br>**B:** Ternary international (Major / Minor / Opportunity). | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-04, T-06** | *Future Module* |
| **DEC-04** | **Mandatory CAP Plan Trigger Threshold (`T-06`)** | Audit follow-up connects to non-conformities without numeric threshold. | **A:** Any single non-conformity triggers CAP.<br>**B:** Restricted to Major non-conformities only. | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-06** | *Future Module* |
| **DEC-05** | **CAP Plan Submission Time Limits (`T-08`)** | Reporting templates specify "duration" column without administrative SLA. | **A:** Uniform 14 calendar days.<br>**B:** Discretionary timeline set by Lead Auditor. | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-08** | *Future Module* |
| **DEC-06** | **Effectiveness Verification Method (`T-09`)** | Audit manual mandates verification without specifying on-site vs. remote. | **A:** Mandatory on-site follow-up audit.<br>**B:** Digital document verification in system. | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-09** | *Future Module* |
| **DEC-07** | **Institutional Compliance Formula (%)** | Official report template requires "% Compliance" without formal formula. | **A:** $\frac{\text{Conforming Clauses}}{\text{Total Evaluated Clauses}} \times 100$.<br>**B:** Weighted scoring across common & specialized clauses. | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-10** | *Future Module* |
| **DEC-08** | **Compliance Rating & Risk Thresholds** | Qualitative tiers (`Excellent`, `Very Good`, `Good`, `Weak`) and risk (`High`, `Med`, `Low`). | **A:** Hard mathematical tiers (>=90% Excellent, 80-89% Very Good, etc.).<br>**B:** Discretionary qualitative rating by audit team. | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-10** | *Future Module* |
| **DEC-09** | **Final Audit Closure & Report Authority (`T-10`)** | Signature section includes Auditor, Team Lead, and Unit Representative. | **A:** Quality Manager exclusively.<br>**B:** Recommendation by Lead Auditor, approved by QM. | *Unresolved* | **Pending Institutional Ratification** (Competent university authorities) | **Blocks T-10** | *Future Module* |
| **DEC-10** | **Audit Reopening Policy Post-Closure** | System treats closure as irreversible and final. | **A:** Absolute finality (no reopening; requires new audit).<br>**B:** Exceptional reopening via written decree of President. | **Option A (Absolute Finality)** | **Project Design Decision** (Enforced at application layer via `AuditService`; pending formal ratification by the competent university authorities) | **Permanently disallows reversal** | *Domain Constraint* |

---

## 3. Dedicated Technical Decision Register (TECH-DEC)

All engineering architectures, file validation guards, storage limits, and idempotency mechanisms are categorized under dedicated technical decision identifiers:

| Technical ID | Architecture Domain | Implementation Specification | Implementation Stage |
| :---: | :--- | :--- | :---: |
| **TECH-DEC-01** | Storage Provider Architecture | Abstracted `IEvidenceStorageProvider` with concrete `LocalFileSystemStorageProvider` storing physical binaries under `{unitId:N}/{year}/{versionId:N}.bin`. | Stage 6.3.1.1 |
| **TECH-DEC-02** | Storage Quotas & Limits | Strict audit cumulative limit of $250\text{ MB}$ ($262,144,000\text{ bytes}$), single-file limit of $15\text{ MB}$ ($15,728,640\text{ bytes}$), zip bomb decompression limit of $50\text{ MB}$, and maximum 500 zip entries. | Stage 6.3.1.1 |
| **TECH-DEC-03** | Content Deduplication & Versioning | Document-level SHA-256 duplicate content prevention returning `HTTP 409 Conflict` (`DuplicateVersionContent`). Strict sequential integer versioning (`version_number = max + 1`) enforced under document row lock. | Stage 6.3.1.1 |
| **TECH-DEC-04** | Security File Validation | Deep magic-byte inspection, strict whitelist extension verification, double-extension blocking, and heuristic security scanning. | Stage 6.3.1.1 |
| **TECH-DEC-05** | Audit Attribution Schema Migration | Addition of indexed foreign key column `audit_id` (UUID, NULL, ON DELETE RESTRICT) on `evidence_versions` to enable direct audit-level storage tracking. | Stage 6.3.1.3.1 |
| **TECH-DEC-06** | Forensic Legacy Data Isolation | Retention of `audit_id = NULL` for 28 legacy versions ($11,528\text{ bytes}$) to preserve forensic integrity; safe SQL/LINQ query isolation prevents cross-audit leakage. | Stage 6.3.1.3.1 & 6.3.1.3.2 |
| **TECH-DEC-07** | Deterministic Locking Hierarchy | Deadlock-free row-level locking order in PostgreSQL: `audits` row locked first (`FOR UPDATE`) $\to$ `evidence_documents` row locked second (`FOR UPDATE`). | Stage 6.3.1.3.1 & 6.3.1.3.2 |
| **TECH-DEC-08** | Idempotency Engine & Fingerprint | Canonical length-prefixed SHA-256 request fingerprinting; pre-lock and post-lock idempotency evaluation; replay response with `Idempotency-Replayed: true` header. | Stage 6.2.1 |
| **TECH-DEC-09** | Idempotency Normalization & Header/Body Consistency | Whitespace-tolerant `Trim()` normalization treating null/empty/whitespace as absent; rejection with `HTTP 400 Bad Request` (`INVALID_IDEMPOTENCY_KEY`) when header and body conflict; safe fallback to header when body is empty or whitespace-only; 100-character ceiling. | Stage 6.3.2.1 |

---

## 4. Reconciled Role Authorization Matrix

The table below reflects the **actual implemented backend contracts** in [`EvidenceController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs) and [`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs):

| Operation / Endpoint | Quality Manager (`qm.dev`) | Lead Auditor (`auditor.lead`) | Quality Officer (`qo.it`) | Anonymous / Unauthenticated | Implemented Code Contract & HTTP Response |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **Initiate T-01 (`Draft → Ready`)** | **YES** | NO | NO | NO | `HTTP 200 OK` ([`AuditsController.cs#L159`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L159): `Authorize(Roles = "ROLE_QUALITY_MANAGER")`) |
| **Initiate T-02 (`Ready → EvidenceCollection`)** | **YES** (DEC-01) | **NO (403)** | **NO (403)** | **NO (401)** | `HTTP 200 OK` ([`AuditsController.cs#L159`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L159): `Authorize(Roles = "ROLE_QUALITY_MANAGER")`) |
| **Create Evidence Document**<br>`POST /api/v1/evidence/documents` | **YES**<br>(Institution-wide) | **NO (403)** | **YES**<br>(Assigned unit only) | **NO (401)** | `HTTP 201 Created` ([`EvidenceController.cs#L55-L65`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L55-L65): QM or active QO permitted; returns `CreatedAtAction`) |
| **Upload Evidence in `Ready`**<br>`POST /api/v1/evidence/upload` | NO (422) | NO (403) | NO (422) | NO (401) | `HTTP 422 Unprocessable Entity` ([`EvidenceService.cs#L231`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L231): `AuditNotInEvidenceCollection`) |
| **Upload Evidence in `EvidenceCollection`**<br>`POST /api/v1/evidence/upload` | **YES**<br>(Administrative bypass) | **NO (403)** | **YES**<br>(Assigned unit only) | **NO (401)** | `HTTP 200 OK` ([`EvidenceController.cs#L138-L148`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L138-L148), [`EvidenceService.cs#L238-L250`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L238-L250): QM permitted; QO validated against active appointment; returns `Ok(dto)`) |
| **Upload Evidence for Unassigned Unit** | **YES** (QM scope) | **NO (403)** | **NO (403)** | **NO (401)** | `HTTP 403 Forbidden` ([`EvidenceService.cs#L244`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L244): `ForbiddenUnitAccess` for unassigned QO) |
| **Link Version to Requirement**<br>`POST /api/v1/evidence/mappings` | **YES** | **NO (403)** | **YES**<br>(Assigned unit only) | **NO (401)** | `HTTP 200 OK` ([`EvidenceController.cs#L210`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L210): QM or active QO) |
| **Evaluate Sufficiency**<br>`PUT /api/v1/evidence/mappings/{id}/evaluation` | **NO (403)**<br>(DEC-02 Read-Only) | **YES**<br>(Assigned audits only) | **NO (403)** | **NO (401)** | `HTTP 200 OK` ([`EvidenceController.cs#L242-L249`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L242-L249): Exclusive to Lead Auditor via `LeadAuditorEvaluationOnly`) |
| **View Audit Evidence & Summaries**<br>`GET /api/v1/evidence/audits/{id}` | **YES**<br>(Institution-wide) | **YES**<br>(Assigned audits only) | **YES**<br>(Assigned unit only) | **NO (401)** | `HTTP 200 OK` ([`EvidenceController.cs#L162`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L162): All 3 authorized roles scoped by unit/assignment) |
| **Download Evidence Version**<br>`GET /api/v1/evidence/versions/{id}/download` | **YES** | **YES** | **YES** | **NO (401)** | `HTTP 200 OK` with binary octet-stream and `X-Content-Type-Options: nosniff` |
| **Initiate T-03 through T-10** | **DISABLED (409)** | **DISABLED (409)** | **DISABLED (409)** | **NO (401)** | `HTTP 409 Conflict` ([`AuditService.cs#L714-L786`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L714-L786): All downstream transitions blocked) |

---

## 5. Two-Tier Institutional Framework for DEC-01 & DEC-10

1. **Tier 1 — Development & Test Environment (Active):**  
   DEC-01 (Option A) and DEC-10 (Option A) are adopted as **project engineering decisions**. This authorizes activating T-02 under `ROLE_QUALITY_MANAGER` in `ZU.IsoSystem.Api`, building the Quality Manager UI modal, and running test suites against `zu_iso_test_db`.
2. **Tier 2 — Institutional University Governance (Pending):**  
   DEC-01 and DEC-10 are **not** enacted university administrative regulations. They require:
   > *"Formal ratification by the competent university authorities according to the officially approved administrative governance structure."*
   
   The production database `zu_iso_db` remains strictly blocked from operational deployment under this authority until formal institutional ratification is executed.

---

## 6. Transition Contract & Idempotency Key Normalization (TECH-DEC-09)

### 6.1 Exact Endpoint & Transport
- **Route:** `POST /api/v1/audits/{id}/transitions`
- **Security:** `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]`
- **Request Body:**
  ```json
  {
    "toStatus": "EvidenceCollection",
    "reason": "اعتماد بدء جمع الأدلة التشغيلية والمستندات الداعمة للتدقيق وفق الخطة المعتمدة.",
    "idempotencyKey": "T02_d4c9c4be-7b5f-4024-a980-b81efb0218c1_550e8400-e29b-41d4-a716-446655440000"
  }
  ```

### 6.2 Strict Normalization & Conflict Resolution Logic

In [`AuditsController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L184-L206), the idempotency handling must be codified as follows:

```csharp
// TECH-DEC-09: Idempotency Key Extraction, Normalization & Conflict Resolution
string? headerKey = null;
if (Request.Headers.TryGetValue("Idempotency-Key", out var headerVal))
{
    var trimmedHeader = headerVal.ToString().Trim();
    if (!string.IsNullOrEmpty(trimmedHeader))
    {
        headerKey = trimmedHeader;
    }
}

string? bodyKey = null;
if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
{
    var trimmedBody = request.IdempotencyKey.Trim();
    if (!string.IsNullOrEmpty(trimmedBody))
    {
        bodyKey = trimmedBody;
    }
}

// 1. Conflict Check: If both header and body provide keys and their normalized values differ -> HTTP 400
if (headerKey != null && bodyKey != null && !string.Equals(headerKey, bodyKey, StringComparison.Ordinal))
{
    return BadRequest(new ErrorResponseDto
    {
        ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
        Message = "تعارض في مفتاح عدم التكرار بين ترويسة الطلب (Header) وجسم الطلب (Body)."
    });
}

// 2. Fallback Resolution: Use bodyKey if present; otherwise fallback to headerKey
var effectiveKey = bodyKey ?? headerKey;

// 3. Absence Check: If neither is present -> HTTP 400
if (string.IsNullOrWhiteSpace(effectiveKey))
{
    return BadRequest(new ErrorResponseDto
    {
        ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
        Message = "مفتاح الأصالة (Idempotency Key) إلزامي في جسم الطلب أو ترويسة Idempotency-Key."
    });
}

// 4. Length Validation: Ensure key does not exceed 100 characters
if (effectiveKey.Length > 100)
{
    return BadRequest(new ErrorResponseDto
    {
        ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
        Message = "مفتاح الأصالة (Idempotency Key) يجب ألا يتجاوز 100 حرف."
    });
}

request.IdempotencyKey = effectiveKey;
```

---

## 7. Corrected Integration Test Plan for Stage 6.3.2.1

The upcoming integration test suite in [`AuditTransitionTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs) must verify the exact HTTP status codes and idempotency behaviors:

| Test Case | Scenario / Trigger | Expected HTTP Status | Expected Error Code / Header | Persisted State Assertion |
| :--- | :--- | :---: | :---: | :--- |
| **T02_Success_QualityManager** | QM transitions `Ready` audit to `EvidenceCollection` | **`200 OK`** | None | `audits.current_status == "EvidenceCollection"`, 1 transition record appended. |
| **T02_Replay_IdenticalPayload** | Resubmission of identical T-02 request with same key | **`200 OK`** | `Idempotency-Replayed: true` | Zero duplicate rows in `workflow_transitions`. |
| **T02_HeaderBodyConflict_Returns400** | Body key `"Key-A"` $\ne$ Header key `"Key-B"` | **`400 Bad Request`** | `INVALID_IDEMPOTENCY_KEY` | Audit remains in `Ready`. No transition recorded. |
| **T02_WhitespaceBody_ValidHeaderFallback** | Body key `"   "` (whitespace-only), Header key `"VALID_KEY"` | **`200 OK`** | None | Header key accepted via fallback, audit transitions to `EvidenceCollection`. |
| **T02_BothProvidedAndEqual_Success** | Body key `"  KEY_A  "`, Header key `"KEY_A"` | **`200 OK`** | None | Normalization matches keys; audit transitions to `EvidenceCollection`. |
| **T02_BothMissingOrWhitespace_Returns400** | Body key null, Header key `"   "` | **`400 Bad Request`** | `INVALID_IDEMPOTENCY_KEY` | Rejection without state change. |
| **T02_KeyExceeds100Chars_Returns400** | Key length = 101 characters | **`400 Bad Request`** | `INVALID_IDEMPOTENCY_KEY` | Rejection without state change. |
| **T02_Forbidden_LeadAuditor** | Lead Auditor attempts T-02 | **`403 Forbidden`** | ASP.NET Core Role Forbidden | Audit remains in `Ready`. |
| **T02_Forbidden_QualityOfficer** | Quality Officer attempts T-02 | **`403 Forbidden`** | ASP.NET Core Role Forbidden | Audit remains in `Ready`. |
| **T02_PayloadMismatch_Returns409** | Reused key with different reason or actor | **`409 Conflict`** | `IDEMPOTENCY_KEY_PAYLOAD_MISMATCH` | Rejection without state change. |
| **T02_CrossEntityReuse_Returns409** | Reused key on a different audit | **`409 Conflict`** | `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES` | Rejection without state change. |
| **T02_SequenceViolation_NotReady** | Audit in `Draft` or `Closed` | **`409 Conflict`** | `INVALID_TRANSITION_SEQUENCE` | Rejection without state change. |
| **T02_Concurrency_TwoParallelRequests** | 2 parallel requests on same `Ready` audit | Exactly one **`200 OK`**, one **`409 Conflict`** | `INVALID_TRANSITION_SEQUENCE` | Audit transitions once. DB row lock serializes operations. |
| **T02_DownstreamGuards_T03_Through_T10** | Any attempt to execute T-03 through T-10 | **`409 Conflict`** | Documented code (e.g. `TRANSITION_BLOCKED_PENDING_MODULE`) | All downstream transitions strictly blocked. |
| **Evidence_Upload_PreT02_Gate** | Quality Officer attempts upload before T-02 (`Ready`) | **`422 Unprocessable`** | `AuditNotInEvidenceCollection` | Zero files written to disk. |
| **Evidence_Upload_PostT02_Gate** | Quality Officer attempts upload after T-02 (`EvidenceCollection`) | **`200 OK`** | Returns `EvidenceVersionDto` | Version created, physical binary written to disk. |
| **Evidence_DocumentCreate_Contract** | QM or active QO creates document | **`201 Created`** | `CreatedAtAction` location | Document row persisted in database. |

---

## 8. Authorized Seven-File Implementation Scope for Stage 6.3.2.1

Stage 6.3.2.1 is strictly restricted to modifying or creating **exactly these seven files**:

```
c:\Users\moham\Desktop\ISO Frontend\
├── backend\ZU.IsoSystem.Api\
│   ├── Services\AuditService.cs                                 [File 1: Modify ValidateTransitionRulesAsync for T-02]
│   └── Controllers\AuditsController.cs                          [File 2: Codify Idempotency Header/Body Normalization]
├── backend\ZU.IsoSystem.Api.Tests\
│   └── AuditTransitionTests.cs                                  [File 3: Add T-02 Test Suite & Header/Body Tests]
├── frontend\src\
│   ├── components\modals\
│   │   ├── StartEvidenceCollectionModal.tsx                     [File 4: New 2-Step QM Initiation Modal]
│   │   └── StartEvidenceCollectionModal.test.tsx                [File 5: Vitest Component Unit Tests]
│   ├── components\audits\
│   │   └── QualityManagerAuditList.tsx                          [File 6: Render 'Start Evidence' Button for Ready Audits]
│   └── App.tsx                                                  [File 7: Wire Modal State & Success Handler]
```

**Scope Invariant:** No other files may be created or edited during Stage 6.3.2.1.

---

## 9. Downstream Transition Guards (T-03 through T-10)

Transitions **T-03 through T-10** remain strictly disabled in [`AuditService.ValidateTransitionRulesAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L714-L786) returning `HTTP 409 Conflict`:

- **T-03:** `EvidenceCollection → Assessment` (`TRANSITION_BLOCKED_PENDING_MODULE`)
- **T-04:** `Assessment → QualityReview` (`TRANSITION_BLOCKED_PENDING_MODULE`)
- **T-05:** `QualityReview → Assessment` (`TRANSITION_DISABLED_SEMANTIC_AMBIGUITY`)
- **T-06:** `QualityReview → CapPlanRequired` (`TRANSITION_BLOCKED_PENDING_MODULE`)
- **T-07:** `QualityReview → ReadyForClosure` (`TRANSITION_BLOCKED_PENDING_MODULE`)
- **T-08:** `CapPlanRequired → CorrectiveActions` (`TRANSITION_BLOCKED_PENDING_MODULE`)
- **T-09:** `CorrectiveActions → QualityReview` (`TRANSITION_BLOCKED_PENDING_MODULE`)
- **T-10:** `ReadyForClosure → Closed` (`TRANSITION_BLOCKED_PENDING_INSTITUTIONAL_DECISION`)

---

## 10. Concise Change Log (Stage 6.3.2.0.1 $\to$ Stage 6.3.2.0.2)

| Area of Correction | Stage 6.3.2.0.1 Text | Corrected Stage 6.3.2.0.2 Text | Rationale |
| :--- | :--- | :--- | :--- |
| **File Scope Count** | Inconsistently stated "six files" while listing seven. | Corrected to **exactly seven files** across all headings and tables. | Accurate architectural boundary accounting. |
| **DEC-10 Enforcement** | Stated DEC-10 is enforced by `chk_audits_status`. | Clarified that `chk_audits_status` defines domain vocabulary, while state finality is enforced at application layer (`AuditService`). Marked as project design decision. | Correct distinction between database domain vocabulary and application state machine transitions. |
| **Institutional Ratification Authority** | Fragmented references (e.g. Dean of QA, Council, VP). | Standardized to: *"Formal ratification by the competent university authorities according to the officially approved administrative governance structure."* | Eliminates governance contradictions across institutional decisions. |
| **Idempotency Key Normalization** | Simple equality check without trimming whitespace. | Whitespace-tolerant `Trim()` treating empty/whitespace as absent; conflict rejection if both non-empty and differ; safe fallback to header if body is whitespace-only. | Prevents edge-case bugs and aligns with robust HTTP API practices. |

---

## 11. Conclusion & Stop Condition Compliance

This finalized plan is mathematically and architecturally reconciled with the codebase, test harness, and institutional governance constraints.

In accordance with the strict instructions for **Stage 6.3.2.0.2**:
- Zero application code files were modified.
- Zero test files were modified.
- Zero database queries modifying state or schema were executed.
- Zero Git commands were run.
- Transition T-02 and transitions T-03 through T-10 remain disabled.

**Stage 6.3.2.0.2 is COMPLETE and stopped.**
Execution is halted awaiting explicit user authorization to proceed to implementation in Stage 6.3.2.1.

