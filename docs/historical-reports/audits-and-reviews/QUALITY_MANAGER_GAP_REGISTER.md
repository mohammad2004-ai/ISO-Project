# QUALITY MANAGER — GAP REGISTER
**Project:** Zarqa University ISO Quality Management System (`ZU-ISO-System`)  
**Target Release:** V1 — University-Level Quality Management  
**Current Baseline:** Stage 1A and Stage 1B Accepted  
**Audit Target:** Quality Manager Experience Exclusively  
**Date of Audit:** October 31, 2026  

---

## 1. Overview & Classification Summary

This register catalogs all functional, architectural, user experience, and institutional gaps identified during the comprehensive read-only audit of the Quality Manager role.

Each gap is assigned an immutable identifier (`GAP-QM-01` through `GAP-QM-14`), evaluated across five severity dimensions, and mapped to its technical and institutional resolution paths.

### Summary by Severity

| Severity Level | Count | Definition |
|:---|:---:|:---|
| **Critical** | 1 | Production launch blockers, uncontained security risks, or foundational structural gaps. |
| **High** | 5 | Core business workflows blocked or essential ISO compliance capabilities missing. |
| **Medium** | 5 | Functional mismatches, missing UI entry points, or incomplete data representations. |
| **Low** | 3 | Static data fallbacks, administrative UI conveniences, or cosmetic approximations. |
| **Total Gaps** | **14** | |

---

## 2. Detailed Gap Catalog

### GAP-QM-01: Lifecycle Transitions T-03 to T-10 Disabled in Backend
- **Severity:** High
- **Affected Feature:** Area B — Audit Management / Audit Lifecycle Transitions (`F-QM-12`)
- **Description:** While audit inception transitions T-01 (`Draft` -> `Ready`) and T-02 (`Ready` -> `EvidenceCollection`) are fully implemented and verified, transitions T-03 through T-10 (`Assessment`, `QualityReview`, `CapPlanRequired`, `ReadyForClosure`, `Closed`) are explicitly disabled in `AuditService.cs#L750-L835`. Any attempt to transition returns HTTP 409 Conflict with error code `TRANSITION_DISABLED_UNRESOLVED_GOVERNANCE` or `TRANSITION_BLOCKED_PENDING_MODULE`.
- **Business Impact:** Audits cannot progress past evidence collection. Internal auditors cannot submit field assessments, the Quality Manager cannot review draft reports, non-conformities cannot trigger CAP plans, and audits cannot be formally closed with an official compliance certificate.
- **Technical Dependencies:** Requires implementation of field assessment submission (Lead Auditor), report drafting/review, and formal audit closure workflows.
- **Institutional Approval / Documentation Required:** Yes. Unlocking Transition T-10 (`ReadyForClosure` -> `Closed`) strictly requires formal institutional approval of the audit compliance rating criteria (`GOV-DEC-CLOSURE-RATING`).
- **Recommended Resolution:** Implement transitions in sequential sub-stages:
  1. Stage 2A: Unlock Transition T-03 (`EvidenceCollection` -> `Assessment`) upon field evidence sign-off.
  2. Stage 2B: Unlock Transitions T-04 (`Assessment` -> `QualityReview`) and T-05/T-07 once findings and review mechanisms exist.
  3. Stage 2C: Unlock Transition T-10 upon ratification of the compliance rating threshold policy.

---

### GAP-QM-02: Missing Audit Findings and CAR Management Subsystem
- **Severity:** High
- **Affected Feature:** Area G — Reports, Monitoring & Follow-up (`F-QM-28`) / Area A — Dashboard (`F-QM-04`)
- **Description:** Although the database schema includes an `audit_findings` table and EF Core entity `AuditFinding`, there are no controllers, service implementations, DTOs, or frontend interfaces for creating, updating, or reviewing audit findings or Corrective Action Requests (CARs). The dashboard metric `openCars` queries this table directly and returns 0 permanently.
- **Business Impact:** The university cannot record audit non-conformities, classify non-compliance severity (Minor / Major / Opportunity for Improvement), assign corrective action plans to unit heads, or track CAP resolution deadlines. This represents a major ISO 9001/21001 compliance void.
- **Technical Dependencies:** Requires `FindingsController.cs`, `FindingService.cs`, DTO contracts, and frontend CAR management views.
- **Institutional Approval / Documentation Required:** No. Standard ISO finding severity classifications (Major Non-Conformity, Minor Non-Conformity, Opportunity for Improvement) are standard and can be implemented based on established quality management architecture.
- **Recommended Resolution:** Build the Findings & CAR subsystem in Stage 2B:
  1. Add CRUD endpoints for `AuditFinding`.
  2. Implement CAR issuance and response deadline tracking.
  3. Connect the dashboard `openCars` card and urgent actions feed to live finding records.

---

### GAP-QM-03: Missing UI Component for Evidence-to-ISO-Requirement Mapping
- **Severity:** High
- **Affected Feature:** Area E — Evidence Management (`F-QM-24`)
- **Description:** The backend API endpoint `POST /api/v1/evidence/mappings` is fully operational in `EvidenceController.cs` and `EvidenceService.cs`. The frontend API client exports `mapEvidenceRequirement()` in `frontend/src/services/api.ts#L425`. However, in `EvidenceWorkspaceModal.tsx`, the "Mapped Requirements" tab is purely display-only. There is **no button, modal, or action** in the UI allowing the Quality Manager or Quality Officer to map an uploaded evidence version to an ISO requirement.
- **Business Impact:** Users cannot link uploaded operational evidence to specific clauses of ISO 9001 or ISO 21001 through the web interface. Without mapped requirements, the Lead Auditor cannot perform technical sufficiency evaluations, leaving audits functionally incomplete.
- **Technical Dependencies:** Dependent on `POST /api/v1/evidence/mappings` and `GET /api/v1/standards/{id}` (to list clauses and requirements).
- **Institutional Approval / Documentation Required:** No. Purely a frontend UI integration gap.
- **Recommended Resolution:** In Stage 1C, create `MapRequirementModal.tsx` and integrate a "Map to Requirement" trigger button in `EvidenceWorkspaceModal.tsx`, allowing the user to select an evidence version, choose from the active standard's clauses/requirements, and submit the mapping.

---

### GAP-QM-04: Frontend Evidence Upload Gated Against Quality Manager
- **Severity:** Medium
- **Affected Feature:** Area E — Evidence Management (`F-QM-22`)
- **Description:** The backend `EvidenceController.cs#L88` explicitly authorizes both Quality Managers and Quality Officers to upload evidence versions:
  `if (!caller.IsQualityManager && !caller.IsQualityOfficer) return StatusCode(403, ...);`
  However, frontend `EvidenceWorkspaceModal.tsx#L182` and `#L248` conditionally renders the "Upload Version" button using:
  `{isAssignedQualityOfficer && (...) }`
  This causes the upload button to remain hidden from the Quality Manager.
- **Business Impact:** The Quality Manager cannot upload central administrative or institutional evidence documents through the UI, despite possessing full backend authorization.
- **Technical Dependencies:** Dependent only on updating client authorization conditions in `EvidenceWorkspaceModal.tsx`.
- **Institutional Approval / Documentation Required:** No.
- **Recommended Resolution:** In Stage 1C, update `EvidenceWorkspaceModal.tsx` to permit upload button rendering when `isAssignedQualityOfficer || isQualityManager` (while preserving the `isEvidenceCollection` phase invariant).

---

### GAP-QM-05: Hardcoded Evidence and Findings Sub-Counts in Recent Audits Dashboard
- **Severity:** Medium
- **Affected Feature:** Area A — Quality Manager Dashboard (`F-QM-03`)
- **Description:** In `DashboardService.cs#L102-L103`, the `RecentAuditSummaryDto` construction explicitly hardcodes sub-counts to zero:
  `EvidenceCount = 0,`
  `OpenFindingsCount = 0,`
- **Business Impact:** In the Quality Manager Dashboard's Recent Audits table, the "Evidence Count" and "Findings Count" columns always display zero, even when evidence documents and versions have been defined and uploaded for that audit.
- **Technical Dependencies:** Dependent on EF Core subqueries in `DashboardService.cs`.
- **Institutional Approval / Documentation Required:** No.
- **Recommended Resolution:** In Stage 1C, update `DashboardService.cs` to execute count subqueries:
  - `EvidenceCount = _db.EvidenceVersions.Count(v => v.AuditId == a.Id || _db.EvidenceRequirementMappings.Any(m => m.AuditId == a.Id && m.EvidenceVersionId == v.Id))`
  - `OpenFindingsCount = _db.AuditFindings.Count(f => f.AuditId == a.Id && f.Status == "Open")`

---

### GAP-QM-06: Hardcoded Interim Audit Progress Formula (`GOV-DEC-PROGRESS-FORMULA`)
- **Severity:** Low
- **Affected Feature:** Area A — Quality Manager Dashboard (`F-QM-03`)
- **Description:** In `DashboardService.cs#L105`, the completion percentage of an audit is computed as:
  `CompletionPercentage = a.CurrentStatus == "Closed" ? 100.0 : 0.0`
  Interim stages (`Draft`, `Ready`, `EvidenceCollection`, `Assessment`, `QualityReview`, `ReadyForClosure`) all return `0.0%`.
- **Business Impact:** The UI cannot display granular progress (e.g. 25%, 50%, 75%) during active audit execution, displaying either 0% or 100%.
- **Technical Dependencies:** Backend formula in `DashboardService.cs`.
- **Institutional Approval / Documentation Required:** Yes (`GOV-DEC-PROGRESS-FORMULA`). The Deanship of Academic Development and Quality Assurance must ratify the objective weighting of each lifecycle phase.
- **Recommended Resolution:** Maintain the binary 0%/100% baseline until the Deanship issues an approved weighting schedule (e.g., Draft = 5%, Ready = 10%, EvidenceCollection = 40%, Assessment = 70%, QualityReview = 85%, Closed = 100%).

---

### GAP-QM-07: Incomplete ISO 21001:2025 Requirement Catalog (`GOV-DEC-ISO-21001`)
- **Severity:** High (Blocked)
- **Affected Feature:** Area F — ISO Standards & Requirements (`F-QM-27`)
- **Description:** The database entity for `ISO_21001_2025` exists, but there are **zero clauses and zero requirements** seeded in PostgreSQL (`scripts/init_schema_and_seed.sql`). Only ISO 9001:2015 has seeded clauses and requirements.
- **Business Impact:** While the Quality Manager can schedule an audit selecting `ISO_21001_2025` as the reference standard, neither the Quality Officer nor the Lead Auditor can map evidence to any educational organization management clauses.
- **Technical Dependencies:** Requires SQL migration or database seed containing the authoritative clause hierarchy and requirement texts.
- **Institutional Approval / Documentation Required:** Yes (`GOV-DEC-ISO-21001`). System developers are strictly prohibited from fabricating ISO clause texts; the official catalog must be provided by the Deanship.
- **Recommended Resolution:** Mark this feature as **BLOCKED ON GOVERNANCE**. Prepare a staging migration script ready to accept the official clauses and requirements once delivered by the university.

---

### GAP-QM-08: Lack of Dedicated Standards & Requirements Browsing / Management UI
- **Severity:** Medium
- **Affected Feature:** Area F — ISO Standards & Requirements (`F-QM-26`)
- **Description:** There is no dedicated navigation tab, page, or modal in the frontend for the Quality Manager to view the university's approved standards, inspect clause hierarchies, or read requirement descriptions. Standards are only exposed as items in dropdown select menus.
- **Business Impact:** The Quality Manager cannot review the institutional standards catalog, verify which requirements are mandatory, or confirm standard version years directly within the system.
- **Technical Dependencies:** Requires backend endpoints to get clauses and requirements for a standard, plus a frontend view component.
- **Institutional Approval / Documentation Required:** No.
- **Recommended Resolution:** In Stage 4, add a dedicated "Standards Catalog" view or modal allowing the Quality Manager to browse active standards, clauses, and requirement descriptions.

---

### GAP-QM-09: Static Six-Unit Starter List and Lack of Organizational Tree Hierarchy UI
- **Severity:** Medium
- **Affected Feature:** Area D — Organizational Units (`F-QM-19`)
- **Description:** The organizational units tab renders a flat table showing only the 6 initial starter units (`PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`). Although the database schema supports recursive parent-child relationships via `parent_unit_id` and the backend provides `GET /api/v1/organization/units/{id}/sub-units`, the frontend has no tree visualizer. Furthermore, no CRUD endpoints exist to create, edit, or deactivate units.
- **Business Impact:** The UI misleadingly implies that the 6 starter units constitute the entirety of Zarqa University. When the university scales out to all 14 faculties, deanships, administrative departments, and research centers, the current flat interface will be inadequate.
- **Technical Dependencies:** Requires tree visualization component and administrative organization management endpoints.
- **Institutional Approval / Documentation Required:** Yes for data content (official list of university faculties and administrative units); No for UI tree visualization.
- **Recommended Resolution:** In Stage 4, implement an interactive hierarchical tree view utilizing existing `parent_unit_id` relationships, and add a clear UI badge indicating "Starter Subset (6 Units) — Expansion Pending Administrative Gazette".

---

### GAP-QM-10: Hardcoded Quality Officer Handover Task Template (`DEFAULT_ACTIVE_HANDOVER_TASKS`)
- **Severity:** Low
- **Affected Feature:** Area C — Quality Officer Management (`F-QM-16`)
- **Description:** When the Quality Manager replaces an active Quality Officer, the handover wizard step 2 displays a task disposition matrix. In `App.tsx#L370-L388`, the initial task list is hardcoded to a static 3-item array:
  `TSK-01`, `TSK-02`, `TSK-03`.
  These items are not queried from live database entities (such as open findings, pending audits, or unmapped evidence documents).
- **Business Impact:** While the Quality Manager can edit dispositions (`Reassign`, `Archive`, `Complete`) and notes, the tasks do not reflect real operational assignments, serving merely as a structured notes template.
- **Technical Dependencies:** Requires a service query aggregating open tasks, active audits, and incomplete evidence packages for a given unit.
- **Institutional Approval / Documentation Required:** No.
- **Recommended Resolution:** In a future operational refinement, replace the hardcoded template with a dynamic query aggregating active audits and open CARs for the unit, allowing real task assignment transfer.

---

### GAP-QM-11: Absence of Institutional Audit Report & Executive Compliance Export Engine
- **Severity:** High
- **Affected Feature:** Area G — Reports, Monitoring & Follow-up (`F-QM-29`)
- **Description:** The application contains zero reporting capabilities. There are no backend report generation endpoints (e.g. generating PDF audit summaries, Excel finding matrices, or compliance certificates) and no UI triggers to export documentation.
- **Business Impact:** Quality Managers must manually transcribe audit results into external word processors to present findings to university leadership, external accreditation bodies, or the University Council.
- **Technical Dependencies:** Requires a server-side document generation engine (e.g., QuestPDF for PDF generation or ClosedXML for Excel spreadsheets) and frontend download triggers.
- **Institutional Approval / Documentation Required:** Yes, for official report templates, university header/footer branding, and formal signatory requirements.
- **Recommended Resolution:** In Stage 3, build a reporting engine producing:
  1. Audit Summary Report (PDF)
  2. Institutional Non-Conformity & CAR Register (Excel / PDF)
  3. Executive Quality Compliance Brief (PDF)

---

### GAP-QM-12: Lack of Audit Cycle Management Interface
- **Severity:** Low
- **Affected Feature:** Area B — Audit Management / Audit Cycles (`F-QM-13`)
- **Description:** `AuditCyclesController.cs` exposes only `[HttpGet]`. There are no endpoints or UI controls for the Quality Manager to define new annual audit cycles (e.g., `CYCLE-2026-2027`), set cycle date boundaries, or activate/deactivate cycles.
- **Business Impact:** Creating or modifying audit cycles currently requires direct database insertion, which is unavailable in production environments.
- **Technical Dependencies:** Requires `POST` and `PUT` endpoints in `AuditCyclesController.cs` and a cycle creation dialog in the UI.
- **Institutional Approval / Documentation Required:** No.
- **Recommended Resolution:** In Stage 4, add administrative endpoints and a management modal allowing the Quality Manager to configure academic year audit cycles.

---

### GAP-QM-13: Missing Evidence Document & Version Deletion or Archival Mechanism
- **Severity:** Medium
- **Affected Feature:** Area E — Evidence Management (`F-QM-21`, `F-QM-22`)
- **Description:** Once an evidence document is registered or an evidence version is uploaded, there is no API endpoint or UI action to delete, soft-delete, or archive it. Even if an incorrect file is uploaded by mistake during `EvidenceCollection`, it permanently occupies part of the 250 MB cumulative audit storage quota.
- **Business Impact:** Accidental uploads cannot be removed or replaced, potentially leading to quota exhaustion or audit confusion during assessment.
- **Technical Dependencies:** Requires soft-delete flags on `evidence_documents` and `evidence_versions`, physical file cleanup routines, and transaction guards ensuring mapped/evaluated evidence is protected against deletion.
- **Institutional Approval / Documentation Required:** Yes. Institutional records retention rules dictate whether uploaded audit evidence can ever be destroyed or must remain archived.
- **Recommended Resolution:** In Stage 1C / Stage 2, implement a governed soft-deletion mechanism: allow deleting unmapped/unevaluated versions during `EvidenceCollection` only, while permanently archiving all evaluated versions.

---

### GAP-QM-14: Infrastructure Database Superuser Privilege (`INFRA-SEC-01`)
- **Severity:** Critical (Production Launch Blocker)
- **Affected Feature:** Area I — Security & Authorization (`F-QM-31`)
- **Description:** In `scripts/init_schema_and_seed.sql`, the PostgreSQL application user is provisioned as:
  `CREATE USER zu_iso_user WITH SUPERUSER PASSWORD 'zu_iso_password_2026';`
  The backend API connects using this superuser account in `appsettings.json`.
- **Business Impact:** Violates Principle of Least Privilege (POLP). If an SQL injection or container escape vulnerability were discovered in any application dependency, the attacker would have full administrative access to the entire PostgreSQL instance, including the host filesystem and database server configuration.
- **Technical Dependencies:** Requires database administration (DBA) script execution outside the application codebase.
- **Institutional Approval / Documentation Required:** No (Security Engineering Mandate).
- **Recommended Resolution:** Remediate `INFRA-SEC-01` prior to production launch:
  1. Revoke `SUPERUSER` from `zu_iso_user`.
  2. Grant only `CONNECT` on `zu_iso_db`.
  3. Grant `SELECT, INSERT, UPDATE, DELETE` on public schema tables.
  4. Grant `USAGE, SELECT` on all sequences.

---

## 3. Prioritized Resolution Matrix

```mermaid
quadrantChart
    title Gap Priority Matrix (Business Value vs Implementation Effort)
    x-axis Low Effort --> High Effort
    y-axis Low Value --> High Value
    quadrant-1 Strategic Investments (Phased)
    quadrant-2 Quick High-Value Wins (Stage 1C)
    quadrant-3 Low-Impact Backlog
    quadrant-4 Complex Technical Modules
    "GAP-03: Mapping UI": [0.25, 0.90]
    "GAP-04: QM Upload Button": [0.15, 0.70]
    "GAP-05: Metric Subcounts": [0.20, 0.65]
    "GAP-01: Lifecycle T-03..T-10": [0.85, 0.95]
    "GAP-02: Findings/CAR": [0.75, 0.90]
    "GAP-11: Reporting Engine": [0.80, 0.85]
    "GAP-07: ISO 21001 Seed": [0.30, 0.80]
    "GAP-14: DB Superuser": [0.10, 0.95]
    "GAP-13: Evidence Deletion": [0.50, 0.55]
    "GAP-09: Org Hierarchy": [0.60, 0.50]
    "GAP-08: Standards UI": [0.45, 0.45]
    "GAP-10: Dynamic Handover": [0.55, 0.35]
    "GAP-12: Audit Cycle UI": [0.35, 0.30]
    "GAP-06: Progress Formula": [0.20, 0.40]
```

