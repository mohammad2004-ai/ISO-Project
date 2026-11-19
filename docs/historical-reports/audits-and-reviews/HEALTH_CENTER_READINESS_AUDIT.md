# Health Center Operational Readiness Audit (وحدة المركز الصحي)
**ZU-ISO-System — Phase 1 Pilot Readiness Assessment**  
**Execution Mode: Strictly Read-Only Inspection**

---

## Executive Summary

This document presents a strictly read-only operational readiness assessment of the **Health Center (وحدة المركز الصحي — Code: `HEALTH_CENTER`)** pilot environment within the ZU-ISO-System. The audit focuses on the end-to-end experience of the assigned Health Center Quality Officer, evaluating authentication, unit-scoped access boundaries, evidence upload and follow-up capabilities, and pilot feasibility.

### High-Level Assessment
The Health Center has an active, persisted organizational identity and an active Quality Officer appointment in the PostgreSQL database. The backend strictly enforces unit-level isolation across audits, dashboards, document definitions, and evidence storage. However, the Health Center is **NOT operationally ready for an independent pilot** due to:
1. **Critical Login Blocker:** The Quality Officer (`samer.khaled`, employee number `48920`) cannot log in through the standard login page because the UI and API enforce a 4-digit regex (`^\d{4}$`).
2. **Missing Evidence Mapping UI:** The Quality Officer can upload files to document containers, but cannot link uploaded evidence to any ISO requirement from the UI because the mapping interface is completely unbuilt.
3. **No Health-Specific Standards or Checklists:** Only sample ISO 9001 requirements exist; there are zero healthcare-specific standards (e.g. ISO 15189, ISO 7101), clinical workflows, or patient health data protection protocols.
4. **Shared Generic Interface:** The Quality Officer is presented with the Quality Manager's interface, complete with management buttons that result in HTTP 403 Forbidden errors when clicked.

---

## B1. Authentication and Access

### 1. Identity & Active Appointment Verification
- **Health Center Organizational Unit:**
  - `id`: `66666666-6666-6666-6666-666666666666`
  - `code`: `HEALTH_CENTER`
  - `name_ar`: `وحدة المركز الصحي`
  - `unit_type`: `Center`
  - `parent_unit_id`: `11111111-1111-1111-1111-111111111111` (`PRESIDENCY`)
- **Assigned Quality Officer:**
  - `id`: `d1111111-1111-1111-1111-111111111111`
  - `username`: `samer.khaled`
  - `full_name_ar`: `سامر خالد`
  - `employee_number`: `48920` (5 digits)
  - `is_active`: `true`
  - Role Assignment: `ROLE_QUALITY_OFFICER` scoped to `HEALTH_CENTER` in `user_role_assignments`.
  - Active Appointment: Record `949486a5-3cf8-4a76-8c3b-886d516ba2f2` in `quality_officer_appointments` with `appointment_status = 'Active'` and `reason = 'بسبب اجتهاده'`.

### 2. Authentication Path & Format Mismatch Flaw
- **The Defect:**
  In `LoginPage.tsx#L48-L55` and `AuthController.cs#L39-L46`, both frontend and backend enforce:
  `Regex.IsMatch(employeeNumber, @"^\d{4}$")`
  Because Samer Khaled's employee number is **`48920` (5 digits)**, the standard portal rejects his login immediately with the error message:
  `الرقم الوظيفي يجب أن يتكون من 4 أرقام بالضبط (مثال: 4108)`
- **Workaround Dependency:** To access the system as Samer Khaled, development credentials or dev-login (`POST /api/v1/auth/dev-login`) with `username: "samer.khaled"` and the development secret must be used. In a production pilot, dev-login is disabled (`!_env.IsDevelopment()`), completely locking the Health Center Quality Officer out.

### 3. Unit Scope & Access Enforcement
- **JWT Claim Resolution:** When authenticated, `AuthService.AuthenticateUserAsync` queries `quality_officer_appointments` for active status (`AuthService.cs#L82-L91`), successfully resolving:
  `unit_id = 66666666-6666-6666-6666-666666666666`
  `assignedUnitNameAr = 'وحدة المركز الصحي'`
- **Restriction Against Viewing Other Units:**
  - In `AuditsController.GetAudits`: Queries are forced to `filter.UnitId = assignedUnitId.Value` (`AuditsController.cs#L67`). Explicit attempts to query other units return `HTTP 403 Forbidden` (line 63).
  - In `AuditsController.GetAuditById`: Attempts to fetch an audit outside `HEALTH_CENTER` return `HTTP 403 Forbidden` (line 104).
  - In `EvidenceController.GetAuditEvidence`: Explicitly throws `EvidenceAccessDeniedException` with `FORBIDDEN_UNIT_ACCESS` if `audit.OrganizationalUnitId != assignedUnitId` (`EvidenceService.cs#L417-L420`).
  - In `QualityOfficersController.GetHistory`: Restricts history retrieval strictly to `HEALTH_CENTER` (`QualityOfficersController.cs#L63-L67`).
- **Behavior After Appointment Termination:**
  If the Quality Manager terminates Samer Khaled's appointment (via `POST /api/v1/quality-officers/remove`):
  1. `appointment_status` becomes `Terminated`.
  2. `user_role_assignments` for `ROLE_QUALITY_OFFICER` is removed (`QualityOfficerService.cs#L243-L248`).
  3. Upon next token generation, Samer Khaled has no active appointment; `assignedUnitId` resolves to `null`.
  4. All unit-scoped controller endpoints immediately return `HTTP 403 Forbidden`.

---

## B2. Health Center Dashboard

### 1. View Assigned Audits & Lifecycle Details
- **Audit Listing:** When on the `audits` tab, the Health Center Quality Officer receives only audits scheduled for `وحدة المركز الصحي`.
- **Audit Metadata Displayed:** Audit cycle code (`CYCLE-2025-2026`), ISO Standard (`ISO_9001_2015`), scheduled date range, assigned Lead Auditor name/email, and current lifecycle state.
- **Evidence Workspace Entry:** The action button "الأدلة" (Evidence Workspace) is visible and accessible for each Health Center audit (`QualityManagerAuditList.tsx#L330-L340`).

### 2. Discrepancies Between Role & Dashboard Interface
- **Quality Manager Title & Layout:** The dashboard tab is labeled `لوحة تحكم مدير الجودة` (Quality Manager Dashboard) even when Samer Khaled is logged in.
- **Irrelevant KPI Cards:** The dashboard displays institutional cards: "Active Audits", "Verified Evidence", "Open CARs", and "Urgent Actions". While the backend scopes these metrics to Health Center, the titles and context describe global management rather than a clinical unit compliance overview.
- **Unauthorized Action Buttons Visible:**
  - The "Schedule New Audit" button (`جدولة تدقيق إداري جديد`) is rendered at the top of the audits tab. Clicking it and submitting returns `HTTP 403 Forbidden`.
  - In the Quality Officers tab, "Appoint Officer" (`تكليف مسؤول جودة`) and "Remove Officer" (`إزالة مسؤول الجودة`) buttons are visible. Clicking them and submitting returns `HTTP 403 Forbidden`.
  - In the audit list, transition buttons T-01 ("اعتماد الجاهزية") and T-02 ("بدء جمع الأدلة") are properly hidden (`isQualityManager` guard).

---

## B3. Evidence Submission Workflow

### 1. Document Creation & File Upload Pipeline

```
[Quality Officer: Evidence Workspace]
  │
  ├── 1. Define Document: POST /api/v1/evidence/documents
  │      Payload: { Title: "خطة السلامة والصحة المهنية بالمركز الصحي", Category: "POLICY", UnitId }
  │      Validation: Category in whitelist, Title non-empty, UnitId matches active appointment.
  │
  └── 2. Upload Evidence Version: POST /api/v1/evidence/upload (Multipart FormData)
         Payload: { file, AuditId, EvidenceDocumentId, RevisionReason }
         Security & Invariant Validation:
           ├─ File size <= 15 MB
           ├─ Extension in [.pdf, .docx, .xlsx, .png, .jpg, .jpeg]
           ├─ No double extensions (e.g. .pdf.exe)
           ├─ Magic bytes & ZIP structure validation
           ├─ Audit state must be EvidenceCollection
           ├─ Audit unit must match Quality Officer assigned unit
           ├─ Cumulative audit storage <= 250 MB
           └─ Sha256 duplicate content check against same document
```

### 2. Verification of Security & Storage Controls
- **Supported File Types:** Strictly validated against whitelist (`.pdf`, `.docx`, `.xlsx`, `.png`, `.jpg`, `.jpeg`) in `FileValidator.cs#L23-L26`. Disallowed formats (e.g. `.exe`, `.bat`, `.zip`, `.html`) are rejected with `EXTENSION_NOT_ALLOWED`.
- **Double Extension Attack Protection:** Enforced via `ForbiddenSecondaryExtensions` check on all split tokens (`FileValidator.cs#L85-L102`).
- **Cryptographic Hash Computation:** SHA-256 hash is computed in-memory and stored on `evidence_versions.sha256_hash` (`EvidenceService.cs#L306`).
- **Duplicate Version Rejection:** Uploading an identical byte stream for the same document container throws `EvidenceConflictException` with `DUPLICATE_VERSION_CONTENT` (`EvidenceService.cs#L293-L297`).
- **Cumulative Quota Guard:** Sums physical storage across all versions for the audit. If current usage + file size > 250 MB, throws `EvidenceValidationException` with `AUDIT_CUMULATIVE_SIZE_EXCEEDED` (`EvidenceService.cs#L280-L291`).
- **Lifecycle State Gate:** Uploads are strictly rejected unless `audit.CurrentStatus == "EvidenceCollection"`. Uploading in `Draft`, `Ready`, `Assessment`, or `Closed` returns `HTTP 422 Unprocessable Entity` with `AUDIT_NOT_IN_EVIDENCE_COLLECTION` (`EvidenceService.cs#L230-L236`).
- **Cross-Unit Upload Prevention:** If Samer Khaled attempts to upload against an audit belonging to `FAC_IT`, the backend returns `HTTP 403 Forbidden` (`FORBIDDEN_UNIT_ACCESS`) (`EvidenceService.cs#L241-L245`).

### 3. Missing Requirement Mapping Capability
- **Critical Frontend Gap:** Once an evidence version is uploaded, there is **no UI mechanism** to map that version to an ISO requirement. The backend exposes `POST /api/v1/evidence/mappings` (`EvidenceController.cs#L199-L226`), but the frontend `EvidenceWorkspaceModal.tsx` provides no button, modal, or form to trigger this API.
- **Consequence for Pilot:** The Health Center Quality Officer can upload documents, but they remain unmapped. Because the Lead Auditor evaluates evidence through the requirements matrix (`summary.mappings`), unmapped documents cannot be reviewed or evaluated for sufficiency!

---

## B4. Evidence Follow-up

### 1. Visibility of Sufficiency Evaluations
- **Sufficiency Matrix Tab:** The Quality Officer can switch to the "مصفوفة المتطلبات وتقييم الكفاية" (Requirements Sufficiency Matrix) tab in `EvidenceWorkspaceModal.tsx`.
- **Reviewer Ratings:** When mappings are evaluated by the Lead Auditor, the Quality Officer sees the assigned rating badge:
  - `Sufficient` (مستوفٍ / كافٍ — Green)
  - `PartiallySufficient` (مستوفٍ جزئياً — Amber)
  - `Insufficient` (غير مستوفٍ — Red)
  - `NotEvaluated` (قيد التقييم — Slate)
- **Reviewer Notes & Feedback:** The Quality Officer can read the Lead Auditor's comments and rationale in the table (`EvidenceWorkspaceModal.tsx#L618-L634`).
- **Evaluation Immutability:** The Quality Officer has no "Evaluate" button; evaluation is strictly read-only.

### 2. Re-upload & Revision Progression
- **Uploading New Versions:** If an evidence version is marked `Insufficient`, the Quality Officer can upload version 2 (`v2`) for that document container by clicking "Upload Version" and selecting the document.
- **Tracking Version History:** The document registry displays the latest version number (`v1`, `v2`, etc.) and total revisions.
- **Re-mapping Gap:** After uploading `v2`, because the mapping UI is missing, the Quality Officer cannot re-link `v2` to replace the rejected `v1` mapping without direct API interaction.

---

## B5. Operational Completeness

### 1. Pilot Readiness Evaluation Matrix

| Domain | Capability Required for Health Center Pilot | Status | Operational Impact |
|---|---|---|---|
| **Identity & Login** | Quality Officer logs in via 5-digit employee number (`48920`). | **FAIL / DEFECT** | Cannot log in via standard login page due to 4-digit regex check. |
| **Audit Visibility** | Quality Officer sees only Health Center audits. | **PASS** | Strictly enforced by backend and frontend. |
| **Document Definition** | Quality Officer defines clinic policy and procedure records. | **PASS** | `CreateEvidenceDocumentModal.tsx` works smoothly. |
| **File Upload & Validation** | Quality Officer uploads approved PDFs/scans with SHA-256 checks. | **PASS** | Security, magic bytes, hash, and quota checks work as designed. |
| **Requirement Mapping** | Quality Officer maps uploaded files to ISO clauses. | **FAIL / MISSING** | Zero frontend UI exists to create mappings. |
| **Healthcare Standard** | System provides healthcare quality criteria (e.g. ISO 15189 / ISO 7101). | **FAIL / MISSING** | Only generic ISO 9001 (5 sample requirements) exists in database. |
| **Clinical Privacy (PHI)** | System safeguards patient records / sanitization guidance. | **FAIL / MISSING** | No PHI warning, data classification, or sanitization rules exist. |
| **Field Assessment** | Health Center participates in on-site audit review. | **BLOCKED** | Transition T-03 (`EvidenceCollection → Assessment`) is disabled (409). |
| **Corrective Actions** | Health Center receives findings and submits CAP responses. | **FAIL / MISSING** | No findings or CAP workflow exists in the system. |

---

## Conclusion & Readiness Verdict

The Health Center pilot environment possesses a properly scoped data model and robust, secure file validation. However, **it is NOT operationally ready to conduct a live pilot audit**.

### Primary Blockers:
1. **Login Failure:** Samer Khaled cannot log in with employee number `48920`.
2. **Missing Mapping Workflow:** Uploaded evidence cannot be tied to ISO requirements in the UI.
3. **No Clinical Context:** There are no healthcare standards, checklists, or clinical data handling instructions.
4. **Audit Freezes at EvidenceCollection:** The audit cannot advance to assessment or closure.

**Health Center Pilot Readiness:** **NOT READY (REQUIRES STAGE 1 REPAIR & MAPPING WORKFLOW IMPLEMENTATION)**

