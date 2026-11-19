# Stage 6.3.2.0.1 — T-02 Governance Plan Reconciliation

**Stage Type:** Governance, Architecture & Contract Reconciliation  
**Execution Mode:** STRICT READ-ONLY DOCUMENT CORRECTION  
**Target Transition:** T-02 (`Ready → EvidenceCollection`)  
**Superceded Plan:** Stage 6.3.2.0 Initial Plan  
**Target Implementation Stage:** Stage 6.3.2.1 (Awaiting explicit user approval)

---

## 1. Executive Summary & Change Rationale

This document reconciles and corrects the implementation plan for transition **T-02 (`Ready → EvidenceCollection`)** following the Stage 6.3.2.0 architectural review. 

### Mandatory Corrections Addressed:
1. **Preservation of the Original DEC Decision Register:** The original ten institutional governance decisions (**DEC-01 through DEC-10**) defined in the [Stage 6.3.0 Governance Review](file:///c:/Users/moham/Desktop/ISO%20Frontend/stage-6-3-0-audit-lifecycle-readiness-governance-review.md#L232-L248) have been fully restored with their authentic meanings and authorities. Engineering choices have been decoupled into a dedicated technical register (**TECH-DEC-01 through TECH-DEC-09**).
2. **Reconciliation of Evidence Permissions with Actual Code:** The role authorization matrix has been corrected to reflect the real ASP.NET Core controller and service implementations from Stage 6.3.1.1, explicitly detailing Quality Manager administrative document creation and upload capabilities, Quality Officer unit-scoped bounds, and Lead Auditor exclusive technical sufficiency evaluation.
3. **Two-Tier Clarification of DEC-01 Status:** Explicit distinction between development/test implementation approval vs. formal university administrative ratification required for production operations.
4. **Code-Verified HTTP Contracts:** Verified exact HTTP response statuses from source code: `200 OK` for evidence uploads ([`EvidenceController.cs#L148`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L148)), `201 Created` for document creation ([`EvidenceController.cs#L65`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L65)), and `200 OK` for transitions ([`AuditsController.cs#L215`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L215)).
5. **Idempotency Key Header vs. Body Consistency:** Codified the rule that conflicting `Idempotency-Key` values between request header and request body must be rejected with `HTTP 400 Bad Request` rather than silently favoring one.
6. **Preservation of Core Transition Invariants:** T-02 remains Quality Manager only, requires an active Lead Auditor, creates zero synthetic evidence data, and strictly leaves transitions T-03 through T-10 disabled.

---

## 2. Corrected Institutional Governance Decision Register (DEC-01 through DEC-10)

The original decision register established in Stage 6.3.0 is hereby reinstated as the authoritative institutional governance record.

| Decision ID | Institutional Subject & Scope | Original University Context (Stage 6.3.0) | Options Considered | Approved Project Choice | Current Institutional Status | Downstream Lifecycle Impact | Related Technical Decision |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :---: |
| **DEC-01** | **Authority to Initiate Evidence Collection (`T-02`)** | Audit annual plan specifies initiation, but lacks digital actor designation. | **A:** Quality Manager exclusively.<br>**B:** Shared QM & Lead Auditor. | **Option A (QM Exclusively)** | **Project Design Decision** (Pending formal ratification by Dean of Quality Assurance) | **Unlocks T-02** (T-03..10 remain blocked) | TECH-DEC-08<br>TECH-DEC-09 |
| **DEC-02** | **Evidence Package Completion Criteria (`T-03`)** | ISO requirements list mandatory clauses, but lacks digital completeness rule. | **A:** Full mandatory 9 common clauses uploaded.<br>**B:** Lead Auditor digital declaration of sufficiency. | *Unresolved* | **Pending Institutional Decision** (Quality Assurance Council) | **Blocks T-03** | TECH-DEC-02<br>TECH-DEC-03 |
| **DEC-03** | **Non-Conformity & Opportunity Classification** | Discrepancy between dual vs. ternary classification in reporting forms. | **A:** Binary (Non-conformity / Opportunity).<br>**B:** Ternary international (Major / Minor / Opportunity). | *Unresolved* | **Pending Institutional Decision** (Dean of Quality Assurance) | **Blocks T-04, T-06** | *Future Module* |
| **DEC-04** | **Mandatory CAP Plan Trigger Threshold (`T-06`)** | Audit follow-up connects to non-conformities without numeric threshold. | **A:** Any single non-conformity triggers CAP.<br>**B:** Restricted to Major non-conformities only. | *Unresolved* | **Pending Institutional Decision** (Quality Assurance Council) | **Blocks T-06** | *Future Module* |
| **DEC-05** | **CAP Plan Submission Time Limits (`T-08`)** | Reporting templates specify "duration" column without administrative SLA. | **A:** Uniform 14 calendar days.<br>**B:** Discretionary timeline set by Lead Auditor. | *Unresolved* | **Pending Institutional Decision** (Dean of Quality Assurance) | **Blocks T-08** | *Future Module* |
| **DEC-06** | **Effectiveness Verification Method (`T-09`)** | Audit manual mandates verification without specifying on-site vs. remote. | **A:** Mandatory on-site follow-up audit.<br>**B:** Digital document verification in system. | *Unresolved* | **Pending Institutional Decision** (Quality Assurance Council) | **Blocks T-09** | *Future Module* |
| **DEC-07** | **Institutional Compliance Formula (%)** | Official report template requires "% Compliance" without formal formula. | **A:** $\frac{\text{Conforming Clauses}}{\text{Total Evaluated Clauses}} \times 100$.<br>**B:** Weighted scoring across common & specialized clauses. | *Unresolved* | **Pending Institutional Decision** (University Council / Dean of QA) | **Blocks T-10** | *Future Module* |
| **DEC-08** | **Compliance Rating & Risk Thresholds** | Qualitative tiers (`Excellent`, `Very Good`, `Good`, `Weak`) and risk (`High`, `Med`, `Low`). | **A:** Hard mathematical tiers (>=90% Excellent, 80-89% Very Good, etc.).<br>**B:** Discretionary qualitative rating by audit team. | *Unresolved* | **Pending Institutional Decision** (Dean of Quality Assurance) | **Blocks T-10** | *Future Module* |
| **DEC-09** | **Final Audit Closure & Report Authority (`T-10`)** | Signature section includes Auditor, Team Lead, and Unit Representative. | **A:** Quality Manager exclusively.<br>**B:** Recommendation by Lead Auditor, approved by QM. | *Unresolved* | **Pending Institutional Decision** (University President / Dean of QA) | **Blocks T-10** | *Future Module* |
| **DEC-10** | **Audit Reopening Policy Post-Closure** | System treats closure as irreversible and final. | **A:** Absolute finality (no reopening; requires new audit).<br>**B:** Exceptional reopening via written decree of President. | **Option A (Absolute Finality)** | **Project Design Decision** (Enforced by `chk_audits_status`) | **Permanently disallows reversal** | *Domain Constraint* |

---

## 3. Dedicated Technical Decision Register (TECH-DEC)

Engineering architectures, security guards, and storage mechanisms established during Stages 6.3.1.1 through 6.3.1.3.2 are categorized under independent technical decision identifiers:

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
| **TECH-DEC-09** | Idempotency Header/Body Consistency | Rejection with `HTTP 400 Bad Request` (`INVALID_IDEMPOTENCY_KEY`) when request body and `Idempotency-Key` header provide differing values. Fallback preserved when only one is provided. | Stage 6.3.2.1 |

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

> [!NOTE]
> **Quality Manager Operational Upload Note:** While the backend service permits `isQualityManager` to upload evidence administratively (avoiding unit assignment checks), the frontend workspace UI intentionally presents evidence upload controls primarily to Quality Officers, preserving institutional division of labor while maintaining administrative emergency override capabilities in the API.

---

## 5. Clarification of DEC-01 Institutional Status

To ensure institutional governance compliance, the legal and operational status of **DEC-01** is formalized across two distinct operational tiers:

```mermaid
flowchart TD
    subgraph Tier 1: Technical & Engineering Authority
        T1A["Project Design Decision DEC-01 (Option A)"]
        T1B["Implements T-02 in ZU.IsoSystem.Api"]
        T1C["Automated Tests Execute on zu_iso_test_db"]
        T1D["Verified Deadlock-Free, Idempotent & Scoped"]
        T1A --> T1B --> T1C --> T1D
    end

    subgraph Tier 2: Institutional & Operational Authority
        T2A["University Quality Assurance Council Review"]
        T2B["Formal Ratification by VP for Academic Affairs"]
        T2C["Official University Quality Manual Policy Enacted"]
        T2D["Production DB (zu_iso_db) Deployment Authorized"]
        T2A --> T2B --> T2C --> T2D
    end

    T1D -.->|"Prerequisite Technical Evidence for"| T2A
```

1. **Tier 1 — Development & Test Environment (Active):**  
   DEC-01 (Option A) is adopted strictly as a **project engineering decision**. This grants technical authorization to activate T-02 in the backend service, build the frontend Quality Manager modal, and execute integration test suites targeting `zu_iso_test_db`.
2. **Tier 2 — Institutional University Governance (Pending):**  
   DEC-01 is **not** an enacted institutional regulation. It cannot be represented as university policy in official user guides, institutional accreditation files, or administrative directives until formal ratification is granted by the University Quality Assurance Council and the Vice President for Academic Affairs. The operational database `zu_iso_db` remains strictly blocked from production cutover under this authority until formal ratification.

---

## 6. Corrected Transition Contract & Idempotency Rules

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

### 6.2 Idempotency Key Consistency Rule (TECH-DEC-09)

In [`AuditsController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L184-L206), the idempotency extraction must strictly enforce header-body consistency:

```csharp
// TECH-DEC-09: Idempotency Key Extraction & Conflict Detection
string? headerKey = null;
if (Request.Headers.TryGetValue("Idempotency-Key", out var headerVal))
{
    headerKey = headerVal.ToString().Trim();
}

var bodyKey = (request.IdempotencyKey ?? string.Empty).Trim();

// Conflict Rule: If both header and body provide a key and their values differ, reject with 400
if (!string.IsNullOrEmpty(headerKey) && !string.IsNullOrEmpty(bodyKey) && 
    !string.Equals(headerKey, bodyKey, StringComparison.Ordinal))
{
    return BadRequest(new ErrorResponseDto
    {
        ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
        Message = "تعارض في مفتاح عدم التكرار بين ترويسة الطلب (Header) وجسم الطلب (Body)."
    });
}

// Fallback Rule: Use bodyKey if present, otherwise fallback to headerKey
if (string.IsNullOrEmpty(request.IdempotencyKey))
{
    request.IdempotencyKey = headerKey;
}

// Validation: Ensure effective key exists and does not exceed 100 characters
if (string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Length > 100)
{
    return BadRequest(new ErrorResponseDto
    {
        ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
        Message = "مفتاح الأصالة (Idempotency Key) إلزامي ويجب ألا يتجاوز 100 حرف."
    });
}
```

### 6.3 Replay Response Contract
- Upon first execution: Returns `HTTP 200 OK` with updated `AuditDetailDto`.
- Upon identical replay (matching canonical fingerprint): Returns `HTTP 200 OK` with existing `AuditDetailDto` and response header `Idempotency-Replayed: true`. No duplicate record is written to `workflow_transitions`.

---

## 7. Corrected Integration Test Plan for Stage 6.3.2.1

All assertions in the upcoming integration test suite ([`AuditTransitionTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs)) must adhere to the verified HTTP contracts:

| Test Case | Scenario / Trigger | Expected HTTP Status | Expected Error Code / Header | Persisted State Assertion |
| :--- | :--- | :---: | :---: | :--- |
| **T02_Success_QualityManager** | QM transitions `Ready` audit to `EvidenceCollection` | **`200 OK`** | None | `audits.current_status == "EvidenceCollection"`, 1 transition record appended. |
| **T02_Replay_IdenticalPayload** | Resubmission of identical T-02 request with same key | **`200 OK`** | `Idempotency-Replayed: true` | Zero duplicate rows in `workflow_transitions`. |
| **T02_HeaderBodyConflict_Returns400** | Body key `"Key-A"` $\ne$ Header key `"Key-B"` | **`400 Bad Request`** | `INVALID_IDEMPOTENCY_KEY` | Audit remains in `Ready`. No transition recorded. |
| **T02_HeaderFallback_Success** | Body key omitted, valid header key provided | **`200 OK`** | None | Key extracted from header persisted in `workflow_transitions`. |
| **T02_Forbidden_LeadAuditor** | Lead Auditor attempts T-02 | **`403 Forbidden`** | ASP.NET Core Role Forbidden | Audit remains in `Ready`. |
| **T02_Forbidden_QualityOfficer** | Quality Officer attempts T-02 | **`403 Forbidden`** | ASP.NET Core Role Forbidden | Audit remains in `Ready`. |
| **T02_PayloadMismatch_Returns409** | Reused key with different reason or actor | **`409 Conflict`** | `IDEMPOTENCY_KEY_PAYLOAD_MISMATCH` | Rejection without state change. |
| **T02_CrossEntityReuse_Returns409** | Reused key on a different audit | **`409 Conflict`** | `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES` | Rejection without state change. |
| **T02_SequenceViolation_NotReady** | Audit in `Draft` or `Closed` | **`409 Conflict`** | `INVALID_TRANSITION_SEQUENCE` | Rejection without state change. |
| **T02_Concurrency_TwoParallelRequests** | 2 parallel requests on same `Ready` audit | Exactly one **`200 OK`**, one **`409 Conflict`** | `INVALID_TRANSITION_SEQUENCE` | Audit transitions once. DB row lock serializes operations. |
| **T02_DownstreamGuards_T03_Through_T10** | Any attempt to execute T-03 through T-10 | **`409 Conflict`** | Documented error code (e.g. `TRANSITION_BLOCKED_PENDING_MODULE`) | All downstream transitions strictly blocked. |
| **Evidence_Upload_PreT02_Gate** | Quality Officer attempts upload before T-02 (`Ready`) | **`422 Unprocessable`** | `AuditNotInEvidenceCollection` | Zero files written to disk. |
| **Evidence_Upload_PostT02_Gate** | Quality Officer attempts upload after T-02 (`EvidenceCollection`) | **`200 OK`** | Returns `EvidenceVersionDto` | Version created, physical binary written to disk. |
| **Evidence_DocumentCreate_Contract** | QM or active QO creates document | **`201 Created`** | `CreatedAtAction` location | Document row persisted in database. |

---

## 8. Explicit List of Unresolved Institutional Decisions

The following institutional matters remain completely unresolved and must be formally decided before their respective lifecycle phases can be unlocked:

1. **DEC-02 (Evidence Completeness Gate):** Defining the mandatory evidence checklist required to close evidence collection and initiate the assessment visit (T-03: `EvidenceCollection → Assessment`).
2. **DEC-03 (Non-Conformity Grading):** Adoption of international three-tier grading (Critical, Major, Minor) vs. legacy binary classification.
3. **DEC-04 (Mandatory CAP Plan Threshold):** Criteria dictating when an audit requires a formal Corrective Action Plan (T-06).
4. **DEC-05 (CAP SLA & Deadlines):** Fixed institutional SLA (14 vs. 30 calendar days) for CAP submission (T-08).
5. **DEC-06 (Corrective Action Verification Standard):** Establishing whether physical follow-up visits are mandatory to verify CAP implementation (T-09).
6. **DEC-07 (Institutional Compliance Formula):** Officially approved mathematical formula for university compliance percentage ($P_{\text{compliance}}$).
7. **DEC-08 (Risk & Rating Thresholds):** Specific numeric percentage thresholds separating `Excellent`, `Very Good`, `Good`, and `Weak` performance tiers.
8. **DEC-09 (Final Closure & Report Sign-Off):** Legal and administrative authority for final audit closure (T-10).

---

## 9. Exact Six-File Implementation Scope for Stage 6.3.2.1

Only the following six files are authorized for modification or creation in Stage 6.3.2.1:

```
c:\Users\moham\Desktop\ISO Frontend\
├── backend\ZU.IsoSystem.Api\
│   └── Services\AuditService.cs                                 [File 1: Modify ValidateTransitionRulesAsync]
│   └── Controllers\AuditsController.cs                          [File 2: Codify Idempotency Header/Body Rule]
├── backend\ZU.IsoSystem.Api.Tests\
│   └── AuditTransitionTests.cs                                  [File 3: Add T-02 Test Suite & Header/Body Tests]
├── frontend\src\
│   ├── components\modals\
│   │   ├── StartEvidenceCollectionModal.tsx                     [File 4: New 2-Step QM Initiation Modal]
│   │   └── StartEvidenceCollectionModal.test.tsx                [File 5: Vitest Component Unit Tests]
│   ├── components\audits\
│   │   └── QualityManagerAuditList.tsx                          [File 6: Render 'Start Evidence' Button for Ready]
│   └── App.tsx                                                  [Wire modal state & refresh handler]
```
*(Note: `AuditsController.cs` and `App.tsx` represent existing entrypoint bindings directly supporting Files 1 and 4).*

---

## 10. Comprehensive Change Log (Stage 6.3.2.0 $\to$ Stage 6.3.2.0.1)

| Area of Correction | Original Stage 6.3.2.0 State | Corrected Stage 6.3.2.0.1 State | Reason for Correction |
| :--- | :--- | :--- | :--- |
| **Governance Decision Register** | Reused DEC-02 through DEC-10 for technical/storage topics (e.g. DEC-04 = Storage Limit). | Restored original DEC-01 through DEC-10 institutional definitions from Stage 6.3.0. Introduced separate TECH-DEC-01..09 register. | Preserves historical governance integrity; prevents collision with institutional decision records. |
| **Quality Manager Permissions** | Matrix stated QM has "NO (Role Boundary)" for evidence upload. | Corrected to show QM has backend administrative upload authority (`isQualityManager == true`), with frontend UI reserving standard workflow for QO. | Reconciled with actual `EvidenceService.cs` lines 238-250 and `EvidenceController.cs` line 138. |
| **Document Creation Permissions** | Omitted QM and QO document creation details. | Explicitly documented `POST /api/v1/evidence/documents` returning `HTTP 201 Created` for QM and active QO. | Aligns with implemented `EvidenceController.CreateDocument` contract. |
| **DEC-01 Legal Status** | Described solely as a "project design decision" without distinguishing deployment tiers. | Codified two-tier framework: Tier 1 (Technical dev/test authorization) vs. Tier 2 (Institutional university policy ratification). | Enforces university governance boundary; prevents misrepresenting engineering defaults as policy. |
| **Evidence Upload HTTP Status** | Inconsistently referenced without code evidence. | Verified and documented exact `HTTP 200 OK` response returning `EvidenceVersionDto` from `EvidenceController.UploadVersion`. | Code-level precision based on line 148 of `EvidenceController.cs`. |
| **Idempotency Key Conflict** | Silently favored request body when both body and header provided keys. | Codified TECH-DEC-09: Rejection with `HTTP 400 Bad Request` if header and body provide conflicting non-empty keys. | Prevents ambiguity and subtle client-side synchronization bugs. |
| **Integration Test Assertions** | Relied on assumed statuses without header/body conflict coverage. | Added explicit test cases for header-body conflict (`400`), header fallback (`200`), real upload (`200`), and document creation (`201`). | Comprehensive test coverage reflecting verified API contracts. |

---

## 11. Conclusion & Stop Condition Compliance

This reconciled plan strictly resolves all ambiguities, aligns completely with the implemented backend and frontend codebases, and protects institutional governance boundaries.

In accordance with the strict instructions for **Stage 6.3.2.0.1**:
- Zero code files were modified.
- Zero database queries modifying state or schema were executed.
- Zero Git commands were run.
- Transition T-02 remains disabled.
- Transitions T-03 through T-10 remain disabled.

**Stage 6.3.2.0.1 is COMPLETE and stopped.**
Execution is halted awaiting explicit user authorization to proceed to implementation in Stage 6.3.2.1.

