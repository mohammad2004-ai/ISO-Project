# Cross-Role End-to-End Workflow Audit
**ZU-ISO-System — Phase 1 Pilot Readiness Assessment**  
**Execution Mode: Strictly Read-Only Trace & Inspection**

---

## Executive Summary

This document presents an exhaustive, strictly read-only trace of the 11-step cross-role audit scenario mandated by the Phase 1 Pilot Readiness Audit. The trace follows the lifecycle from initial audit scheduling through evidence collection, evaluation, and institutional monitoring, evaluating the interaction between three key actors:
- **Quality Manager:** `qm.dev` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa`)
- **Health Center Quality Officer:** `samer.khaled` (`d1111111-1111-1111-1111-111111111111`)
- **Lead Auditor:** `auditor.lead` (`bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb`)

---

## Cross-Role Workflow Summary Matrix

| Step | Scenario Step Description | Operational Status | Primary Bottleneck / Finding |
|---|---|---|---|
| **1** | Quality Manager logs in | **PARTIAL (Dev Only)** | Employee number `41082` (5 digits) fails 4-digit regex check. Must use `dev-login`. |
| **2** | Quality Manager creates/schedules audit | **OPERATIONAL** | Works smoothly via `ScheduleAuditModal.tsx` and `POST /api/v1/audits`. |
| **3** | Quality Manager assigns Lead Auditor | **OPERATIONAL** | Handled during creation or via T-01 promotion precondition. |
| **4** | Move audit Draft → Ready (T-01) | **OPERATIONAL** | Works via `PromoteAuditModal.tsx` with idempotency and Lead Auditor check. |
| **5** | Initiate T-02 (Ready → EvidenceCollection) | **OPERATIONAL** | Works via `StartEvidenceCollectionModal.tsx` with DEC-01 notice and locking. |
| **6** | Health Center Quality Officer logs in | **PARTIAL (Dev Only)** | Employee number `48920` (5 digits) fails 4-digit regex check. Must use `dev-login`. |
| **7** | Quality Officer accesses assigned audit | **OPERATIONAL** | Scoped strictly to `HEALTH_CENTER` in `QualityManagerAuditList.tsx`. |
| **8** | Quality Officer submits evidence | **PARTIAL** | Can define document and upload file version, but **CANNOT map to ISO requirements**. |
| **9** | Lead Auditor evaluates sufficiency | **PARTIAL** | Backend/UI evaluate works, but unmapped evidence cannot appear in evaluation matrix. |
| **10** | Quality Manager monitors progress | **OPERATIONAL** | Full read-only visibility into documents, versions, hashes, and ratings. |
| **11** | System records transitions & actions | **OPERATIONAL** | PostgreSQL `workflow_transitions` and `evidence_versions` record append-only logs. |

---

## Detailed Step-by-Step Scenario Trace

### Step 1: Quality Manager Logs In

- **Frontend Component / Page:** [`LoginPage.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/auth/LoginPage.tsx)
- **Backend API Endpoint:** `POST /api/v1/auth/login` (or fallback `POST /api/v1/auth/dev-login`)
- **Service & Authorization Logic:**
  - `LoginPage.tsx` validates employee number input with `/^\d{4}$/` ([`LoginPage.tsx#L48`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/auth/LoginPage.tsx#L48)).
  - `AuthController.Login` validates `Regex.IsMatch(request.EmployeeNumber, @"^\d{4}$")` ([`AuthController.cs#L39`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuthController.cs#L39)).
  - **Defect:** `qm.dev` has employee number `41082` (5 digits). Standard login fails.
  - Development Login: `POST /api/v1/auth/dev-login` with `{"username": "qm.dev"}` and `X-Dev-Secret`. `AuthService.AuthenticateDevUserAsync` issues JWT with `ROLE_QUALITY_MANAGER`.
- **Database Entities / Tables:** `users`, `user_role_assignments`
- **Test Coverage:** `QualityOfficerTests.cs`, `TestAuthHelper.cs`
- **Status:** **PARTIAL** (Operational via dev-login; Blocked via standard employee portal).

---

### Step 2: Quality Manager Creates or Schedules an Audit

- **Frontend Component / Page:** [`ScheduleAuditModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/modals/ScheduleAuditModal.tsx)
- **Backend API Endpoint:** `POST /api/v1/audits`
- **Service & Authorization Logic:**
  - Protected by `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` ([`AuditsController.cs#L111`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L111)).
  - `AuditService.CreateAuditAsync`: Validates unit existence, active ISO standard, active cycle, and non-inverted dates (`startDate <= endDate`).
  - Generates immutable append-only initialization transition record `None → Draft` (or `None → Ready`).
- **Database Entities / Tables:** `audits`, `workflow_transitions`, `organizational_units`, `iso_standards`, `audit_cycles`
- **Test Coverage:** `AuditSchedulingTests.cs`
- **Status:** **OPERATIONAL**.

---

### Step 3: Quality Manager Assigns a Lead Auditor

- **Frontend Component / Page:** `ScheduleAuditModal.tsx` dropdown ([`ScheduleAuditModal.tsx#L190-L215`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/modals/ScheduleAuditModal.tsx#L190-L215))
- **Backend API Endpoint:** `POST /api/v1/audits` (as `LeadAuditorUserId`)
- **Service & Authorization Logic:**
  - `AuditService.CreateAuditAsync` line 134 validates:
    `leadAuditor = await _db.Users.FindAsync(request.LeadAuditorUserId.Value);`
    `if (leadAuditor == null || !leadAuditor.IsActive) throw new ArgumentException(...)`
  - Sets `audits.lead_auditor_user_id = leadAuditor.Id`.
  - If assigned at creation, audit starts directly in `Ready`. If omitted, audit starts in `Draft`.
- **Database Entities / Tables:** `audits.lead_auditor_user_id` foreign key referencing `users.id`
- **Test Coverage:** `AuditSchedulingTests.cs`, `AuditTransitionTests.cs`
- **Status:** **OPERATIONAL**.

---

### Step 4: Quality Manager Moves Audit from Draft to Ready (T-01)

- **Frontend Component / Page:** [`PromoteAuditModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/modals/PromoteAuditModal.tsx)
- **Backend API Endpoint:** `POST /api/v1/audits/{id}/transitions`
- **Service & Authorization Logic:**
  - Payload: `{ toStatus: "Ready", reason: "...", idempotencyKey: "T01_..." }`
  - Enforces `ROLE_QUALITY_MANAGER` only.
  - Precondition Guard: Requires `audit.LeadAuditorUserId IS NOT NULL` and `leadAuditor.IsActive == true` ([`AuditService.cs#L674-L687`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L674-L687)).
  - Precondition Guard: Enforces `startDate <= endDate`.
  - Row locking: `SELECT ... FROM audits WHERE id = @id FOR UPDATE`.
  - Canonical SHA-256 fingerprinting. Updates `audits.current_status = 'Ready'`.
- **Database Entities / Tables:** `audits`, `workflow_transitions`
- **Test Coverage:** `AuditTransitionTests.cs` (12 unit tests in frontend, multiple backend Fact tests)
- **Status:** **OPERATIONAL**.

---

### Step 5: Quality Manager Initiates T-02 (`Ready → EvidenceCollection`)

- **Frontend Component / Page:** [`StartEvidenceCollectionModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/modals/StartEvidenceCollectionModal.tsx)
- **Backend API Endpoint:** `POST /api/v1/audits/{id}/transitions`
- **Service & Authorization Logic:**
  - Payload: `{ toStatus: "EvidenceCollection", reason: "...", idempotencyKey: "T02_..." }`
  - Enforces `ROLE_QUALITY_MANAGER` exclusively under project design decision DEC-01.
  - Header/body key normalization per TECH-DEC-09: trims whitespace, rejects conflicting values with 400, falls back to header if body is empty.
  - Precondition Guard: Verifies active Lead Auditor and valid schedule dates ([`AuditService.cs#L710-L733`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L710-L733)).
  - Pessimistic row locking on `audits`. Inserts transition log with `canonical_payload` and `request_fingerprint`.
  - Unlocks evidence upload capability for Quality Officer.
- **Database Entities / Tables:** `audits`, `workflow_transitions`
- **Test Coverage:** `AuditTransitionTests.cs` (15 dedicated T-02 tests, all passing)
- **Status:** **OPERATIONAL**.

---

### Step 6: Health Center Quality Officer Logs In

- **Frontend Component / Page:** `LoginPage.tsx`
- **Backend API Endpoint:** `POST /api/v1/auth/login` (or fallback `POST /api/v1/auth/dev-login`)
- **Service & Authorization Logic:**
  - Samer Khaled's employee number `48920` fails the 4-digit regex check.
  - Via `dev-login`: `{"username": "samer.khaled"}`.
  - `AuthService.AuthenticateDevUserAsync` queries `quality_officer_appointments` for active status.
  - Resolves `assignedUnitId = 66666666-6666-6666-6666-666666666666` (`HEALTH_CENTER`).
  - Issues JWT with claims: `role = ROLE_QUALITY_OFFICER`, `unit_id = 66666666-...`.
- **Database Entities / Tables:** `users`, `user_role_assignments`, `quality_officer_appointments`
- **Test Coverage:** `QualityOfficerTests.cs`, `TestAuthHelper.cs`
- **Status:** **PARTIAL** (Operational via dev-login; Blocked via standard employee portal).

---

### Step 7: Quality Officer Accesses the Assigned Audit

- **Frontend Component / Page:** `QualityManagerAuditList.tsx` (rendered within `App.tsx` on `audits` tab)
- **Backend API Endpoint:** `GET /api/v1/audits`
- **Service & Authorization Logic:**
  - `AuditsController.GetAudits` checks caller role: `isQualityOfficer && !isQualityManager && !isLeadAuditor` ([`AuditsController.cs#L52`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L52)).
  - Strictly constrains query filter: `filter.UnitId = assignedUnitId.Value` (Health Center).
  - Returns only Health Center audits.
  - Quality Officer clicks "الأدلة" (Evidence) button to open `EvidenceWorkspaceModal.tsx`.
- **Database Entities / Tables:** `audits`, `organizational_units`, `iso_standards`
- **Test Coverage:** `DashboardAndFilteringTests.cs`, `EvidenceWorkspaceModal.test.tsx`
- **Status:** **OPERATIONAL**.

---

### Step 8: Quality Officer Submits Evidence

- **Frontend Component / Page:**
  - [`CreateEvidenceDocumentModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/CreateEvidenceDocumentModal.tsx)
  - [`UploadEvidenceModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/UploadEvidenceModal.tsx)
- **Backend API Endpoints:**
  - `POST /api/v1/evidence/documents` (Define Document)
  - `POST /api/v1/evidence/upload` (Upload File Version)
  - `POST /api/v1/evidence/mappings` (Map to ISO Requirement)
- **Service & Authorization Logic:**
  1. **Define Document:** Quality Officer defines container (e.g. "دليل مكافحة العدوى والنفايات الطبية"). `EvidenceService.CreateDocumentAsync` verifies caller unit matches document unit. **(SUCCESS)**
  2. **Upload File Version:** Quality Officer uploads PDF file (e.g. 2.4 MB). `EvidenceService.UploadVersionAsync`:
     - Validates extension, magic bytes, and double extensions.
     - Enforces audit status is `EvidenceCollection`.
     - Validates unit match (`audit.OrganizationalUnitId == assignedUnitId`).
     - Enforces cumulative budget (< 250 MB).
     - Computes SHA-256 hash. Saves to `storage/evidence/`. **(SUCCESS)**
  3. **Map to ISO Requirement:** **BLOCKED / UNAVAILABLE IN UI.**
     - The backend provides `POST /api/v1/evidence/mappings` ([`EvidenceController.cs#L199`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L199)).
     - However, the frontend has **zero UI buttons or modals** to create a mapping.
     - As a result, the uploaded version remains unmapped and cannot appear in the evaluation matrix.
- **Database Entities / Tables:** `evidence_documents`, `evidence_versions`, `evidence_requirement_mappings`
- **Test Coverage:** `EvidenceManagementTests.cs`, `EvidenceHardeningAndConcurrencyTests.cs`
- **Status:** **PARTIAL** (Upload succeeds; Requirement Mapping blocked by missing UI).

---

### Step 9: Lead Auditor Reviews and Evaluates Evidence Sufficiency

- **Frontend Component / Page:**
  - `EvidenceWorkspaceModal.tsx` ("Requirements Sufficiency Matrix" sub-tab)
  - [`EvaluateSufficiencyModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvaluateSufficiencyModal.tsx)
- **Backend API Endpoint:** `PUT /api/v1/evidence/mappings/{mappingId}/evaluation`
- **Service & Authorization Logic:**
  - Lead Auditor logs in (`auditor.lead`).
  - Opens Evidence Workspace for the Health Center audit.
  - If a mapping exists (created via backend or seed), the action column displays the "تقييم الكفاية" (Evaluate) button ([`EvidenceWorkspaceModal.tsx#L650`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvidenceWorkspaceModal.tsx#L650)).
  - Submits rating: `Sufficient`, `PartiallySufficient`, or `Insufficient` + `auditorComments`.
  - `EvidenceService.EvaluateSufficiencyAsync`:
    - Enforces `isLeadAuditor == true` (Quality Manager rejected with 403).
    - Invariant: Verifies `mapping.Audit.LeadAuditorUserId == callerUserId` ([`EvidenceService.cs#L633`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L633)).
    - Updates `sufficiency_status`, `reviewed_by_user_id`, `reviewed_at_utc`, `auditor_comments`.
- **Database Entities / Tables:** `evidence_requirement_mappings`
- **Test Coverage:** `EvidenceManagementTests.cs`, `EvidenceWorkspaceModal.test.tsx`
- **Status:** **PARTIAL** (Evaluation engine is 100% operational, but blocked in live practice when Step 8 cannot produce mappings via UI).

---

### Step 10: Quality Manager Monitors Progress

- **Frontend Component / Page:**
  - `QualityManagerAuditList.tsx`
  - `EvidenceWorkspaceModal.tsx`
  - `QualityManagerAuditDetails.tsx`
- **Backend API Endpoint:** `GET /api/v1/evidence/audits/{auditId}`
- **Service & Authorization Logic:**
  - Quality Manager opens workspace.
  - Inspects total files, cumulative storage bar, and sufficiency breakdown cards (Sufficient, Partial, Insufficient, Pending).
  - Inspects document version registry and downloads files.
  - Inspects Requirements Sufficiency Matrix. Action column shows "للمدقق فقط" (Auditor Only) badge. Quality Manager cannot alter ratings.
- **Database Entities / Tables:** `audits`, `evidence_documents`, `evidence_versions`, `evidence_requirement_mappings`
- **Test Coverage:** `EvidenceWorkspaceModal.test.tsx`
- **Status:** **OPERATIONAL**.

---

### Step 11: System Records All Authorized Actions and Transitions

- **Frontend Component / Page:** [`QualityManagerAuditTimeline.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditTimeline.tsx)
- **Backend API Endpoint:** `GET /api/v1/audits/{id}` (returns `transitions` collection)
- **Service & Authorization Logic:**
  - Every lifecycle transition (`None → Draft`, `Draft → Ready`, `Ready → EvidenceCollection`) is stored as an immutable append-only record in `workflow_transitions`.
  - Records include: `from_status`, `to_status`, `triggered_by_user_id`, `transitioned_at_utc`, `reason`, `idempotency_key`, and `metadata` (containing canonical payload and request fingerprint).
  - Every uploaded file is recorded in `evidence_versions` with SHA-256 hash, size, and creator ID.
  - Zero synthetic records are fabricated. Timeline accurately reflects PostgreSQL state.
- **Database Entities / Tables:** `workflow_transitions`, `evidence_versions`
- **Test Coverage:** `AuditTransitionTests.cs`, `EvidenceManagementTests.cs`
- **Status:** **OPERATIONAL**.

---

## Conclusion & Scenario Assessment

The end-to-end workflow operates with high technical integrity through steps 2, 3, 4, 5, 7, 10, and 11. However, **two functional breakpoints prevent smooth execution**:
1. **Breakpoint 1 (Step 1 & Step 6):** Standard login fails for both Quality Manager and Quality Officer due to the 4-digit employee number validation bug.
2. **Breakpoint 2 (Step 8 & Step 9):** Step 8 can upload files but cannot create requirement mappings in the UI. Step 9 cannot evaluate unmapped evidence.
3. **Hard Boundary (Post-Step 11):** The audit cannot progress to T-03 (`Assessment`) because T-03 through T-10 remain hard-disabled.
