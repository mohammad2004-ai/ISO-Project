# QUALITY MANAGER — COMPLETION ROADMAP
**Project:** Zarqa University ISO Quality Management System (`ZU-ISO-System`)  
**Target Release:** V1 — University-Level Quality Management  
**Current Baseline:** Stage 1A and Stage 1B Accepted  
**Planning Horizon:** Quality Manager Completion Path  
**Date of Issue:** October 31, 2026  

---

## 1. Executive Implementation Strategy

The Quality Manager audit demonstrated that the core architecture, security posture, and inception workflows are production-grade. To bring the Quality Manager experience to complete V1 readiness safely and systematically, implementation is structured into **four sequential phases** designed to separate immediate technical unblocking from institutional governance dependencies.

```mermaid
flowchart LR
    P1[Phase 1: Stage 1C\nEvidence & Metrics Alignment\nLow Risk / Tech-Only] --> P2[Phase 2: Stage 2\nLifecycle & Findings/CAR\nCore ISO Workflows]
    P2 --> P3[Phase 3: Stage 3\nReporting & Exports\nInstitutional Briefs]
    P3 --> P4[Phase 4: Stage 4\nStandards & Scale-Out\nInstitutional Governance]
    
    style P1 fill:#dcfce7,stroke:#16a34a,stroke-width:2px
    style P2 fill:#dbeafe,stroke:#2563eb,stroke-width:2px
    style P3 fill:#fef3c7,stroke:#d97706,stroke-width:2px
    style P4 fill:#ede9fe,stroke:#7c3aed,stroke-width:2px
```

---

## 2. Phased Implementation Roadmap

### Phase 1: Stage 1C — Evidence Workspace Alignment & Dashboard Metric Cleanup
*Target: Immediate Next Step | Dependency: Zero Institutional Blockers*

#### Objectives
1. Resolve `GAP-QM-03`: Implement `MapRequirementModal.tsx` and integrate requirement mapping creation into `EvidenceWorkspaceModal.tsx`.
2. Resolve `GAP-QM-04`: Update client-side conditional checks so the Quality Manager can upload administrative evidence versions.
3. Resolve `GAP-QM-05`: Replace hardcoded `0` sub-counts in `DashboardService.cs` with dynamic EF Core join counts for evidence and findings.

#### Proposed File Scope (Exactly 5 Files)
- **F-08** `frontend/src/components/evidence/MapRequirementModal.tsx` — CREATE
- **F-09** `frontend/src/components/evidence/MapRequirementModal.test.tsx` — CREATE
- **F-10** `frontend/src/components/evidence/EvidenceWorkspaceModal.tsx` — MODIFY
- **F-11** `backend/ZU.IsoSystem.Api/Services/DashboardService.cs` — MODIFY
- **F-12** `backend/ZU.IsoSystem.Api.Tests/DashboardAndFilteringTests.cs` — MODIFY

#### Technical Dependencies
- Backend endpoint `POST /api/v1/evidence/mappings` (already verified functional).
- Frontend service `mapEvidenceRequirement` in `api.ts` (already exported).
- Endpoint `GET /api/v1/standards/{id}` (to load active standard clauses and requirements).

#### Test Requirements
- Vitest unit tests verifying `MapRequirementModal` form validation, clause selection, submission payload, and error handling.
- Vitest integration tests for `EvidenceWorkspaceModal` ensuring the "Map Requirement" button opens the modal, and the QM upload button is rendered during `EvidenceCollection`.
- xUnit integration test verifying `DashboardService.GetMetricsAsync()` accurately returns nonzero evidence counts for audits with uploaded versions.

#### Acceptance Criteria (AC-1C-01 to AC-1C-05)
1. **AC-1C-01:** Quality Manager can open `MapRequirementModal` from `EvidenceWorkspaceModal`, select an uploaded version, choose a requirement from the audit standard, and successfully persist the mapping.
2. **AC-1C-02:** Newly mapped requirements appear immediately in the "Mapped Requirements" tab with initial status `NotEvaluated`.
3. **AC-1C-03:** "Upload Version" button in `EvidenceWorkspaceModal` is visible and actionable for both `ROLE_QUALITY_OFFICER` and `ROLE_QUALITY_MANAGER` during `EvidenceCollection`.
4. **AC-1C-04:** Recent Audits table on the Quality Manager Dashboard reflects actual distinct evidence version counts instead of hardcoded `0`.
5. **AC-1C-05:** Zero regressions across existing 25 backend integration tests and 46 frontend tests.

---

### Phase 2: Stage 2 — Audit Lifecycle Progression & Findings / CAR Subsystem
*Target: Core ISO Workflow Activation | Dependency: Architectural Blueprint*

#### Subphase 2A: Transition T-03 Activation & Field Handover
- Unlock Transition T-03 (`EvidenceCollection` -> `Assessment`) in `AuditService.cs`.
- Enforce invariant: Minimum 1 valid uploaded evidence version mapped to a requirement.
- Add "Submit for Field Assessment" modal/button in `QualityManagerAuditList.tsx`.

#### Subphase 2B: Audit Findings & CAR Management Subsystem
- **Backend:** Create `FindingsController.cs`, `FindingService.cs`, and corresponding DTOs.
  - Support finding classifications: `MajorNonConformity`, `MinorNonConformity`, `OpportunityForImprovement`.
  - Connect findings to specific audits and ISO requirement mappings.
  - Implement CAR issuance, remediation plan deadlines, and approval states.
- **Frontend:** Build findings management drawer in audit details, add "Issue CAR" action, and populate the dashboard's `openCars` card and urgent actions feed.

#### Subphase 2C: Transitions T-04, T-06, and T-07 Unlocking
- Unlock Transition T-04 (`Assessment` -> `QualityReview`).
- Unlock Transition T-06 (`QualityReview` -> `CapPlanRequired`) if major/minor findings exist.
- Unlock Transition T-07 (`QualityReview` -> `ReadyForClosure`) if all requirements are certified compliant.

#### Proposed File Scope
- `backend/ZU.IsoSystem.Api/Controllers/FindingsController.cs` — CREATE
- `backend/ZU.IsoSystem.Api/Services/FindingService.cs` — CREATE
- `backend/ZU.IsoSystem.Api/Models/DTOs/FindingDtos.cs` — CREATE
- `backend/ZU.IsoSystem.Api/Services/AuditService.cs` — MODIFY (Unlock T-03, T-04, T-06, T-07)
- `frontend/src/components/audits/AuditFindingsTab.tsx` — CREATE
- `frontend/src/components/modals/CreateFindingModal.tsx` — CREATE
- `backend/ZU.IsoSystem.Api.Tests/FindingAndCarTests.cs` — CREATE

#### Acceptance Criteria
- Quality Manager and Lead Auditor can record findings linked to clauses.
- CAR issuance notifies the unit and reflects in dashboard metrics.
- Audits can progress cleanly through `Assessment` and `QualityReview`.

---

### Phase 3: Stage 3 — Institutional Reporting & Executive Compliance Export Engine
*Target: University Documentation | Dependency: Approved Institutional Template*

#### Objectives
1. Resolve `GAP-QM-11`: Implement server-side document generation for formal university quality records.
2. Provide one-click export for:
   - **Audit Summary Dossier (PDF):** Full audit metadata, auditor signature block, scope, evidence checklist, findings summary, and final compliance rating.
   - **Corrective Action Plan Matrix (Excel):** Tabular export of all open CARs, root causes, assigned officers, and deadlines.
   - **Executive University Quality Brief (PDF):** High-level KPI summary, compliance rate across faculties, and active risk areas.

#### Proposed File Scope
- `backend/ZU.IsoSystem.Api/Controllers/ReportsController.cs` — CREATE
- `backend/ZU.IsoSystem.Api/Services/Reporting/AuditReportGenerator.cs` — CREATE (QuestPDF)
- `backend/ZU.IsoSystem.Api/Services/Reporting/CarExcelExportGenerator.cs` — CREATE (ClosedXML)
- `frontend/src/components/reports/ReportsTab.tsx` — CREATE
- `frontend/src/services/reportApi.ts` — CREATE
- `backend/ZU.IsoSystem.Api.Tests/ReportingTests.cs` — CREATE

#### Acceptance Criteria
- PDF generation completes within 1.5 seconds and streams directly with Content-Disposition headers.
- Report reflects official Zarqa University typography, logo, and bilingual metadata.
- Export actions are restricted to `ROLE_QUALITY_MANAGER` and assigned `ROLE_LEAD_AUDITOR`.

---

### Phase 4: Stage 4 — Standards Catalog Ingestion, Hierarchy Visualizer & Scale-Out
*Target: Full Institutional Scale | Dependency: University Governance Decisions*

#### Objectives
1. Resolve `GAP-QM-07`: Ingest official ISO 21001:2025 clauses and requirements upon delivery (`GOV-DEC-ISO-21001`).
2. Resolve `GAP-QM-06`: Update `DashboardService.cs` with the approved interim progress formula (`GOV-DEC-PROGRESS-FORMULA`).
3. Unlock Transition T-10 (`ReadyForClosure` -> `Closed`) once the final compliance rating threshold policy is ratified (`GOV-DEC-CLOSURE-RATING`).
4. Resolve `GAP-QM-09`: Expand organizational units beyond the 6 starter units to cover all faculties, deanships, and directorates, with an interactive tree visualizer.
5. Resolve `GAP-QM-12`: Add Audit Cycle management UI (`POST /api/v1/audit-cycles`).

#### Explicit Governance Blockers & Resolution Dependencies
| Decision Code | Policy / Document Needed | Responsible Institutional Authority | Action Required |
|:---|:---|:---|:---|
| **GOV-DEC-ISO-21001** | Official ISO 21001:2025 Educational Organization clause breakdown | Deanship of Quality & Academic Development | Provide official bilingual clause and requirement catalog. |
| **GOV-DEC-PROGRESS-FORMULA** | Phase weightings for audit interim progress calculation | Deanship Quality Council | Ratify percentage weights for each lifecycle stage. |
| **GOV-DEC-CLOSURE-RATING** | Thresholds for Compliant / Minor NC / Major NC ratings | Vice President for Academic Affairs & Quality | Approve compliance rating rules required for Transition T-10. |
| **INFRA-SEC-01** | Database Least-Privilege Remediation | Database Administrator (DBA) / Infrastructure | Revoke `SUPERUSER` from `zu_iso_user` in PostgreSQL. |

---

## 3. Recommended Immediate Execution Order

```
[NOW] Complete Read-Only Audit & Gap Registration (Done)
  │
  ▼
[NEXT] Stage 1C Implementation (Phase 1)
  ├── 1. Author Stage 1C Blueprint & Scope Contract
  ├── 2. Implement MapRequirementModal.tsx & integration
  ├── 3. Align QM version upload button in EvidenceWorkspaceModal.tsx
  ├── 4. Replace hardcoded 0 sub-counts in DashboardService.cs
  └── 5. Run full backend & frontend verification test suites
  │
  ▼
[THEN] Infrastructure Security Hardening (INFRA-SEC-01)
  └── DBA executes least-privilege script on zu_iso_user
  │
  ▼
[LATER] Stage 2 (Findings, CAR Subsystem, and Lifecycle Progression)
```

