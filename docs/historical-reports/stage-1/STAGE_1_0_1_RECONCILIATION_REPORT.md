# Stage 1.0.1 — Implementation Scope Reconciliation Report (Reconciled V6.3)

**Document ID:** `ZU-ISO-STAGE-1-0-1-REPORT-V6-3`  
**Reconciliation Version:** 6.3 (Post Stage 1B Validation Contract Final Reconciliation)  
**Evaluation Date:** October 31, 2026  
**Execution Mode:** Strictly Read-Only Architectural Reconciliation  
**Target Milestone:** Finalization of Stage 1 Scope prior to implementation authorization  
**Status:** Pipeline Model-State Short-Circuit & Option B Whitespace Reconciled; Implementation Pending Explicit User Authorization

---

## 1. Executive Summary

This report documents the finalized architectural reconciliation performed across **Stages 1.0.1 through 1.0.6**, and incorporates the **Stage 1B Scope Amendment (Option A: Authentication DTO Alignment)**:

1. **Frontend Test Traceability for Navigation (`T-26` & `T-27`):**
   - Direct inspection of the frontend test suite confirmed that existing test files (such as `AppOfficersWorkflow.test.tsx`, `EvidenceWorkspaceModal.test.tsx`, `StartEvidenceCollectionModal.test.tsx`, and `PromoteAuditModal.test.tsx`) are tightly coupled to specific modal workflows or appointment grids.
   - To maintain high architectural cohesion and avoid contaminating unrelated workflow tests, a dedicated test file **`frontend/src/App.test.tsx` (F-14)** was added to the implementation scope as a new file.
2. **Operational Database Isolation for 5-Digit Compatibility (`T-24`):**
   - The acceptance test specification for `T-24` has been formally updated to mandate execution **strictly and exclusively against `zu_iso_test_db`** under the verified Triple-Guard isolation pattern.
   - Zero test suites or automated runners will ever connect to the operational database (`zu_iso_db`). Five-digit employee numbers (`41082`) referenced in historical audit findings serve solely as context, and test coverage will utilize an isolated test account seeded or created in `zu_iso_test_db`.
3. **Validation Rejection Distinction & Whitespace Policy (`T-25`):**
   - Explicitly separates local client-side rejection (in `LoginPage.tsx`, where `<4`, `>6`, non-numeric, or internal whitespace characters abort submission locally without network dispatch and display a localized warning banner) from direct HTTP API rejection.
   - Accurately reflects the two-tier validation pipeline: missing, null, and empty fields violate `[Required]` on `LoginRequestDto` and are short-circuited by ASP.NET Core's `ModelStateInvalidFilter`, returning standard RFC 7807/9110 `ValidationProblemDetails` prior to controller execution. The custom `INVALID_REQUEST` error code is not promised for requests intercepted at this framework tier.
   - Establishes that non-empty malformed inputs (`<4`, `>6`, alphabetic, mixed alphanumeric, internal whitespace) pass `[Required]` and enter `AuthController.Login`, where they are rejected with the canonical `ErrorResponseDto` (`ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"`).
   - Establishes a clear whitespace policy (**Option B: Permissive Boundary Normalization with Strict Internal Rejection**): leading and trailing whitespace is normalized (trimmed) prior to validation and downstream authentication, whereas internal whitespace (e.g. `"41 08"`) is strictly rejected with `INVALID_EMPLOYEE_NUMBER_FORMAT`.
4. **Canonical Naming & Strengthened Dual-Role Mapping (`T-16`):**
   - Preserves canonical property naming `AuthorizedLeadAuditorUserId` across all DTOs and queries.
   - Mandates both positive (active unit `FAC_IT`) and negative (cross-unit HTTP 403 Forbidden even if assigned Lead Auditor) test assertions for dual-role users.
5. **Backend Evidence Subsystem Preserved:**
   - As confirmed in Stage 1.0.4, `EvidenceController.cs` and `EvidenceService.cs` already support the documented authorization contracts and remain strictly untouched outside the file scope.
6. **Safety & Zero-Write Invariant Confirmed:**
   - Zero application source code, test files, database schemas, records, configurations, or Git states were modified during this reconciliation.
7. **Stage 1B Scope & Validation Pipeline Reconciliation (Option B Hybrid Validation Architecture — F-15 & F-04):**
   - Initial verification of Stage 1B revealed an architectural incompatibility in the ASP.NET Core request pipeline: controllers decorated with `[ApiController]` execute `ModelStateInvalidFilter` during model binding before action methods are invoked.
   - If `LoginRequestDto.EmployeeNumber` retained `[RegularExpression(@"^\d{4,6}$")]`, any malformed direct HTTP request (`<4` digits, `>6` digits, alphabetic, mixed, internal whitespace) would be automatically intercepted by ASP.NET Core and rejected with RFC 7807/9110 `ValidationProblemDetails` before `AuthController.Login` runs. Consequently, the controller's custom `ErrorResponseDto` branch returning `ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"` would never be reached, failing `T-25`.
   - To reconcile this without expanding the file scope or introducing complex action filters, a **Hybrid Structural / Domain Validation Architecture** with **Option B Whitespace Normalization** is adopted:
     - `LoginRequestDto` (F-15) retains `[Required]` to enforce presence at model binding, but removes `[RegularExpression]`. Requests failing presence checks are rejected with `ValidationProblemDetails` by the framework.
     - `AuthController.Login` (F-04) receives structurally present non-empty requests, normalizes boundary whitespace via `request.EmployeeNumber = request.EmployeeNumber.Trim()`, guaranteeing that `AuthService` receives a sanitized value, and evaluates `Regex.IsMatch(request.EmployeeNumber, @"^\d{4,6}$")`.
   - This ensures non-empty invalid requests reach `AuthController.Login` and return the canonical `INVALID_EMPLOYEE_NUMBER_FORMAT` error contract, while valid 4-, 5-, and 6-digit values (including copy-pasted values with boundary whitespace) authenticate cleanly (`T-23`, `T-24`). Total scope is strictly preserved at **15 files** (12 modified, 3 created; 0 database scripts) with Stage 1B bounded to exactly 4 files (`AuthDtos.cs`, `AuthController.cs`, `LoginPage.tsx`, `ApiIntegrationTests.cs`).

---

## 2. Detailed Explanation of Reconciled Issues

### Issue A — Employee Number Validation Compatibility & Test Database Isolation
- **Database Divergence Acknowledged:** The operational database (`zu_iso_db`) stores 5-digit employee numbers (`41082`, `42015`, `43108`, `48920`, `44521`, `45632`), while the test database (`zu_iso_test_db`) stores 4-digit numbers (`4108`, `4201`, `4310`, `4892`, `4452`, `4563`).
- **Temporary Engineering Compatibility Rule (`^\d{4,6}$`):** Replaced `^\d{4}$` across `AuthController.cs`, `AuthDtos.cs`, and `LoginPage.tsx` as a non-breaking compatibility bridge. **All database records remain 100% untouched.**
- **Strict Test Database Isolation (`T-24`):** Testing 5-digit login against `zu_iso_db` would violate the Triple-Guard isolation invariant. Therefore, `T-24` executes strictly against `zu_iso_test_db` using a synthetic or seeded 5-digit test identity under `zu_iso_test_user`. Test fixtures query existing records by `EmployeeNumber` to prevent unique constraint conflicts (`uq_users_employee_number`).
- **Validation Pipeline & Architectural Delegation (F-15 & F-04):**
  - *Tier 1 — Client Layer (`LoginPage.tsx` — F-07):* Trims boundary whitespace (`cleanEmp = employeeNumber.trim()`). If either field is empty, submission is blocked locally with the required-field error. Local format validation tests against `/^\d{4,6}$/`. Inputs with fewer than 4 digits, more than 6 digits, alphabetic, mixed, or internal whitespace characters (`"41 08"`) immediately set local error state, display a localized Arabic warning banner, and abort form submission without dispatching any network request. Cleaned values are passed to `login(cleanEmp, password)`.
  - *Tier 2 — DTO Structural Model-Binding Layer (`AuthDtos.cs` — F-15):* `LoginRequestDto` retains `[Required]` for both `EmployeeNumber` and `Password` to validate structural presence. Direct HTTP requests that omit credentials, provide `null`, send empty strings `""`, or provide whitespace strings that fail `[Required]` are intercepted by ASP.NET Core `ModelStateInvalidFilter` prior to controller execution, returning standard RFC 7807/9110 `ValidationProblemDetails`. `[RegularExpression]` is intentionally omitted from the DTO. This prevents ASP.NET Core `ModelStateInvalidFilter` from short-circuiting structurally present non-empty payloads, allowing execution to cleanly enter `AuthController.Login`.
  - *Tier 3 — Controller Domain Format Validation Layer (`AuthController.cs` — F-04):* `AuthController.Login` normalizes boundary whitespace via `request.EmployeeNumber = request.EmployeeNumber.Trim()`, and inspects the normalized string against `@"^\d{4,6}$"`. If it fails (due to invalid length, non-numeric characters, or internal whitespace), it returns **HTTP 400 Bad Request** with canonical `ErrorResponseDto` containing `ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"` and localized Arabic message.
  - *Missing / Empty vs. Malformed Format Distinction:*
    - Direct HTTP requests with missing, null, or empty credentials violate `[Required]` and receive standard **HTTP 400 `ValidationProblemDetails`** from `ModelStateInvalidFilter`. The custom `INVALID_REQUEST` response is not promised for requests short-circuited at this tier.
    - Non-empty malformed credentials (<4 digits, >6 digits, alphabetic, mixed alphanumeric, or internal whitespace) pass DTO presence checks, enter `AuthController.Login`, fail controller regex, and return **HTTP 400 Bad Request** with `ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"`.
    - Specific Empty-Input Edge Case (Defense-in-Depth): The check `if (request == null || string.IsNullOrWhiteSpace(request.EmployeeNumber) || string.IsNullOrWhiteSpace(request.Password))` in `AuthController.cs` executes only if an empty or whitespace-only value (`"   "`) bypasses model-state rejection (e.g. under serializers or environments where whitespace strings are bound without triggering `[Required]`, or in direct unit-test calls), returning **HTTP 400 Bad Request** with `ErrorCode = "INVALID_REQUEST"`.
  - *Preservation of Bounded Scope:* This clean delegation achieves 100% conformance with `T-23`, `T-24`, and `T-25` using the approved 4-file Stage 1B scope, requiring zero additional files or custom pipeline filters.
- **Whitespace Policy Clarification (Option B: Permissive Boundary Normalization with Strict Internal Rejection):**
  - *Policy Selection:* **Option B** is explicitly chosen over Option A. Real-world users frequently copy-paste employee numbers from emails, spreadsheets, or HR notifications, which often contain accidental boundary whitespace (e.g. `" 4108 "`). Rejecting boundary whitespace degrades usability without any security benefit. Conversely, internal whitespace (e.g. `"41 08"`) represents a corrupted or ambiguous digit sequence and must be strictly rejected.
  - *Sanitized Propagation to Downstream Services:* Mutating `request.EmployeeNumber = request.EmployeeNumber.Trim();` in `AuthController.cs` ensures that `AuthService.AuthenticateUserAsync(request)` receives the clean, canonical 4–6 digit string. Un-trimmed strings are never propagated into database queries, logging, or issued JWT tokens.
  - *Comprehensive Validation Matrix Table:*

| Input Category | Example Payload | Client Action (`LoginPage.tsx`) | DTO Binding (`AuthDtos.cs`) | Controller Action (`AuthController.cs`) | Value to `AuthService` | HTTP Response |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Clean Valid 4-6 Digits** | `"4108"`, `"41082"`, `"123456"` | Trims to `"4108"`; passes `/^\d{4,6}$/`; dispatches POST | Binds to `request.EmployeeNumber`; `[Required]` passes | Normalizes; passes `Regex.IsMatch` | `"4108"` passed to `AuthService` | **HTTP 200 OK** (JWT Token) |
| **Boundary Whitespace (Leading/Trailing)** | `" 4108 "`, `"  41082"`, `"123456 "` | Trims to `"4108"`; passes `/^\d{4,6}$/`; dispatches POST | Binds to `request.EmployeeNumber`; `[Required]` passes | Normalizes to `"4108"`; passes `Regex.IsMatch` | `"4108"` (normalized) passed to `AuthService` | **HTTP 200 OK** (JWT Token) |
| **Internal Whitespace** | `"41 08"`, `" 41 08 "`, `"4 1082"` | Trims to `"41 08"`; fails `/^\d{4,6}$/`; blocks locally | Binds to `request.EmployeeNumber`; `[Required]` passes | Normalizes to `"41 08"`; fails `Regex.IsMatch` | Halted; never reaches `AuthService` | **HTTP 400 Bad Request** (`INVALID_EMPLOYEE_NUMBER_FORMAT`) |
| **Invalid Length (<4 or >6)** | `"123"`, `"1234567"` | Trims; fails `/^\d{4,6}$/`; blocks locally | Binds to `request.EmployeeNumber`; `[Required]` passes | Normalizes; fails `Regex.IsMatch` | Halted; never reaches `AuthService` | **HTTP 400 Bad Request** (`INVALID_EMPLOYEE_NUMBER_FORMAT`) |
| **Non-Numeric / Mixed** | `"abcd"`, `"410a"`, `"41-08"` | Trims; fails `/^\d{4,6}$/`; blocks locally | Binds to `request.EmployeeNumber`; `[Required]` passes | Normalizes; fails `Regex.IsMatch` | Halted; never reaches `AuthService` | **HTTP 400 Bad Request** (`INVALID_EMPLOYEE_NUMBER_FORMAT`) |
| **Pure Whitespace (Framework Intercepted)** | `"   "`, `"	"` | Trims to `""`; caught by empty check; blocks locally | Fails `[Required]`; short-circuited by filter | Not reached (or caught by `IsNullOrWhiteSpace` if bypassing filter) | Halted; never reaches `AuthService` | **HTTP 400 Bad Request** (`ValidationProblemDetails`; fallback: `INVALID_REQUEST`) |
| **Missing / Null / Empty String** | `null`, `""`, `{}` | Caught by empty check; blocks locally | Fails `[Required]`; short-circuited by filter | Not reached (or caught by `request == null` if bypassing filter) | Halted; never reaches `AuthService` | **HTTP 400 Bad Request** (`ValidationProblemDetails`) |

- **Governance Flag:** Formally logged as `GOV-DEC-EMP-FORMAT` pending official confirmation from Zarqa University IT/HR.

---

### Issue B — Lead Auditor Authorization & Dual-Role Consistency
- **Base Authorized Set vs. Filtered List:**
  $$\mathcal{A}_{\text{result}}(U, \Phi) = \mathcal{A}_{\text{authorized}}(U) \cap \mathcal{A}_{\text{matching}}(\Phi) \subseteq \mathcal{A}_{\text{authorized}}(U)$$
  Client-supplied filters can only narrow the base authorized set and can never widen it.
- **Server-Derived Authorization Protection:** Internal fields (`EnforceOwnershipScope`, `AuthorizedLeadAuditorUserId`, `AuthorizedUnitId`) are decorated with `[BindNever]`. Any client query string attempts to override them are ignored and overwritten by controller logic derived from verified claims and database appointments.
- **Dual-Role User (`auditor.lead`):**
  - **Audit Listing (`GET /api/v1/audits`):** Returns the union of assigned lead audits and `FAC_IT` unit audits.
  - **Audit Detail (`GET /api/v1/audits/{id}`):** Authorized if and only if the audit belongs to the union scope.
  - **Sufficiency Evaluation:** Permitted exclusively on audits assigned as Lead Auditor.
  - **Governance Flag:** Logged as `GOV-DEC-DUAL-ROLE` pending institutional governance ratification.

---

### Issue C — Evidence Mapping Permissions & ISO Requirement Availability
- **Backend Evidence Subsystem Pre-Compatibility (Stage 1.0.4 Audit):**
  Verified that `EvidenceController.cs` and `EvidenceService.cs` already enforce the exact dual-role and single-role mapping rules without modification:
  - Pure Lead Auditor cannot create mappings (`403 Forbidden`).
  - Dual-role user (`auditor.lead`) can create mappings for `FAC_IT` during `EvidenceCollection`, but receives HTTP 403 Forbidden for audits outside `FAC_IT` even if assigned as Lead Auditor.
  - Quality Manager retains global institutional mapping authority.
- **Frontend Button Visibility:** The "Link Evidence to Requirement" button renders in `EvidenceWorkspaceModal.tsx` only when `audit.currentStatus === 'EvidenceCollection'` and the caller is Quality Manager or the assigned unit Quality Officer (`canUpload = true`). It is **never rendered to Lead Auditors**.
- **ISO Standard Availability State Machine:** Direct inspection confirmed `ISO_9001_2015` has 5 requirements and `ISO_21001_2025` has **0 requirements**. `MapRequirementModal.tsx` populates requirements strictly for the audit's standard and displays an explanatory Arabic warning banner for empty standards (ISO 21001), disabling submission.
- **Absence of Delete Endpoint Documented:** Formally noted that the backend has no `DELETE /api/v1/evidence/mappings/{id}` endpoint; the UI will not promise unmapping or in-place replacement.

---

### Issue D — Frontend Role Navigation Isolation & Test Traceability
- **Inspection of Existing Tests:**
  An audit of existing frontend tests revealed:
  - `AppOfficersWorkflow.test.tsx` tests the officer appointment and removal workflow.
  - `EvidenceWorkspaceModal.test.tsx` tests the evidence workspace modal tabs and actions.
  - `StartEvidenceCollectionModal.test.tsx` and `PromoteAuditModal.test.tsx` test specific lifecycle transition dialogs.
  None of these existing test files provide a clean, isolated harness for verifying top-level `App.tsx` role-gated navigation tabs and buttons.
- **Addition of Dedicated Test Harness (F-14):**
  `frontend/src/App.test.tsx` is introduced to explicitly verify:
  - `T-26`: Pure Quality Officer does not see QM Dashboard, Officers, or Units tabs, nor administrative action buttons.
  - `T-27`: Pure Lead Auditor and dual-role `auditor.lead` do not see QM administrative sections unless holding `ROLE_QUALITY_MANAGER`.

---

### Issue E — PostgreSQL SUPERUSER Privilege Risk Decoupled
- **Decoupled from Code Tasks:** Database role alteration was completely removed from Stage 1 code execution. Stage 1 will not execute `ALTER ROLE`, `REVOKE`, or `GRANT`.
- **Logged as Production Blocker:** Categorized as **`INFRA-SEC-01` (Critical Production-Readiness Blocker)** with a dedicated DBA-controlled remediation procedure (backup, revocation, connection pool recycling, and rollback script).

---

## 3. Remaining Unresolved Institutional Governance Decisions

| Decision ID | Domain | Subject | Current Engineering Default | Institutional Requirement |
| :---: | :--- | :--- | :--- | :--- |
| **`GOV-DEC-EMP-FORMAT`** | Identity / Auth | Official employee number format at Zarqa University. | `^\d{4,6}$` (compatibility rule) | Formal written confirmation from Zarqa University IT/HR Department. |
| **`GOV-DEC-DUAL-ROLE`** | Authorization | Institutional approval of dual-role union-of-scopes visibility. | Union of assigned audits and unit audits on list and detail. | Deanship decision on whether dual-role users require an explicit context switcher. |
| **`GOV-DEC-ISO-21001`** | Quality Standards | Official clause and requirement definitions for ISO 21001:2025. | UI displays empty standard state; blocks mapping. | Deanship of Quality must officially provide the educational standard clause catalog. |
| **`INFRA-SEC-01`** | Infrastructure | PostgreSQL SUPERUSER privilege remediation for `zu_iso_user`. | Decoupled from Stage 1 code; logged as production blocker. | Database administrator maintenance window execution using provided script. |

---

## 4. Final Reconciled File Scope (15 Files Total)

The file scope is strictly bounded to exactly **15 files** across backend API, backend tests, frontend UI, and frontend tests. Zero database scripts are included:

```
┌────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│                                       RECONCILED FILE MATRIX                                           │
├─────┬────────────────────────────────────────────────────────────────┬──────────────┬──────────────────┤
│ Ref │ File Path                                                      │ Layer        │ Action           │
├─────┼────────────────────────────────────────────────────────────────┼──────────────┼──────────────────┤
│ F-01│ backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs              │ Backend API  │ Modify           │
│ F-02│ backend/ZU.IsoSystem.Api/Services/AuditService.cs              │ Backend Svc  │ Modify           │
│ F-03│ backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs       │ Backend Ctrl │ Modify           │
│ F-04│ backend/ZU.IsoSystem.Api/Controllers/AuthController.cs         │ Backend Ctrl │ Modify           │
│ F-05│ backend/ZU.IsoSystem.Api.Tests/ApiIntegrationTests.cs          │ Backend Test │ Modify           │
│ F-06│ backend/ZU.IsoSystem.Api.Tests/AuditSchedulingTests.cs         │ Backend Test │ Modify           │
│ F-07│ frontend/src/components/auth/LoginPage.tsx                     │ Frontend UI  │ Modify           │
│ F-08│ frontend/src/components/evidence/MapRequirementModal.tsx       │ Frontend UI  │ CREATE           │
│ F-09│ frontend/src/components/evidence/EvidenceWorkspaceModal.tsx    │ Frontend UI  │ Modify           │
│ F-10│ frontend/src/components/evidence/UploadEvidenceModal.tsx       │ Frontend UI  │ Modify           │
│ F-11│ frontend/src/App.tsx                                           │ Frontend UI  │ Modify           │
│ F-12│ frontend/src/components/evidence/EvidenceWorkspaceModal.test.tsx│ Frontend Test│ Modify           │
│ F-13│ frontend/src/components/evidence/MapRequirementModal.test.tsx   │ Frontend Test│ CREATE           │
│ F-14│ frontend/src/App.test.tsx                                      │ Frontend Test│ CREATE           │
│ F-15│ backend/ZU.IsoSystem.Api/Models/DTOs/AuthDtos.cs              │ Backend API  │ Modify           │
└─────┴────────────────────────────────────────────────────────────────┴──────────────┴──────────────────┘
```

- **Backend Source Files (5):** `AuditDtos.cs` (F-01), `AuditService.cs` (F-02), `AuditsController.cs` (F-03), `AuthController.cs` (F-04), `AuthDtos.cs` (F-15)
- **Backend Test Files (2):** `ApiIntegrationTests.cs` (F-05), `AuditSchedulingTests.cs` (F-06)
- **Frontend Source Files (5):** `LoginPage.tsx` (F-07), `EvidenceWorkspaceModal.tsx` (F-09), `UploadEvidenceModal.tsx` (F-10), `App.tsx` (F-11) (Modify) + `MapRequirementModal.tsx` (F-08) (**CREATE**)
- **Frontend Test Files (3):** `EvidenceWorkspaceModal.test.tsx` (F-12) (Modify) + `MapRequirementModal.test.tsx` (F-13) (**CREATE**) + `App.test.tsx` (F-14) (**CREATE**)
- **Database Scripts (0):** *None (Zero)*

---

## 5. Authoritative Acceptance Criteria Checklist (27 Test Cases)

The acceptance checklist spans all 27 testable criteria detailed in [STAGE_1_0_IMPLEMENTATION_SCOPE.md](file:///c:/Users/moham/Desktop/ISO%20Frontend/STAGE_1_0_IMPLEMENTATION_SCOPE.md#L268-L316), all currently **PENDING IMPLEMENTATION**:

- **Category 1 (Single-Role Lead Auditor):** `T-01` to `T-04` *(Assigned list, unassigned omission, assigned detail 200, unassigned detail 403)*.
- **Category 2 (Single-Role Quality Officer):** `T-05` to `T-08` *(Own unit list, foreign unit omission, own unit detail 200, foreign unit detail 403)*.
- **Category 3 (Dual-Role User `auditor.lead`):** `T-09` to `T-16` *(Assigned list, unit list, foreign omission, detail 200 for both, foreign detail 403, filter narrowing guard, sufficiency evaluation guard, strengthened dual-role mapping positive and negative guard)*.
- **Category 4 (Quality Manager Oversight):** `T-17` to `T-19` *(Global list, global detail, global mapping)*.
- **Category 5 (General Evidence Permissions):** `T-20` to `T-22` *(Pure Lead Auditor mapping prohibition, foreign unit mapping prohibition, `EvidenceCollection` lifecycle boundary)*.
- **Category 6 (Authentication Compatibility & Input Validation):**
  - **`T-23` (4-Digit Login Compatibility in Test Database):** Authenticates via `POST /api/v1/auth/login` using 4-digit test user `qm.dev` (`4108`) exclusively in `zu_iso_test_db`.
  - **`T-24` (5-Digit Login Compatibility in Test Database):** Authenticates via `POST /api/v1/auth/login` using an isolated 5-digit test account exclusively in `zu_iso_test_db` under the Triple-Guard pattern; zero connections to `zu_iso_db`.
  - **`T-25` (Frontend/Backend Validation Rejection Distinction & Whitespace Policy):**
    - *Valid Boundaries & Boundary Normalization (Option B):* 4-digit, 5-digit, and 6-digit numbers—including inputs with leading or trailing whitespace (e.g. `" 4108 "`, `"  41082"`, `"123456 "`)-are normalized via trimming. They satisfy `[Required]` in `AuthDtos.cs` (F-15), pass `Regex.IsMatch(request.EmployeeNumber, @"^\d{4,6}$")` in `AuthController.cs` (F-04), and pass the normalized string (`request.EmployeeNumber = request.EmployeeNumber.Trim()`) to `AuthService.AuthenticateUserAsync`, proceeding to clean authentication.
    - *Frontend Rejection:* Local client-side form rejection in `LoginPage.tsx` (blocks submission, localized Arabic error banner) for inputs with internal whitespace (`"41 08"`, `" 41 08 "`), invalid lengths (`<4`, `>6`), or non-numeric characters, as well as missing fields.
    - *Backend Format Rejection (Direct HTTP Non-Empty Payload):* Direct HTTP API rejection (`POST /api/v1/auth/login`) with **HTTP 400 Bad Request** and canonical `ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"` for non-empty payloads with internal whitespace (`"41 08"`), invalid lengths (`<4`, `>6`), alphabetic, or mixed alphanumeric characters. Downstream `AuthService` is never invoked.
    - *Backend Missing / Empty Credentials (Model-State Short-Circuit):* Direct HTTP requests omitting employee number or password, or submitting `null` or empty strings `""`, violate `[Required]` and are short-circuited by ASP.NET Core's `ModelStateInvalidFilter`, returning **HTTP 400 Bad Request** with standard RFC 7807/9110 `ValidationProblemDetails`. If any empty or whitespace-only input (`"   "`) bypasses model-state rejection, it is caught inside `AuthController.Login` by `string.IsNullOrWhiteSpace`, returning **HTTP 400 Bad Request** with defense-in-depth response `ErrorCode = "INVALID_REQUEST"`.
- **Category 7 (Frontend Role Navigation Isolation — Verified via `App.test.tsx`):**
  - **`T-26` (Quality Officer Navigation Isolation):** Pure Quality Officer does not see Quality Manager Dashboard, Officers, or Units navigation sections in `App.tsx`. Verified in `frontend/src/App.test.tsx`.
  - **`T-27` (Lead Auditor & Dual-Role Navigation Isolation):** Pure Lead Auditor and dual-role user do not see Quality Manager Dashboard, Officers, or Units navigation sections in `App.tsx` unless holding `ROLE_QUALITY_MANAGER`. Verified in `frontend/src/App.test.tsx`.

---

## 6. Safety & Integrity Confirmation

- **Application Source Code & Tests:** 0 files modified, 0 files created.
- **Databases (`zu_iso_db` & `zu_iso_test_db`):** 0 writes, 0 updates, 0 inserts, 0 deletes, 0 schema alterations.
- **PostgreSQL Roles:** 0 role alterations, 0 permission grants, 0 privilege revocations.
- **Configuration & Secrets:** 0 modifications to `appsettings.json`, environment variables, or secrets.
- **Version Control:** Zero Git commands executed (`git status`, `git diff`, `git add`, `git commit`, `git checkout`, `git push`).
- **Dependencies:** 0 packages installed.
- **Transitions & AI Agents:** T-03 through T-10 remain strictly disabled; Findings, CAP, and AI agents remain unimplemented.
- **Execution Status:** Strictly read-only documentation task completed. Implementation remains fully blocked pending explicit user authorization.
