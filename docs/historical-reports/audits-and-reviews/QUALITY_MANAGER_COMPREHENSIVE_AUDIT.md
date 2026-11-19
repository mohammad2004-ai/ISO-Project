# QUALITY MANAGER — COMPREHENSIVE READ-ONLY AUDIT
**Project:** Zarqa University ISO Quality Management System (`ZU-ISO-System`)  
**Target Release:** V1 — University-Level Quality Management  
**Current Baseline:** Stage 1A (Backend Audit Authorization Hardening) & Stage 1B (Authentication Compatibility) Accepted  
**Audit Scope:** Quality Manager (`ROLE_QUALITY_MANAGER`) Experience Exclusively  
**Mode:** Strictly Read-Only (Zero Code/Database Modifications)  
**Date of Audit:** October 31, 2026  

---

## 1. Executive Summary

This comprehensive audit evaluates the end-to-end readiness of the **Quality Manager (QM)** role within the Zarqa University ISO Quality Management System for its **V1 University-Level Quality Management** release.

In accordance with institutional directives, the V1 foundation focuses strictly on establishing university-wide Quality Management capabilities under the authority of the Deanship of Academic Development and Quality Assurance. Field auditor and unit-level officer workspaces (Lead Auditor and Quality Officer) are secondary, and organizational-unit pilot rollouts (starting with the University Health Center) follow the university-level baseline.

### Key Audit Findings
1. **Core Governance & Identity (Complete):** Authentication, role derivation, and authorization boundaries for `ROLE_QUALITY_MANAGER` are solid. The Quality Manager possesses institutional-wide scope without organizational-unit constraints.
2. **Audit Scheduling & Inception Lifecycle (Complete for T-01 & T-02):** The Quality Manager can successfully schedule audits with cryptographic idempotency keys, assign Lead Auditors, promote audits from `Draft` to `Ready` (Transition T-01), and initiate `EvidenceCollection` (Transition T-02).
3. **Quality Officer Governance (Complete with Minor Static Limitation):** Appointment, replacement with task handover, independent removal, and appointment historical lineage are fully operational, protected by PostgreSQL row-level exclusive locks (`FOR UPDATE`) and atomic transaction rollback.
4. **Audit Execution & Closure Workflow (Blocked / Partial):** Transitions T-03 through T-10 (`Assessment`, `QualityReview`, `CapPlanRequired`, `ReadyForClosure`, `Closed`) are intentionally disabled in the backend with `TRANSITION_DISABLED` status. The system cannot progress an audit beyond `EvidenceCollection`.
5. **Findings & Corrective Action Plans (CAR) Subsystem (Missing):** No user interface, service layer, or workflow exists for recording findings, issuing Corrective Action Requests (CARs), or monitoring CAP plans.
6. **Evidence Management (Partial):** The backend evidence pipeline (multi-type structural validation, cryptographic SHA-256 hashing, 250 MB cumulative quota tracking, physical storage streaming) is robust. The frontend `EvidenceWorkspaceModal` allows document definition, version browsing, and secure download. However, **the UI to create an Evidence-to-ISO-Requirement mapping is completely missing**, and **the UI version upload button is inadvertently hidden from the Quality Manager**.
7. **Standards Catalog (Blocked / Partial):** ISO 9001:2015 contains 5 clauses and 5 requirements. ISO 21001:2025 has zero clauses and zero requirements in the database seed (`GOV-DEC-ISO-21001`). There is no UI for browsing or managing the standards catalog.
8. **Institutional Compliance Reporting (Missing):** No export engine (PDF, Excel, or formatted summary) exists for audit summaries or executive quality compliance briefs.
9. **Infrastructure Security Blocker (`INFRA-SEC-01`):** The operational PostgreSQL database user `zu_iso_user` holds `SUPERUSER` privileges, creating an uncontained risk that must be remediated by database administration prior to production cutover.

---

## 2. Methodology & Evidence Baseline

The audit was conducted strictly via source code inspection, API contract analysis, database schema examination, and existing integration test verification:
- **Backend Inspection:** `backend/ZU.IsoSystem.Api/` (Controllers, Services, DTOs, Entities, Storage, Validation).
- **Frontend Inspection:** `frontend/src/` (`App.tsx`, `components/audits/`, `components/evidence/`, `components/modals/`, `services/api.ts`).
- **Database Baseline:** Schema definitions and seed scripts in `scripts/init_schema_and_seed.sql` and EF Core migrations.
- **Verification Suites:** 25/25 passing backend integration tests in `ApiIntegrationTests.cs`, 46/46 passing frontend Vitest component tests, and clean TypeScript compilation (`tsc -b && vite build`).
- **Operational Database Isolation:** No connections, queries, or modifications were made to `zu_iso_db`.

---

## 3. Detailed Audit by Operational Area

```mermaid
flowchart TD
    subgraph Quality Manager V1 Experience
        A[QM Dashboard] -->|Drilldown| B[Audit Management]
        B -->|Schedule / T-01 / T-02| B1[Inception Lifecycle: Complete]
        B -.->|T-03 to T-10| B2[Execution & Closure: Disabled]
        A -->|Navigation| C[Quality Officers]
        C -->|Appoint / Handover / Remove| C1[Officer Lineage: Complete]
        A -->|Navigation| D[Organizational Units]
        D -->|View 6 Starter Units| D1[Static Grid: Partial]
        B -->|Workspace Modal| E[Evidence Management]
        E -->|Upload & Map UI| E1[Mapping UI Missing: Partial]
        A -.->|Reports Tab Missing| G[Reports & CARs: Missing]
        A -.->|Standards UI Missing| F[Standards Catalog: Blocked/Partial]
    end
```

### Area A: Quality Manager Dashboard
- **Layout & Usability:** Clean, responsive, bidirectional (Arabic RTL / English LTR) layout featuring 4 top-level KPI summary cards, an 8-stage audit lifecycle distribution bar with interactive click-to-filter drill-down, and a split view showing recent audits and urgent action items.
- **Data Source:** Backend API endpoint `GET /api/v1/dashboard/metrics` implemented in `DashboardController.cs` and served by `DashboardService.cs`.
- **Institution-Wide Scope:** For users holding `ROLE_QUALITY_MANAGER`, `DashboardController.cs#L48` executes `_dashboardService.GetMetricsAsync(null)`, correctly aggregating university-wide data without organizational-unit filtering.
- **Metric Calculations & Limitations:**
  - `activeAudits`: Calculated dynamically via `_db.Audits.CountAsync(a => a.CurrentStatus != "Closed" && a.CurrentStatus != "Draft")`.
  - `completedAudits`: Calculated dynamically via `_db.Audits.CountAsync(a => a.CurrentStatus == "Closed")`.
  - `verifiedEvidence`: Calculated dynamically via `_db.EvidenceVersions.CountAsync(v => v.TechnicalValidationStatus == "Passed")`.
  - `openCars`: Queries `_db.AuditFindings.CountAsync(f => f.Status == "Open")`. Returns `0` because the findings subsystem is not yet populated.
  - `urgentActions`: Queries audits in `QualityReview` or `ReadyForClosure` plus overdue findings. Returns `0` because transitions beyond `EvidenceCollection` are disabled.
  - `CompletionPercentage`: In `DashboardService.cs#L105`, `CompletionPercentage` is hardcoded to `100.0` if `CurrentStatus == "Closed"` and `0.0` otherwise. This is an intentional governance freeze (`GOV-DEC-PROGRESS-FORMULA`) pending institutional agreement on interim progress weights.
  - `EvidenceCount` & `OpenFindingsCount`: In `RecentAuditSummaryDto` (`DashboardService.cs#L102-L103`), both counts are hardcoded to `0` rather than executing join subqueries.
- **Loading, Empty & Error States:** `App.tsx#L756-L950` provides clear dash placeholders (`—`) during load, empty state illustrations with guidance messages when no urgent actions are pending, and alert banners upon API failures.
- **Area Evaluation:** `PARTIAL`

---

### Area B: Audit Management
- **Audit List & Multi-Criteria Filtering:** Implemented in `QualityManagerAuditList.tsx` (388 lines). Features server-side querying across `unitId`, `standardId`, and `status`. Includes active filter pills, reset button, and visual indicators.
- **Audit Scheduling:**
  - Frontend: `ScheduleAuditModal.tsx` provides form inputs for Organizational Unit, Standard, Audit Cycle, Start Date, End Date, Lead Auditor selection, and Scope description.
  - Backend: `AuditsController.cs#L45-L68` (`[HttpPost]`) and `AuditService.cs#L112-L245`.
  - Invariants: Start date cannot be in the past; end date cannot precede start date; Lead Auditor must be active; target unit must be active.
  - Idempotency Protection: Client generates deterministic key `AUDIT_{unitId}_{standardId}_{start}_{end}`; backend computes canonical SHA-256 fingerprint; duplicates replay previous result cleanly without duplicating records.
- **Audit Details & Transition History:**
  - Drawer `QualityManagerAuditDetails.tsx` presents comprehensive audit metadata, cycle code, unit code, assigned lead auditor with mailto link, schedule dates, and closed-audit compliance certifications.
  - Drawer `QualityManagerAuditTimeline.tsx` retrieves and renders append-only transition logs from `WorkflowTransition` records, including transition timestamp, actor identity, reason, and idempotency fingerprint.
- **Lifecycle Transitions (The Boundary):**
  - **T-01 (`Draft` -> `Ready`):** Fully functional. Triggered via `PromoteAuditModal.tsx`. Backend validates active Lead Auditor assignment and schedule invariant before persisting transition.
  - **T-02 (`Ready` -> `EvidenceCollection`):** Fully functional. Triggered via `StartEvidenceCollectionModal.tsx`. Backend validates Lead Auditor assignment and transitions status.
  - **T-03 through T-10 (`Assessment`, `QualityReview`, `CapPlanRequired`, `ReadyForClosure`, `Closed`):** **Strictly disabled** in `AuditService.cs#L750-L835`. Any attempt to trigger these transitions returns HTTP 409 Conflict (`TRANSITION_DISABLED_UNRESOLVED_GOVERNANCE` / `TRANSITION_BLOCKED_PENDING_MODULE`). The UI correctly hides promotion buttons for audits in `EvidenceCollection` and beyond.
- **Audit Cycles:** Managed via `AuditCyclesController.cs` (`[HttpGet]`). Only read operations exist; no UI exists to create or update annual audit cycles.
- **Area Evaluation:** `PARTIAL`

---

### Area C: Quality Officer Management
- **Overview & Unit Association:** `App.tsx#L1040-L1165` renders an officer grid across all active units, displaying current officer full name, email, appointment status (`Active` vs `Unassigned`), appointment reason, and effective start date.
- **Backend Permissions:** `QualityOfficersController.cs` enforces `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` on `candidates`, `appoint`, and `remove`. Quality Officers and Lead Auditors can only view.
- **Initial Appointment & Replacement:**
  - Wizard workflow in `App.tsx#L1400-L1650`. Allows selecting candidate users from `GET /api/v1/quality-officers/candidates`.
  - When replacing an officer, the current active record is set to `Superceded`, and `effective_to_utc` is stamped.
  - Role Assignment: `UserRoleAssignment` for `ROLE_QUALITY_OFFICER` scoped to the unit is created atomically.
- **Task Handover Disposition:**
  - When replacing an active officer, the UI displays a task disposition matrix (`Reassign`, `Archive`, `Complete`).
  - **Limitation:** In `App.tsx#L370-L388`, task items default to a hardcoded array `DEFAULT_ACTIVE_HANDOVER_TASKS` (`TSK-01`, `TSK-02`, `TSK-03`) rather than querying real pending database items for the unit. The resulting array is serialized into JSON and stored in `task_handover_summary`.
- **Termination / Removal:**
  - Modal: `RemoveOfficerModal.tsx`. Requires a mandatory justification reason (minimum 5 characters).
  - Concurrency & Atomicity: `QualityOfficerService.cs#L260-L310` acquires a PostgreSQL row-level exclusive lock (`SELECT id ... FOR UPDATE`), marks status `Terminated`, records `termination_reason`, and deletes the scoped `ROLE_QUALITY_OFFICER` assignment within an atomic database transaction.
- **Appointment Lineage History:** Drawer in `App.tsx#L1660-L1740` displays complete chronological history retrieved from `GET /api/v1/quality-officers/history/{unitId}`.
- **Area Evaluation:** `COMPLETE` (Core governance functionality fully working; task handover uses template data).

---

### Area D: Organizational Units
- **Current Dataset:** 6 starter units seeded in `scripts/init_schema_and_seed.sql`:
  1. `PRESIDENCY` (Presidency, Root)
  2. `DEAN_QUALITY` (Deanship, Child of Presidency)
  3. `FAC_IT` (Faculty, Child of Presidency)
  4. `FAC_NURSING` (Faculty, Child of Presidency)
  5. `FAC_PHARMACY` (Faculty, Child of Presidency)
  6. `HEALTH_CENTER` (Center, Child of Presidency)
- **Hierarchy Representation:**
  - Backend: `OrganizationController.cs` supports `GET /api/v1/organization/units`, `GET /api/v1/organization/units/{id}`, and `GET /api/v1/organization/units/{id}/sub-units`.
  - Frontend: `UnitsTab` in `App.tsx#L1165-L1250` renders a flat tabular list showing unit code, Arabic name, English name, type badge, and assigned quality officer.
  - **Limitations:** No visual tree/hierarchy explorer; no CRUD operations (create, update, deactivate units); UI title ("Approved Organizational Units") does not clarify that the 6 units represent only a development starter subset rather than the full university structure.
- **Area Evaluation:** `PARTIAL`

---

### Area E: Evidence Management
- **Evidence Workspace Overview:** `EvidenceWorkspaceModal.tsx` provides a tabbed interface (`documents` and `mappings`), summary KPI cards (total documents, versions, mapped requirements, cumulative storage progress bar against 250 MB quota).
- **Backend Infrastructure (High Maturity):**
  - Multi-part upload at `POST /api/v1/evidence/upload`.
  - Multi-layer validation in `FileValidator.cs`: 15 MB file size limit, MIME-type verification, magic-byte inspection, OpenXML / PDF structural parsing (preventing zip bombs, macros, embedded executables).
  - Cryptographic integrity: SHA-256 hash computed and verified; duplicate file content detected; physical file saved to disk (`storage/evidence/{unit}/{year}/{version}.bin`).
  - Storage Quota: Cumulative audit limit (250 MB) strictly enforced in `EvidenceService.cs#L285`.
  - Download: Secure physical streaming at `GET /api/v1/evidence/versions/{versionId}/download`.
- **Quality Manager Operations & Mismatches:**
  - Document Definition: QM can define new evidence documents via `CreateEvidenceDocumentModal.tsx`.
  - File Download: QM can inspect and download uploaded version files.
  - **Upload Mismatch:** Backend `EvidenceController.cs#L88` explicitly authorizes Quality Managers to upload (`if (!caller.IsQualityManager && !caller.IsQualityOfficer) return 403;`). However, frontend `EvidenceWorkspaceModal.tsx#L182` gates the upload button with `isAssignedQualityOfficer && (...)`, hiding it from the Quality Manager.
  - **Missing Requirement Mapping UI:** The backend supports mapping evidence versions to ISO requirements via `POST /api/v1/evidence/mappings`, and `frontend/src/services/api.ts` exports `mapEvidenceRequirement()`. However, **no button or modal exists in `EvidenceWorkspaceModal.tsx` to initiate a requirement mapping**. The mappings tab is strictly display-only.
  - **Sufficiency Evaluation (Correctly Restricted):** Lead Auditor exclusively owns sufficiency evaluations (`PUT /api/v1/evidence/mappings/{id}/evaluation`). The UI explicitly disables this action for Quality Managers and displays an explanatory badge.
  - **Deletion / Purging:** No endpoints or UI exist to delete or archive evidence documents or versions.
- **Area Evaluation:** `PARTIAL`

---

### Area F: ISO Standards & Requirements
- **Catalog State:**
  - `ISO_9001_2015`: Fully seeded in PostgreSQL with 5 core clauses (4.1, 5.2, 7.5, 8.5, 9.2) and 5 mandatory requirements.
  - `ISO_21001_2025`: Entity exists in database schema and test fixtures, but contains **0 clauses and 0 requirements** in the operational seed (`GOV-DEC-ISO-21001`).
- **Management Capabilities:**
  - Backend: `StandardsController.cs` provides `GET /api/v1/standards` and `GET /api/v1/standards/{id}`. No create, update, or import endpoints exist.
  - Frontend: No dedicated standards browsing tab or catalog viewer exists. Standards are only consumed as dropdown options in the Audit Scheduling modal and Audit List filter.
- **Area Evaluation:** `BLOCKED` for ISO 21001 / `PARTIAL` for ISO 9001.

---

### Area G: Reports, Monitoring & Follow-up
- **Audit Findings Subsystem:**
  - Database entity `AuditFinding` exists in EF Core model (`IsoDbContext.cs`).
  - No controller, service, or API endpoint exists to query, create, or modify findings.
  - Dashboard queries `_db.AuditFindings.CountAsync()` which permanently returns 0.
- **Corrective Action Requests (CAR):**
  - No CAR workflow, tracking table, or user interface exists.
- **Reporting Engine:**
  - No reporting controllers or export endpoints exist.
  - No PDF or Excel generation engine is implemented.
  - The Quality Manager has no mechanism to export formal audit reports, institutional compliance summaries, or executive briefing packs.
- **Area Evaluation:** `MISSING`

---

### Area H: Navigation, UX & Accessibility
- **Navigation Architecture:** Tab-based top-level navigation (`dashboard`, `audits`, `officers`, `units`). Header includes Zarqa University branding, active user identity badge, RTL/LTR language switcher, and logout trigger.
- **Localization (Bilingual RTL/LTR):** High-fidelity bilingual support. Switches between Arabic (default) and English cleanly, applying appropriate typography, icon orientation, and layout mirroring.
- **Feedback & State Handling:**
  - Form validation: Required fields, date ordering, and minimum lengths validated locally before submission.
  - Modals and drawers: Proper focus trapping, ESC key dismiss, backdrop blur, and scroll locking.
  - Error rendering: User-friendly Arabic error translations with technical English fallbacks.
- **Unreachable UI Actions:** Zero 403 Forbidden errors encountered during regular Quality Manager navigation. Controls requiring other roles (e.g., sufficiency evaluation) are properly disabled or badged.
- **Area Evaluation:** `COMPLETE` for V1 Shell / `PARTIAL` for End-to-End Workflows.

---

### Area I: Security & Authorization
- **Role Enforcement:** All controllers enforce `[Authorize]`. Sensitive operations (`appoint`, `remove`, `create audit`, `transition`) enforce `ROLE_QUALITY_MANAGER` or explicit role checks.
- **Cross-Tenant / Institutional Scope:** Quality Manager API calls correctly pass `null` for `unitId`, granting intended university-wide visibility.
- **Authentication Integration (Stage 1B Baseline):**
  - JWT tokens signed with HMAC-SHA256, 8-hour expiration.
  - Login endpoint validates employee numbers (`^\d{4,6}$`) after whitespace normalization.
  - Inactive users are rejected at login and blocked during sensitive operations.
- **Infrastructure Security Blocker (`INFRA-SEC-01`):**
  - `appsettings.json` connects to PostgreSQL as `zu_iso_user`.
  - In `scripts/init_schema_and_seed.sql`, `zu_iso_user` was created with `SUPERUSER` privileges.
  - This violates the Principle of Least Privilege and creates an uncontained privilege escalation risk.
  - Must be remediated by DBA prior to production launch (revoking SUPERUSER and granting schema-level DDL/DML only).
- **Area Evaluation:** `COMPLETE` (Application Layer) / `BLOCKED` (`INFRA-SEC-01` Infrastructure Layer).

---

## 4. Full Feature Inventory & Status Matrix

| ID | Operational Area | Feature Description | Frontend Component | Backend API / Service | DB Entity | Status | Evidence / Notes |
|:---|:---|:---|:---|:---|:---|:---|:---|
| **F-QM-01** | Dashboard | Institutional KPI Metric Cards | `App.tsx#L745-L815` | `GET /api/v1/dashboard/metrics` | `Audits`, `EvidenceVersions` | **COMPLETE** | Live counts from PostgreSQL; handles null/error states. |
| **F-QM-02** | Dashboard | Audit Lifecycle Status Distribution Bar | `App.tsx#L818-L880` | `DashboardService.cs#L55` | `Audits` | **COMPLETE** | 8 stages with real counts; interactive click-to-filter drilldown. |
| **F-QM-03** | Dashboard | Recent Audits Summary Grid | `App.tsx#L885-L950` | `DashboardService.cs#L75` | `Audits` | **PARTIAL** | Functional list; `EvidenceCount` and `FindingsCount` hardcoded 0. |
| **F-QM-04** | Dashboard | Urgent Action Items Feed | `App.tsx#L955-L1010` | `DashboardService.cs#L110` | `Audits` | **PARTIAL** | Backend queries `QualityReview`; returns 0 because T-04 is disabled. |
| **F-QM-05** | Audit Mgmt | University-Wide Audit Listing | `QualityManagerAuditList.tsx` | `GET /api/v1/audits` | `Audits` | **COMPLETE** | Displays all institutional audits; Lead Auditor assigned shown. |
| **F-QM-06** | Audit Mgmt | Multi-Criteria Filtering (Unit/Std/Status) | `QualityManagerAuditList.tsx` | `AuditsController.cs#L75` | `Audits` | **COMPLETE** | Server-side query filtering with active reset pills. |
| **F-QM-07** | Audit Mgmt | Audit Scheduling with Idempotency | `ScheduleAuditModal.tsx` | `POST /api/v1/audits` | `Audits`, `WorkflowTransitions` | **COMPLETE** | Invariants validated; duplicate submission replayed safely. |
| **F-QM-08** | Audit Mgmt | Audit Details Full Drawer | `QualityManagerAuditDetails.tsx` | `GET /api/v1/audits/{id}` | `Audits` | **COMPLETE** | Full metadata, copyable IDs, compliance certification badge. |
| **F-QM-09** | Audit Mgmt | Audit Persistent Timeline Drawer | `QualityManagerAuditTimeline.tsx`| `GET /api/v1/audits/{id}` | `WorkflowTransitions` | **COMPLETE** | Append-only transition history with actor, reason, timestamps. |
| **F-QM-10** | Audit Mgmt | Transition T-01: Draft -> Ready | `PromoteAuditModal.tsx` | `POST /api/v1/audits/{id}/transitions` | `Audits`, `WorkflowTransitions` | **COMPLETE** | Validates Lead Auditor invariant; idempotency key enforced. |
| **F-QM-11** | Audit Mgmt | Transition T-02: Ready -> EvidenceCollection | `StartEvidenceCollectionModal.tsx` | `POST /api/v1/audits/{id}/transitions` | `Audits`, `WorkflowTransitions` | **COMPLETE** | Validates dates and active auditor; records transition. |
| **F-QM-12** | Audit Mgmt | Transitions T-03 to T-10 (Execution/Closure) | *None* | `AuditService.cs#L750-L835` | `Audits` | **BLOCKED** | Disabled in backend (`TRANSITION_DISABLED`); UI controls hidden. |
| **F-QM-13** | Audit Mgmt | Audit Cycle Management | *None* | `GET /api/v1/audit-cycles` | `AuditCycles` | **PARTIAL** | Read-only listing; no creation/editing interface. |
| **F-QM-14** | Officers | University-Wide Officer Overview Grid | `App.tsx#L1040-L1165` | `GET /api/v1/quality-officers` | `QualityOfficerAppointments` | **COMPLETE** | Lists all 6 units with active/unassigned officer cards. |
| **F-QM-15** | Officers | Quality Officer Initial Appointment | `App.tsx#L1400-L1550` | `POST /api/v1/quality-officers/appoint` | `QualityOfficerAppointments` | **COMPLETE** | Appoints candidate; assigns scoped `ROLE_QUALITY_OFFICER`. |
| **F-QM-16** | Officers | Quality Officer Replacement & Handover | `App.tsx#L1400-L1650` | `POST /api/v1/quality-officers/appoint` | `QualityOfficerAppointments` | **PARTIAL** | Lineage superceded; task matrix uses hardcoded template. |
| **F-QM-17** | Officers | Quality Officer Removal / Termination | `RemoveOfficerModal.tsx` | `POST /api/v1/quality-officers/remove` | `QualityOfficerAppointments` | **COMPLETE** | Atomic transaction; row-level lock; revokes scoped role. |
| **F-QM-18** | Officers | Officer Appointment Lineage Drawer | `App.tsx#L1660-L1740` | `GET /api/v1/quality-officers/history/{unitId}` | `QualityOfficerAppointments` | **COMPLETE** | Full chronological lineage with reasons and terminators. |
| **F-QM-19** | Org Units | Starter Units List & Metadata | `App.tsx#L1165-L1250` | `GET /api/v1/organization/units` | `OrganizationalUnits` | **PARTIAL** | Flat table of 6 starter units; no tree explorer; read-only. |
| **F-QM-20** | Evidence | Evidence Workspace Dialog & Summary | `EvidenceWorkspaceModal.tsx` | `GET /api/v1/evidence/audits/{id}` | `EvidenceDocuments`, `EvidenceVersions` | **COMPLETE** | Quota tracking bar, document count, mapped requirements count. |
| **F-QM-21** | Evidence | Evidence Document Definition | `CreateEvidenceDocumentModal.tsx` | `POST /api/v1/evidence/documents` | `EvidenceDocuments` | **COMPLETE** | QM can register documents under unit; code uniqueness enforced. |
| **F-QM-22** | Evidence | Evidence File Version Upload | `UploadEvidenceModal.tsx` | `POST /api/v1/evidence/upload` | `EvidenceVersions` | **PARTIAL** | Backend permits QM; frontend UI hides upload button from QM. |
| **F-QM-23** | Evidence | Evidence Version File Download | `EvidenceWorkspaceModal.tsx` | `GET /api/v1/evidence/versions/{id}/download` | `EvidenceVersions` | **COMPLETE** | Physical binary stream download with original filename. |
| **F-QM-24** | Evidence | Evidence-to-ISO-Requirement Mapping | *None* | `POST /api/v1/evidence/mappings` | `EvidenceRequirementMappings` | **MISSING** | Backend API exists; frontend UI creation modal completely absent. |
| **F-QM-25** | Evidence | Evidence Sufficiency Evaluation | `EvidenceWorkspaceModal.tsx` | `PUT /api/v1/evidence/mappings/{id}/evaluation` | `EvidenceRequirementMappings` | **COMPLETE** | Exclusively Lead Auditor; QM UI correctly badges restriction. |
| **F-QM-26** | Standards | ISO 9001:2015 Requirements Catalog | Dropdown only | `GET /api/v1/standards` | `IsoStandards`, `IsoRequirements` | **PARTIAL** | 5 clauses and 5 requirements seeded; no management UI. |
| **F-QM-27** | Standards | ISO 21001:2025 Requirements Catalog | Dropdown only | `GET /api/v1/standards` | `IsoStandards` | **BLOCKED** | Standard entity exists; 0 clauses/requirements (`GOV-DEC-ISO-21001`). |
| **F-QM-28** | Reports | Audit Findings & CAR Management | *None* | *None* | `AuditFindings` (Unused) | **MISSING** | No controller, no service, no UI; open CAR count returns 0. |
| **F-QM-29** | Reports | Institutional Compliance Report Export | *None* | *None* | *None* | **MISSING** | No PDF/Excel export engine or report generation pipeline. |
| **F-QM-30** | Security | Role-Based Access Control & Scope | `App.tsx` | Controller `[Authorize]` attributes | `UserRoleAssignments` | **COMPLETE** | Institutional-wide QM permissions properly enforced on backend. |
| **F-QM-31** | Security | Database Least Privilege Privilege | *None* | Connection String (`IsoDatabase`) | PostgreSQL Role `zu_iso_user` | **BLOCKED** | `INFRA-SEC-01`: Superuser privilege on DB user; launch blocker. |

---

## 5. Strategic Answers to the Final Audit Questions

### 1. What can the Quality Manager actually do today?
Today, an authenticated Quality Manager at Zarqa University can:
- Log in securely via employee number or username.
- Inspect the institutional dashboard with live KPI cards, interactive lifecycle status distribution, and recent audits.
- Browse, search, and multi-criteria filter all audits across the university.
- Inspect complete audit details and view full append-only transition audit trails.
- Schedule new quality audits with validated dates, active unit verification, and Lead Auditor assignments protected by cryptographic idempotency.
- Promote scheduled audits from `Draft` to `Ready` (Transition T-01).
- Launch field `EvidenceCollection` on ready audits (Transition T-02).
- View and manage Quality Officers across all university units (initial appointment, replacement with task handover, and atomic removal).
- Inspect the full historical appointment lineage for any unit.
- Open the Evidence Workspace for any audit, monitor cumulative storage usage, define new evidence documents, and download verified files.
- Toggle between Arabic RTL and English LTR layouts seamlessly.

### 2. Which functions are fully working end-to-end?
- **Authentication & Identity:** Login, whitespace-normalized employee-number resolution, JWT claims issuance, session persistence, and logout.
- **Audit Scheduling:** Input validation, Lead Auditor assignment, deterministic idempotency key verification, DB transaction, and UI table update.
- **Audit Lifecycle Transitions T-01 & T-02:** Modal confirmation, invariant checks, database status update, and append-only transition logging.
- **Audit Multi-Filter Listing & Detail Drawers:** Multi-criteria server querying, active filter chips, details drawer, and timeline drawer.
- **Quality Officer Governance:** Overview grid, candidate selection, appointment creation, replacement with lineage update, atomic removal with PostgreSQL `FOR UPDATE` lock, and historical lineage drawer.
- **Evidence Technical Validation & Storage:** Multi-part file upload, structural inspection (PDF / OpenXML), SHA-256 integrity calculation, cumulative quota tracking, and streaming download.

### 3. Which interfaces exist but are not fully integrated?
- **Evidence-to-ISO-Requirement Mapping:** Backend endpoint `POST /api/v1/evidence/mappings` and API service `mapEvidenceRequirement()` exist and work, but the frontend `EvidenceWorkspaceModal` contains **no button or modal** to trigger requirement mapping.
- **Evidence Version Upload:** Backend permits Quality Managers to upload, but frontend UI conditionally hides the upload button, restricting it to `isAssignedQualityOfficer`.
- **Dashboard Metric Sub-Counts:** Recent audits grid displays columns for `EvidenceCount` and `FindingsCount`, but `DashboardService.cs` hardcodes both values to `0`.
- **Quality Officer Task Handover:** Handover wizard step 2 displays a task disposition matrix, but tasks are populated from a hardcoded template (`DEFAULT_ACTIVE_HANDOVER_TASKS`) rather than live unit tasks.
- **Organizational Units Hierarchy:** Backend provides `GET /api/v1/organization/units/{id}/sub-units`, but the frontend renders only a flat table of the 6 starter units.

### 4. Which essential Quality Manager functions are missing?
- **Transitions T-03 through T-10:** Inability to progress audits to `Assessment`, `QualityReview`, `CapPlanRequired`, `ReadyForClosure`, or `Closed`.
- **Findings & CAR Management Subsystem:** Zero capability to record audit non-conformities, classify severity (Major / Minor / Opportunity for Improvement), issue CARs, or track resolution deadlines.
- **Reporting & Compliance Export Engine:** Zero capability to export PDF/Excel audit reports, compliance certificates, or university-wide executive quality summaries.
- **Standards & Requirements Catalog Management:** No user interface to inspect standard clauses or create/update institutional quality requirements.
- **Evidence Deletion / Archival:** No mechanism to decommission obsolete evidence versions or clean up rejected files.

### 5. What prevents the Quality Manager workspace from being considered complete?
The Quality Manager workspace cannot be certified complete for V1 because:
1. Audits cannot progress past `EvidenceCollection` — the core purpose of internal quality audits (assessment, review, compliance certification, and closure) cannot be executed.
2. Non-conformities (CARs) cannot be issued or tracked — ISO compliance mandates tracking corrective actions.
3. Official audit reports cannot be generated or exported for university leadership.
4. The requirement mapping interface is missing from the Evidence Workspace, preventing link creation between uploaded evidence and ISO clauses.
5. `INFRA-SEC-01` (PostgreSQL Superuser privilege) remains unresolved at the infrastructure tier.

### 6. What is the safest and most efficient sequence to close all gaps?
The recommended 4-phase sequence is:
- **Phase 1 (Stage 1C):** Evidence Workspace Alignment & Dashboard Calculation Cleanup (Mapping UI, QM upload alignment, and removing hardcoded metric sub-counts).
- **Phase 2 (Stage 2):** Audit Lifecycle Unlocking & Findings Subsystem (Phase 2A: T-03 field handover; Phase 2B: Audit Findings & CAR management tables, APIs, and UI).
- **Phase 3 (Stage 3):** Reporting & Compliance Export Engine (PDF audit summaries, CAR tracking registers, and executive compliance dashboards).
- **Phase 4 (Stage 4):** Standards Catalog UI & Organizational Scale-Out (ISO 21001 clause ingestion upon official release, and expanding beyond the 6 starter units).

### 7. What can be completed technically without institutional decisions?
The following items require no governance policy decisions and can be executed immediately:
- Building the UI modal and button for Evidence-to-ISO-Requirement mapping in `EvidenceWorkspaceModal.tsx`.
- Aligning the frontend evidence upload button so Quality Managers can upload administrative evidence versions.
- Replacing hardcoded `0` sub-counts in `DashboardService.cs` with dynamic join counts for evidence.
- Implementing the database schema and basic CRUD APIs for `AuditFindings` and Corrective Action Requests (CARs).
- Building the PDF/Excel reporting export infrastructure.
- Visualizing the parent-child unit hierarchy using existing `parent_unit_id` data.
- Remediating `INFRA-SEC-01` by configuring least-privilege PostgreSQL user roles.

### 8. What must wait for official university approval or documentation?
The following items are strictly blocked on institutional decisions and documentation:
- **ISO 21001:2025 Requirement Catalog (`GOV-DEC-ISO-21001`):** Awaiting the official clause and requirement breakdown from the Deanship of Academic Development and Quality Assurance. (Must not be fabricated).
- **Audit Progress Calculation Formula (`GOV-DEC-PROGRESS-FORMULA`):** Awaiting Deanship ratification of lifecycle stage weightings (e.g., whether `EvidenceCollection` represents 25% or 40% completion).
- **Final Compliance Rating Criteria (`GOV-DEC-CLOSURE-RATING`):** Awaiting formal institutional policy on rating thresholds (Compliant, Minor Non-Conformities, Major Non-Conformities) required to unlock Transition T-10 (`Closed`).
- **Full University Organizational Structure Rollout:** Expanding beyond the 6 starter units requires official university gazette documentation of all faculties, departments, and administrative directorates.

---

## 6. Final Recommendation

Based on the verified technical evidence, the Quality Manager role is classified as:

### **READY FOR COMPLETION IMPLEMENTATION**
*(With Explicit Institutional Boundaries)*

**Rationale:**  
The architectural foundation, security model, authorization perimeter, and data structures are mature and robust. The areas requiring technical completion (Evidence Requirement Mapping UI, Evidence Upload UI alignment, Findings/CAR subsystem, and Reporting Engine) can proceed safely without violating institutional policies. 

The institutional dependencies (ISO 21001 clause catalog, interim progress weighting formula, and closure compliance rating criteria) are clearly demarcated and will remain bounded until official University governance ratification is provided.

```
+-----------------------------------------------------------------------------------+
|                        AUDIT STATUS: APPROVED FOR COMPLETION                      |
|                                                                                   |
|  - Technical Scope: Stage 1C (Evidence Workspace & Metrics Alignment) Authorized  |
|  - Institutional Hold: ISO 21001 Clauses & Audit Closure (T-10) Frozen            |
|  - Security Action: Remediate INFRA-SEC-01 Prior to Production Cutover            |
+-----------------------------------------------------------------------------------+
```

