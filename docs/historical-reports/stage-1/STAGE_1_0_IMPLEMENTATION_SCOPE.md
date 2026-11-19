# Stage 1.0 — Stage 1 Implementation Scope & Architectural Blueprint (Reconciled V7.3)

**Document ID:** `ZU-ISO-STAGE-1-0-SCOPE-V7-3`  
**Reconciliation Version:** 7.3 (Post Stage 1B Validation Contract Final Reconciliation)  
**Evaluation Date:** October 31, 2026  
**Execution Mode:** Architectural Specification (Strictly Read-Only Blueprint)  
**Target Milestone:** Stage 1 Implementation (Core Foundation, Authorization Scoping & Evidence Mapping)  
**Status:** Final Specification; Pipeline Model-State Short-Circuit & Option B Whitespace Reconciled; Implementation Pending Explicit User Authorization

---

## 1. Executive Summary & Mission Scope

This document represents the finalized, internally consistent architectural blueprint for **Stage 1: Core Foundation, Authorization Scoping & Evidence Mapping**. It resolves all acceptance-readiness issues identified across Stages 1.0.1 through 1.0.6, and incorporates the Stage 1B Validation Contract Reconciliation:
1. **Frontend Test Traceability for Navigation (`App.test.tsx`):** Adds `frontend/src/App.test.tsx` as a new test file (F-14) to provide dedicated, decoupled unit testing for role-gated navigation isolation (`T-26` and `T-27`).
2. **Strict Test Database Isolation for 5-Digit Authentication (`T-24`):** Mandates that five-digit employee number compatibility is tested **exclusively against `zu_iso_test_db`** using an isolated test identity under the verified Triple-Guard pattern. Zero test suites connect to `zu_iso_db`.
3. **Frontend/Backend Validation Distinction (`T-25`):** Clarifies the expected behavior between local client-side rejection (submission blocked, localized message displayed) and direct API submission (HTTP 400 Bad Request with `INVALID_EMPLOYEE_NUMBER_FORMAT`).
4. **Canonical Naming & Strengthened Dual-Role Mapping (`T-16`):** Unified property naming to `AuthorizedLeadAuditorUserId` and detailed both positive (`FAC_IT`) and negative (cross-unit HTTP 403) assertions for dual-role evidence mapping.
5. **Decoupled Infrastructure Security:** Database role alterations remain completely excluded from application code and logged as an independent Infrastructure Production Blocker (`INFRA-SEC-01`).
6. **Authentication Validation Pipeline & Whitespace Reconciliation (`AuthDtos.cs` — F-15 & `AuthController.cs` — F-04):** Reconciles the two-tier validation pipeline with ASP.NET Core `[ApiController]` semantics and establishes an unambiguous whitespace policy (**Option B: Permissive Boundary Normalization with Strict Internal Rejection**). In `backend/ZU.IsoSystem.Api/Models/DTOs/AuthDtos.cs` (F-15), `LoginRequestDto` retains `[Required]` for structural presence, meaning direct HTTP requests with missing, null, or empty credentials violate model state and are intercepted by `ModelStateInvalidFilter`, returning standard RFC 7807/9110 `ValidationProblemDetails` before action execution. Format validation regex is deliberately omitted from the DTO, guaranteeing that structurally present non-empty malformed inputs (`<4`, `>6`, non-digits, internal whitespace) reach `AuthController.Login` (F-04). In `AuthController.Login`, leading and trailing whitespace is normalized via `request.EmployeeNumber = request.EmployeeNumber.Trim()`, and `Regex.IsMatch(request.EmployeeNumber, @"^\d{4,6}$")` rejects invalid formats with the canonical `ErrorResponseDto` (`ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"`), satisfying `T-25`. The controller's `string.IsNullOrWhiteSpace` check acts as a defense-in-depth fallback (returning `INVALID_REQUEST`) for any empty edge case not intercepted by `ModelStateInvalidFilter`. Valid 4-, 5-, and 6-digit values authenticate cleanly (satisfying `T-23` and `T-24`). Total scope is strictly preserved at **15 files** (12 modified, 3 created).

---

## 2. Authorization Consistency & Role-Specific Policy

### 2.1 Effective Authorization Policy by Role

```
┌──────────────────────────────────────────────────────────────────────────────────────────────────┐
│                                   ROLE AUTHORIZATION MATRIX                                      │
├──────────────────────┬──────────────────────┬──────────────────────┬─────────────────────────────┤
│ Operational Role     │ Base List Scope (GET)│ Detail Scope (GET)   │ Evidence Actions            │
├──────────────────────┼──────────────────────┼──────────────────────┼─────────────────────────────┤
│ Quality Manager      │ Global Institutional │ Global Institutional │ Can create mappings for all │
│ (ROLE_QUALITY_MGR)   │ Base Set             │ Access (All Audits)  │ audits in EvidenceCollection│
├──────────────────────┼──────────────────────┼──────────────────────┼─────────────────────────────┤
│ Pure Quality Officer │ Restricted to active │ Restricted to active │ Can create mappings only for│
│ (ROLE_QUALITY_OFFICER│ unit (assignedUnitId)│ unit (assignedUnitId)│ assigned unit in Collection.│
│  only)               │                      │                      │ Sufficiency eval: FORBIDDEN.│
├──────────────────────┼──────────────────────┼──────────────────────┼─────────────────────────────┤
│ Pure Lead Auditor    │ Restricted to audits │ Restricted to audits │ Mapping creation: FORBIDDEN.│
│ (ROLE_LEAD_AUDITOR   │ where LeadAuditor == │ where LeadAuditor == │ Exclusive authority for     │
│  only)               │ callerUserId         │ callerUserId         │ sufficiency evaluation.     │
├──────────────────────┼──────────────────────┼──────────────────────┼─────────────────────────────┤
│ Dual-Role User       │ Union of:            │ Union of:            │ Mapping: ONLY via active QO │
│ (auditor.lead:       │ 1. Assigned audits   │ 1. Assigned audits   │ unit path (FAC_IT).         │
│  LeadAuditor + QO)   │ 2. Active unit audits│ 2. Active unit audits│ Sufficiency eval: ONLY on   │
│                      │                      │                      │ audits assigned as Lead.    │
└──────────────────────┴──────────────────────┴──────────────────────┴─────────────────────────────┘
```

#### Detailed Policy Definitions
1. **Quality Manager (`ROLE_QUALITY_MANAGER`):**
   - Base authorized set encompasses all institutional audits across all cycles and organizational units.
   - May view any audit detail by ID and create evidence requirement mappings for any audit during `EvidenceCollection`.
2. **Pure Quality Officer (`ROLE_QUALITY_OFFICER` only):**
   - Base authorized set is strictly constrained to audits belonging to the user's actively assigned organizational unit (`a.OrganizationalUnitId == assignedUnitId`).
   - Detail retrieval is authorized if and only if the audit belongs to that active unit.
   - Evidence requirement mapping is permitted only for audits in `EvidenceCollection` belonging to that active unit.
   - Sufficiency evaluation is strictly forbidden (`403 Forbidden`).
3. **Pure Lead Auditor (`ROLE_LEAD_AUDITOR` only):**
   - Base authorized set is strictly constrained to audits where the caller is the assigned Lead Auditor (`a.LeadAuditorUserId == callerUserId`).
   - Detail retrieval is authorized if and only if `audit.LeadAuditorUserId == callerUserId`.
   - Sufficiency evaluation (`PUT /api/v1/evidence/mappings/{id}/evaluation`) is permitted exclusively on assigned audits.
   - Evidence requirement mapping creation is **strictly forbidden** on all audits (`403 Forbidden`).
4. **Dual-Role User (`auditor.lead` — Lead Auditor + Quality Officer `FAC_IT`):**
   - **Base Authorized Set ($\mathcal{A}_{\text{authorized}}$):** Formed by the strict **union** of:
     1. Audits assigned to the caller as Lead Auditor (`a.LeadAuditorUserId == callerUserId`), **AND**
     2. Audits belonging to the caller's active Quality Officer unit (`a.OrganizationalUnitId == assignedUnitId`).
   - **Detail Retrieval (`GET /api/v1/audits/{id}`):** Authorized if and only if the audit belongs to $\mathcal{A}_{\text{authorized}}$:
     `audit.LeadAuditorUserId == callerUserId || (isQualityOfficer && audit.OrganizationalUnitId == assignedUnitId)`.
     Audits outside both scopes return **HTTP 403 Forbidden**.
   - **Evidence Sufficiency Evaluation:** Permitted **exclusively** on audits where `audit.LeadAuditorUserId == callerUserId`. Holding the Quality Officer role for `FAC_IT` does not permit sufficiency evaluation on `FAC_IT` audits led by another auditor.
   - **Evidence Requirement Mapping:** Permitted **exclusively through the Quality Officer authorization path** for audits belonging to the caller's active assigned unit (`FAC_IT`) while the audit is in `EvidenceCollection`. Holding the Lead Auditor role alone never confers mapping authority for any audit.
   - **Governance Flag (`GOV-DEC-DUAL-ROLE`):** This union contract represents the safest engineering default to eliminate list/detail discrepancies. It is formally logged as pending institutional governance ratification.

---

### 2.2 Query and Detail Authorization Equivalence

#### 1. Definition of the Base Role-Authorized Audit Set
Let $U$ be an authenticated user with identity $U.\text{Id}$, assigned roles $\mathcal{R}_U$, and active Quality Officer appointment unit $U.\text{AssignedUnitId}$.  
The **Base Role-Authorized Audit Set** $\mathcal{A}_{\text{authorized}}(U) \subseteq \mathcal{A}_{\text{all}}$ is defined as:

$$\mathcal{A}_{\text{authorized}}(U) = 
\begin{cases} 
\mathcal{A}_{\text{all}} & \text{if } \text{ROLE\_QUALITY\_MANAGER} \in \mathcal{R}_U \\
\{ A \in \mathcal{A}_{\text{all}} \mid \text{IsMatch}(U, A) \} & \text{otherwise}
\end{cases}$$

Where:
$$\text{IsMatch}(U, A) \iff (\text{ROLE\_LEAD\_AUDITOR} \in \mathcal{R}_U \land A.\text{LeadAuditorUserId} = U.\text{Id}) \lor (\text{ROLE\_QUALITY\_OFFICER} \in \mathcal{R}_U \land A.\text{OrganizationalUnitId} = U.\text{AssignedUnitId})$$

#### 2. Detail Endpoint Authorization Rule
For every audit record $A \in \mathcal{A}_{\text{all}}$:

$$\text{GET } /\text{api/v1/audits}/A.\text{Id} \to 200 \text{ OK} \iff A \in \mathcal{A}_{\text{authorized}}(U)$$

If $A \notin \mathcal{A}_{\text{authorized}}(U)$, the detail endpoint returns **HTTP 403 Forbidden**.

#### 3. Filtered List Endpoint Result Set
When user $U$ queries the list endpoint with optional client filters $\Phi = (\text{status}, \text{unitId}, \text{standardId})$:

$$\mathcal{A}_{\text{result}}(U, \Phi) = \mathcal{A}_{\text{authorized}}(U) \cap \mathcal{A}_{\text{matching}}(\Phi)$$

Where $\mathcal{A}_{\text{matching}}(\Phi) = \{ A \in \mathcal{A}_{\text{all}} \mid A \text{ satisfies all non-null filters in } \Phi \}$.

#### 4. The Monotonicity Invariant (Scope Expansion Prevention)
Because set intersection is monotonic:

$$\mathcal{A}_{\text{result}}(U, \Phi) \subseteq \mathcal{A}_{\text{authorized}}(U)$$

- **Filtering Only Narrows:** Client query filters can **only narrow** the base authorized set; they can **never widen** it.
- **No False Equivalence:** An audit $A \in \mathcal{A}_{\text{authorized}}(U)$ is authorized for detail retrieval by user $U$, but will appear in a filtered list query if and only if it matches all user-supplied filter parameters $\Phi$.
- **Equivalence at Unfiltered Base:** When no client filters are supplied ($\Phi = \emptyset$), the list result set is identically equal to the base authorized set: $\mathcal{A}_{\text{result}}(U, \emptyset) \equiv \mathcal{A}_{\text{authorized}}(U)$.

---

### 2.3 Protection of Server-Derived Authorization Fields

To prevent parameter tampering, privilege escalation, or mass-assignment vulnerabilities:

1. **`[BindNever]` Attribute Enforcement:**
   In `AuditDtos.cs`, the authorization fields are marked with `[BindNever]` and internal setters:
   ```csharp
   public class AuditFilterDto
   {
       // User-Supplied Query Parameters (Client-Bindable)
       public string? Status { get; set; }
       public Guid? UnitId { get; set; }
       public Guid? StandardId { get; set; }

       // Server-Derived Authorization Fields (Protected from Client Binding)
       [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
       public bool EnforceOwnershipScope { get; internal set; }

       [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
       public Guid? AuthorizedLeadAuditorUserId { get; internal set; }

       [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
       public Guid? AuthorizedUnitId { get; internal set; }
   }
   ```
2. **Controller Derivation Guarantee:**
   The controller derives these properties strictly from authenticated JWT claims (`ClaimTypes.NameIdentifier`), role membership (`User.IsInRole`), and the database-verified active Quality Officer appointment.
3. **Tamper-Proof Invariant:**
   Any client attempt to pass `?enforceOwnershipScope=false`, `?authorizedLeadAuditorUserId=...`, or `?authorizedUnitId=...` in the query string is ignored by ASP.NET Core model binding and unconditionally overwritten by controller logic before calling `_auditService.GetAuditsAsync`.

---

## 3. Reconciled File Scope Matrix (15 Files Total)

The implementation scope is strictly bounded to exactly **15 files** across backend API, backend tests, frontend UI, and frontend tests. Zero database scripts are included:

| Ref | Exact File Path | Layer | Action | Purpose of Change | Related Acceptance Tests |
| :---: | :--- | :---: | :---: | :--- | :--- |
| **F-01** | `backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs` | Backend API | Modify | Add `[BindNever]` server-derived fields: `AuthorizedLeadAuditorUserId`, `AuthorizedUnitId`, `EnforceOwnershipScope`. | `T-01` to `T-16` |
| **F-02** | `backend/ZU.IsoSystem.Api/Services/AuditService.cs` | Backend Svc | Modify | Apply server authorization predicate: `(LeadAuditor == id OR Unit == id)` in `GetAuditsAsync`. | `T-01` to `T-16` |
| **F-03** | `backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs` | Backend Ctrl | Modify | Server-derive authorization fields in `GetAudits`; enforce base authorization set in `GetAuditById`. | `T-01` to `T-19` |
| **F-04** | `backend/ZU.IsoSystem.Api/Controllers/AuthController.cs` | Backend Ctrl | Modify | Normalize boundary whitespace (Option B: `request.EmployeeNumber = request.EmployeeNumber.Trim()`); enforce `@"^\d{4,6}$"`, rejecting internal whitespace with `INVALID_EMPLOYEE_NUMBER_FORMAT`; retain `INVALID_REQUEST` as defense-in-depth; pass normalized value to `AuthService`. | `T-23`, `T-24`, `T-25` |
| **F-05** | `backend/ZU.IsoSystem.Api.Tests/ApiIntegrationTests.cs` | Backend Test | Modify | Verify 4-digit, 5-digit, and 6-digit authentication exclusively in `zu_iso_test_db`; assert rejection of invalid lengths. | `T-23`, `T-24`, `T-25` |
| **F-06** | `backend/ZU.IsoSystem.Api.Tests/AuditSchedulingTests.cs` | Backend Test | Modify | Implement integration tests for Single-role LA, Single-role QO, Dual-role, QM, and filter conjunctions. | `T-01` to `T-19` |
| **F-07** | `frontend/src/components/auth/LoginPage.tsx` | Frontend UI | Modify | Trim boundary whitespace (`cleanEmp = employeeNumber.trim()`); validate against `/^\d{4,6}$/`; reject internal whitespace/invalid lengths locally with Arabic banner; pass trimmed value to login API. | `T-23`, `T-24`, `T-25` |
| **F-08** | `frontend/src/components/evidence/MapRequirementModal.tsx` | Frontend UI | **CREATE** | Modal interface to link evidence versions to ISO requirements; handles empty standards cleanly. | `T-21`, `T-22` |
| **F-09** | `frontend/src/components/evidence/EvidenceWorkspaceModal.tsx` | Frontend UI | Modify | Add role-gated "Link Evidence" button in `'mappings'` tab (QM and unit QO only); wire modal. | `T-16`, `T-20` |
| **F-10** | `frontend/src/components/evidence/UploadEvidenceModal.tsx` | Frontend UI | Modify | Add optional ISO requirement dropdown to leverage atomic upload-mapping API. | `T-16` |
| **F-11** | `frontend/src/App.tsx` | Frontend UI | Modify | Role-gate navigation tabs: hide QM Dashboard, Officers, and Units from QO and Lead Auditor. | `T-26`, `T-27` |
| **F-12** | `frontend/src/components/evidence/EvidenceWorkspaceModal.test.tsx` | Frontend Test | Modify | Test that "Link Evidence" button renders only for QM/QO during `EvidenceCollection`. | `T-16`, `T-20` |
| **F-13** | `frontend/src/components/evidence/MapRequirementModal.test.tsx` | Frontend Test | **CREATE** | Unit tests for `MapRequirementModal` covering ISO 9001 selection, ISO 21001 empty state, and submission. | `T-21`, `T-22` |
| **F-14** | `frontend/src/App.test.tsx` | Frontend Test | **CREATE** | Dedicated unit tests for `App.tsx` verifying navigation tab and action button isolation per role. | `T-26`, `T-27` |
| **F-15** | `backend/ZU.IsoSystem.Api/Models/DTOs/AuthDtos.cs` | Backend API | Modify | Retain `[Required]` on `LoginRequestDto` (missing/null/empty requests short-circuited via `ValidationProblemDetails`); remove `[RegularExpression]` so non-empty malformed inputs enter `AuthController`, enabling canonical `INVALID_EMPLOYEE_NUMBER_FORMAT` response. | `T-23`, `T-24`, `T-25` |

- **Backend Source Files (5):** `AuditDtos.cs` (F-01), `AuditService.cs` (F-02), `AuditsController.cs` (F-03), `AuthController.cs` (F-04), `AuthDtos.cs` (F-15)
- **Backend Test Files (2):** `ApiIntegrationTests.cs` (F-05), `AuditSchedulingTests.cs` (F-06)
- **Frontend Source Files (5):** `LoginPage.tsx` (F-07), `EvidenceWorkspaceModal.tsx` (F-09), `UploadEvidenceModal.tsx` (F-10), `App.tsx` (F-11) (Modify) + `MapRequirementModal.tsx` (F-08) (**CREATE**)
- **Frontend Test Files (3):** `EvidenceWorkspaceModal.test.tsx` (F-12) (Modify) + `MapRequirementModal.test.tsx` (F-13) (**CREATE**) + `App.test.tsx` (F-14) (**CREATE**)
- **Database Scripts (0):** *None (Zero)*

---

## 4. Proposed Technical Changes Per File

### 4.1 Backend Data Contracts & Logic
1. **`AuditDtos.cs` ([AuditDtos.cs#L80](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs#L80)):**
   ```csharp
   public class AuditFilterDto
   {
       public string? Status { get; set; }
       public Guid? UnitId { get; set; }
       public Guid? StandardId { get; set; }

       // Server-Enforced Internal Fields (Protected against Client Binding)
       [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
       public bool EnforceOwnershipScope { get; internal set; }

       [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
       public Guid? AuthorizedLeadAuditorUserId { get; internal set; }

       [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
       public Guid? AuthorizedUnitId { get; internal set; }
   }
   ```
2. **`AuditService.cs` ([AuditService.cs#L35](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L35)):**
   ```csharp
   if (filter != null)
   {
       // 1. Mandatory Server Authorization Predicate (Base Authorized Set)
       if (filter.EnforceOwnershipScope)
       {
           query = query.Where(a => 
               (filter.AuthorizedLeadAuditorUserId.HasValue && a.LeadAuditorUserId == filter.AuthorizedLeadAuditorUserId.Value) ||
               (filter.AuthorizedUnitId.HasValue && a.OrganizationalUnitId == filter.AuthorizedUnitId.Value)
           );
       }

       // 2. User-Supplied Conjunction Filters (Narrowing Only)
       if (!string.IsNullOrWhiteSpace(filter.Status))
           query = query.Where(a => a.CurrentStatus == filter.Status);
       if (filter.UnitId.HasValue)
           query = query.Where(a => a.OrganizationalUnitId == filter.UnitId.Value);
       if (filter.StandardId.HasValue)
           query = query.Where(a => a.IsoStandardId == filter.StandardId.Value);
   }
   ```
3. **`AuditsController.cs` ([AuditsController.cs#L50-L109](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L50-L109)):**
   In `GetAudits`:
   ```csharp
   if (!isQualityManager)
   {
       filter.EnforceOwnershipScope = true;
       if (isLeadAuditor)
       {
           filter.AuthorizedLeadAuditorUserId = userId;
       }
       if (isQualityOfficer)
       {
           var assignedUnitId = await _authService.GetActiveOfficerUnitIdAsync(userId);
           if (assignedUnitId.HasValue)
           {
               filter.AuthorizedUnitId = assignedUnitId.Value;
           }
       }
   }
   ```
   In `GetAuditById`:
   ```csharp
   if (!isQualityManager)
   {
       var isAuthorizedLead = isLeadAuditor && audit.LeadAuditorUserId == userId;
       var isAuthorizedOfficer = isQualityOfficer && assignedUnitId.HasValue && audit.OrganizationalUnitId == assignedUnitId.Value;

       if (!isAuthorizedLead && !isAuthorizedOfficer)
       {
           return Forbid();
       }
   }
   ```
4. **`AuthController.cs` ([AuthController.cs#L30-L50](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuthController.cs#L30-L50)):**
   ```csharp
   [HttpPost("login")]
   public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
   {
       if (request == null || string.IsNullOrWhiteSpace(request.EmployeeNumber) || string.IsNullOrWhiteSpace(request.Password))
       {
           return BadRequest(new ErrorResponseDto
           {
               ErrorCode = "INVALID_REQUEST",
               Message = "البيانات المطلوبة لتسجيل الدخول غير مكتملة."
           });
       }

       // Whitespace Policy (Option B): Normalize leading/trailing boundary whitespace before validation and authentication
       request.EmployeeNumber = request.EmployeeNumber.Trim();

       if (!System.Text.RegularExpressions.Regex.IsMatch(request.EmployeeNumber, @"^\d{4,6}$"))
       {
           return BadRequest(new ErrorResponseDto
           {
               ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT",
               Message = "الرقم الوظيفي يجب أن يتكون من 4 إلى 6 أرقام."
           });
       }

       var result = await _authService.AuthenticateUserAsync(request);
       ...
   ```
5. **`AuthDtos.cs` ([AuthDtos.cs#L10](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuthDtos.cs#L10)):**
   ```csharp
   public class LoginRequestDto
   {
       [Required(ErrorMessage = "الرقم الوظيفي مطلوب")]
       public string EmployeeNumber { get; set; } = string.Empty;

       [Required(ErrorMessage = "كلمة المرور مطلوبة")]
       public string Password { get; set; } = string.Empty;
   }
   ```
   **Validation Pipeline & Whitespace Reconciliation Rationale (Option B Selected):**  
   In ASP.NET Core Web API, controllers decorated with `[ApiController]` execute `ModelStateInvalidFilter` during model binding before action methods are invoked. Reconciling `LoginRequestDto` and `AuthController.Login` requires recognizing the exact boundary between model-state short-circuiting and controller action execution:
   - **Tier 1 — DTO Structural Validation & Model-State Short-Circuit:**
     - `LoginRequestDto` retains `[Required(ErrorMessage = "...")]` on both `EmployeeNumber` and `Password` to enforce structural presence.
     - Direct HTTP requests that omit credentials, provide `null`, send empty strings `""`, or provide whitespace strings that fail `[Required]` are intercepted by ASP.NET Core's `ModelStateInvalidFilter` **before** `AuthController.Login` executes.
     - The framework automatically returns **HTTP 400 Bad Request** with standard RFC 7807/9110 `ValidationProblemDetails` (containing an `errors` object). The custom `ErrorResponseDto` (`INVALID_REQUEST`) is **not** promised for requests intercepted at this tier.
   - **Tier 2 — Controller Domain Format Validation (`AuthController.Login`):**
     - `LoginRequestDto.EmployeeNumber` deliberately omits `[RegularExpression]`. This guarantees that structurally present, non-empty payloads pass model binding (`ModelState.IsValid == true`) and cleanly enter `AuthController.Login`.
     - **Whitespace Policy (Option B — Permissive Boundary Normalization with Strict Internal Rejection):**
       - **Boundary Whitespace (Leading & Trailing):** Inputs with leading or trailing whitespace (e.g. `" 4108 "`, `"  41082"`, `"123456 "`) are tolerated as benign user copy-paste artifacts and normalized immediately via `request.EmployeeNumber = request.EmployeeNumber.Trim();`.
       - **Normalized Value Passed to `AuthService`:** Mutating `request.EmployeeNumber` with the trimmed value guarantees that `AuthService.AuthenticateUserAsync(request)` receives the clean canonical 4–6 digit identifier, preventing un-trimmed values from leaking into database queries or JWT claims.
       - **Internal Whitespace:** Inputs containing whitespace between digits (e.g. `"41 08"`, `" 41 08 "`, `"4 1082"`) preserve their internal space after trimming (`"41 08"`), fail `Regex.IsMatch(request.EmployeeNumber, @"^\d{4,6}$")`, and return **HTTP 400 Bad Request** with canonical `ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"`.
     - **Non-Empty Format Violations (<4, >6, non-digits, internal whitespace):** All structurally present strings failing the 4–6 digit regex return **HTTP 400 Bad Request** with canonical `ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"`.
     - **Controller Defense-in-Depth (`INVALID_REQUEST`):** The check `if (request == null || string.IsNullOrWhiteSpace(request.EmployeeNumber) || string.IsNullOrWhiteSpace(request.Password))` in `AuthController.cs` is retained as a defense-in-depth safety net. It executes only in specific edge cases where empty/whitespace values bypass `ModelStateInvalidFilter` (e.g. whitespace-only strings not rejected by `[Required]`, or direct controller calls in testing), returning **HTTP 400 Bad Request** with `ErrorCode = "INVALID_REQUEST"`.
   - **Valid 4-, 5-, and 6-Digit Logins:** Pass DTO presence validation and controller regex, proceeding cleanly to `AuthService.AuthenticateUserAsync` with the normalized identifier.

---

## 5. Authoritative Acceptance Criteria Checklist (27 Test Cases)

The following 27 testable criteria define the complete acceptance boundary for Stage 1. All criteria are currently **PENDING IMPLEMENTATION**:

### Category 1: Single-Role Lead Auditor
- [ ] **`T-01` (Lead Auditor List Assigned):** Authenticated single-role Lead Auditor calling `GET /api/v1/audits` receives all audits assigned to them.
- [ ] **`T-02` (Lead Auditor List Unassigned Omission):** Audits assigned to other lead auditors are omitted from the list response.
- [ ] **`T-03` (Lead Auditor Detail Assigned - 200 OK):** Calling `GET /api/v1/audits/{id}` for an assigned audit returns HTTP 200 with full audit details.
- [ ] **`T-04` (Lead Auditor Detail Unassigned - 403 Forbidden):** Calling `GET /api/v1/audits/{id}` for an unassigned audit returns HTTP 403 Forbidden.

### Category 2: Single-Role Quality Officer
- [ ] **`T-05` (Quality Officer List Own Unit):** Authenticated Quality Officer calling `GET /api/v1/audits` receives audits belonging to their active unit appointment.
- [ ] **`T-06` (Quality Officer List Foreign Unit Omission):** Audits belonging to other organizational units are omitted from the list response.
- [ ] **`T-07` (Quality Officer Detail Own Unit - 200 OK):** Calling `GET /api/v1/audits/{id}` for an audit in their active unit returns HTTP 200.
- [ ] **`T-08` (Quality Officer Detail Foreign Unit - 403 Forbidden):** Calling `GET /api/v1/audits/{id}` for an audit in another unit returns HTTP 403 Forbidden.

### Category 3: Dual-Role User (`auditor.lead` — Lead Auditor + Quality Officer `FAC_IT`)
- [ ] **`T-09` (Dual-Role List Assigned Lead Audits):** Audits where `LeadAuditorUserId == callerUserId` appear in `GET /api/v1/audits`.
- [ ] **`T-10` (Dual-Role List Unit Audits):** Audits belonging to `FAC_IT` (even if led by another auditor) appear in `GET /api/v1/audits`.
- [ ] **`T-11` (Dual-Role List Foreign Unassigned Omission):** Audits outside `FAC_IT` where caller is not Lead Auditor are strictly omitted.
- [ ] **`T-12` (Dual-Role Detail Authorized Access):** Details are accessible (HTTP 200) for both assigned lead audits and `FAC_IT` unit audits.
- [ ] **`T-13` (Dual-Role Detail Foreign Unassigned - 403 Forbidden):** Calling `GET /api/v1/audits/{id}` for an unassigned audit outside `FAC_IT` returns HTTP 403 Forbidden.
- [ ] **`T-14` (Dual-Role Filter Narrowing Only):** Supplying `?unitId=FAC_PHARMACY` returns only Pharmacy audits led by the caller; never unassigned Pharmacy audits. Supplying a non-existent unit returns an empty list.
- [ ] **`T-15` (Dual-Role Sufficiency Evaluation Guard):** Attempting sufficiency evaluation (`PUT .../evaluation`) on a `FAC_IT` audit led by another auditor returns HTTP 403 Forbidden (`NotAssignedLeadAuditor`).
- [ ] **`T-16` (Dual-Role Evidence Mapping Scope Guard — Positive & Negative):**
  - **Positive Case:** Caller `auditor.lead` (holding `ROLE_LEAD_AUDITOR` globally and active Quality Officer appointment in `FAC_IT`) successfully creates an evidence requirement mapping (`POST /api/v1/evidence/mappings`) for an audit in `FAC_IT` while in `EvidenceCollection` through the active Quality Officer authorization path.
  - **Negative Case (Cross-Unit Mapping Prohibition):** The exact same caller (`auditor.lead`) receives **HTTP 403 Forbidden** (`ForbiddenUnitAccess`) when attempting to create a mapping for an audit belonging to another organizational unit (e.g. `HEALTH_CENTER`), **even if the user is the assigned Lead Auditor for that audit**. The Lead Auditor role alone never confers mapping authority outside the active Quality Officer unit.
  - **Lifecycle Guard:** Creating a mapping for a `FAC_IT` audit when the audit status is not `EvidenceCollection` returns **HTTP 422 Unprocessable Entity**.

### Category 4: Quality Manager Institutional Oversight
- [ ] **`T-17` (Quality Manager List Global Visibility):** Quality Manager calling `GET /api/v1/audits` receives all institutional audits across all faculties and auditors.
- [ ] **`T-18` (Quality Manager Detail Global Access):** Quality Manager can inspect any audit detail by ID across the institution.
- [ ] **`T-19` (Quality Manager Evidence Mapping Access):** Quality Manager can create evidence mappings for any audit during `EvidenceCollection`.

### Category 5: General Evidence Permissions
- [ ] **`T-20` (Pure Lead Auditor Mapping Prohibition):** Any attempt by a pure Lead Auditor to create an evidence requirement mapping returns HTTP 403 Forbidden.
- [ ] **`T-21` (Quality Officer Foreign Unit Mapping Prohibition):** Attempting to map evidence for an audit outside the officer's active unit returns HTTP 403 Forbidden.
- [ ] **`T-22` (Evidence Collection Lifecycle Boundary):** Attempting to map evidence when the audit status is not `EvidenceCollection` returns HTTP 422 Unprocessable Entity.

### Category 6: Authentication Compatibility & Input Validation
- [ ] **`T-23` (4-Digit Login Compatibility in Test Database):** Authenticates via `POST /api/v1/auth/login` using 4-digit test user `qm.dev` (`4108`) exclusively in `zu_iso_test_db`, verifying that login succeeds and returns a valid JWT token.
- [ ] **`T-24` (5-Digit Login Compatibility in Test Database):** Authenticates via `POST /api/v1/auth/login` using an isolated 5-digit test account (e.g. `41082` populated in `zu_iso_test_db` or created in a test fixture), verifying that 5-digit employee numbers authenticate cleanly and return a valid JWT token. **Executed strictly against `zu_iso_test_db` under the Triple-Guard pattern; zero connections to `zu_iso_db`.** *(The operational database value `41082` is referenced solely as historical context, not as a target for test connection).*
- [ ] **`T-25` (Frontend/Backend Validation Rejection Distinction & Whitespace Policy):**
  - **Valid Formats (4 to 6 Digits) & Boundary Normalization (Option B):** Valid 4-digit, 5-digit, and 6-digit employee numbers—including inputs with benign leading and/or trailing whitespace (e.g. `" 4108 "`, `"  41082"`, `"123456 "`)-are normalized via trimming. They satisfy `[Required]` in `AuthDtos.cs` (F-15) and pass `Regex.IsMatch(request.EmployeeNumber, @"^\d{4,6}$")` in `AuthController.cs` (F-04). The sanitized, normalized value (`request.EmployeeNumber = request.EmployeeNumber.Trim()`) is passed to `AuthService.AuthenticateUserAsync`, proceeding to clean authentication (`T-23`, `T-24`).
  - **Frontend Client-Side Rejection:** In `LoginPage.tsx` (F-07), input is trimmed (`cleanEmp = employeeNumber.trim()`). If fields are empty, submission is blocked with the required-field error. Entering `<4` digits (`"123"`), `>6` digits (`"1234567"`), non-numeric characters (`"abcd"`, `"410a"`), or internal whitespace (`"41 08"`, `" 41 08 "`) triggers immediate local client rejection. Form submission is halted (`setSubmitting(false)`), no network request is dispatched, and a localized Arabic validation error banner is displayed.
  - **Backend API Format Rejection (Direct HTTP Non-Empty Payload):** Direct HTTP submission of non-empty invalid payloads (`POST /api/v1/auth/login`) with `<4` digits, `>6` digits, alphabetic, mixed alphanumeric, or internal whitespace characters (`"41 08"`) passes DTO `[Required]` checks, enters `AuthController.Login`, is normalized with boundary trimming, fails `Regex.IsMatch`, and is rejected by `AuthController.cs` with **HTTP 400 Bad Request** and canonical response `ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT"`. Downstream `AuthService` is never reached.
  - **Backend API Missing / Empty Credentials (Model-State Short-Circuit):** Direct HTTP requests omitting employee number or password, or submitting `null` or empty strings `""`, violate `[Required]` on `LoginRequestDto` and are intercepted by ASP.NET Core `ModelStateInvalidFilter` prior to controller execution, returning **HTTP 400 Bad Request** with standard RFC 7807/9110 `ValidationProblemDetails`. If any empty or whitespace-only input (`"   "`) bypasses model-state rejection, it is caught inside `AuthController.Login` by `string.IsNullOrWhiteSpace`, returning **HTTP 400 Bad Request** with defense-in-depth response `ErrorCode = "INVALID_REQUEST"`.

### Category 7: Frontend Role Navigation Isolation (Verified via `App.test.tsx`)
- [ ] **`T-26` (Quality Officer Navigation Isolation):** A pure Quality Officer authenticated in `App.tsx` does not see the "Quality Manager Dashboard", "Quality Officers & Handover", or "Organizational Units" navigation tabs, and cannot see administrative action buttons ("Schedule Audit", "Appoint Quality Officer"). Navigation is scoped strictly to "Unit Audits" and "Unit Evidence". Verified via dedicated test suite in `frontend/src/App.test.tsx`.
- [ ] **`T-27` (Lead Auditor & Dual-Role Navigation Isolation):**
  - A pure Lead Auditor authenticated in `App.tsx` does not see "Quality Manager Dashboard", "Quality Officers & Handover", or "Organizational Units" navigation tabs, and cannot see administrative scheduling or appointment buttons. Navigation is scoped to "Assigned Audits" and "Audit Evidence Evaluation".
  - A dual-role user (`auditor.lead` — Lead Auditor + Quality Officer `FAC_IT`) also does not see Quality Manager administrative sections ("Quality Manager Dashboard", "Quality Officers & Handover", "Organizational Units") unless the user explicitly holds `ROLE_QUALITY_MANAGER`.
  - For `ROLE_QUALITY_MANAGER`, all 4 institutional navigation tabs remain fully visible and operational. Verified via dedicated test suite in `frontend/src/App.test.tsx`.

---

## 6. Remaining Governance Decisions

The following items cannot be safely resolved from codebase inspection alone and remain formally logged as pending institutional governance decisions:

| Decision ID | Domain | Subject | Current Engineering Default | Institutional Requirement |
| :---: | :--- | :--- | :--- | :--- |
| **`GOV-DEC-EMP-FORMAT`** | Identity / Auth | Official employee number format at Zarqa University. | `^\d{4,6}$` (compatibility rule) | Formal written confirmation from Zarqa University IT/HR Department. |
| **`GOV-DEC-DUAL-ROLE`** | Authorization | Institutional approval of dual-role union-of-scopes visibility. | Union of assigned audits and unit audits on list and detail. | Deanship decision on whether dual-role users require an explicit context switcher. |
| **`GOV-DEC-ISO-21001`** | Quality Standards | Official clause and requirement definitions for ISO 21001:2025. | UI displays empty standard state; blocks mapping. | Deanship of Quality must officially provide the educational standard clause catalog. |
| **`INFRA-SEC-01`** | Infrastructure | PostgreSQL SUPERUSER privilege remediation for `zu_iso_user`. | Decoupled from Stage 1 code; logged as production blocker. | Database administrator maintenance window execution using provided script. |

---

## 7. Explicit Exclusions

The following areas remain **strictly excluded** from Stage 1:
1. **NO Activation of Transition T-03 (`Assessment`)** or any subsequent transitions (T-04 through T-10).
2. **NO Implementation of Audit Findings or Nonconformities Subsystem** (no `FindingsController`, no finding creation UI).
3. **NO Implementation of Corrective Action Plans (CAP)**.
4. **NO AI Agent Integration or Background LLM Services**.
5. **NO Fabrication or Seed Injection of ISO 21001 Clauses** (empty state handled cleanly in UI).
6. **NO Modification of PostgreSQL Roles, Grants, or Privileges** (decoupled as DBA task `INFRA-SEC-01`).
7. **NO Operational Database Schema Changes or Data Writes** (all integration tests run against `zu_iso_test_db`).
8. **NO Router Library Migration (`react-router-dom`)** (deferred to architectural refactoring stage).
