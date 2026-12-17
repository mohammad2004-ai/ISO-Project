# V1 Scope Alignment & Architecture Review Report — ZU-ISO-System

**Generated**: November 5, 2026  
**Repository**: Zarqa University ISO Management System (`ZU-ISO-System`)  
**Auditor**: Senior Software Architect & Application Security Auditor  
**Scope**: Authoritative V1 Business Scope Alignment: University Quality Manager & Health Center Pilot

---

## 1. Authoritative V1 Scope Definition

The approved operational model for V1 of the ZU-ISO-System defines strict boundaries designed for a successful, controlled pilot launch at Zarqa University:

1. **Single Operational Actor**: The **University-Level Quality Manager** (`ROLE_QUALITY_MANAGER`) is the sole human operational user of the system in the V1 pilot.
2. **First Pilot Organizational Unit**: The **Zarqa University Health Center** (`HEALTH_CENTER`) is the initial and only active operational unit in V1.
3. **End-to-End Operational Independence**: The Quality Manager must be capable of executing the complete ISO 21001 quality assurance cycle without relying on secondary operational accounts (such as distributed unit Quality Officers or independent external Lead Auditors).
4. **Architectural Preservation**: University-wide multi-role capabilities (such as department-level quality officers, lead auditor assignments, and cross-faculty hierarchies) must be preserved in the underlying database schemas, EF Core models, and backend domain services, but streamlined or disabled in the V1 user interface so they do not introduce operational friction.

---

## 2. 10 Core Responsibilities of the Quality Manager in V1

The system has been analyzed against the Quality Manager's 10 mandated operational workflows:

| # | Operational Workflow | Current Implementation Status | V1 Pilot Alignment Analysis |
|---|---|:---:|---|
| **1** | **Managing Health Center Quality Operations** | **FULLY SUPPORTED** | Health Center organizational unit (`HEALTH_CENTER`, code `HC_01`) is seeded in PostgreSQL and accessible in the organizational units registry. |
| **2** | **Receiving Audit Reports** | **FULLY SUPPORTED** | Quality Manager accesses audit detail reports, timeline histories, and findings directly via `QualityManagerAuditDetails.tsx`. |
| **3** | **Managing Audit Cycles & Workflows** | **FULLY SUPPORTED** | Quality Manager schedules audits across cycles (`ScheduleAuditModal.tsx`), executes promotions (T-01: `PromoteAuditModal.tsx`), and initiates evidence collection (T-02: `StartEvidenceCollectionModal.tsx`). |
| **4** | **Uploading and Managing Evidence** | **ALIGNED / ACTION IDENTIFIED** | Backend API (`POST /api/v1/evidence/upload`) permits Quality Manager uploads. In the frontend (`EvidenceWorkspaceModal.tsx`), the upload button was restricted to unit-assigned officers; recommendations below ensure the Quality Manager can upload directly for the Health Center. |
| **5** | **Uploading Quality Policies & Documents** | **FULLY SUPPORTED** | Quality Manager creates and registers official quality policy documents via `CreateEvidenceDocumentModal.tsx` (`POST /api/v1/evidence/documents`). |
| **6** | **Reviewing Evidence & Audit Results** | **FULLY SUPPORTED** | Quality Manager reviews documents, downloads versions, verifies SHA-256 fingerprints, and tracks requirement mappings in `EvidenceWorkspaceModal.tsx`. |
| **7** | **Monitoring ISO 21001 Requirements** | **FULLY SUPPORTED** | ISO 21001 standards, clauses, and educational organization requirements are seeded in `scripts/add_iso_21001.sql` and mapped to evidence in `mapEvidenceRequirement`. |
| **8** | **Managing Nonconformities & CARs** | **FULLY SUPPORTED** | Dashboard displays open Corrective Action Requests (`openCars`), and lifecycle transitions track `CapPlanRequired` and `CorrectiveActions` states. |
| **9** | **Tracking Completion & Compliance** | **FULLY SUPPORTED** | Real-time PostgreSQL aggregation tracks audit lifecycle distributions (`Draft`, `Ready`, `EvidenceCollection`, `Assessment`, `QualityReview`, `Closed`). |
| **10**| **Managing Operational Records** | **FULLY SUPPORTED** | Immutable appointment lineage, task handover summaries, and workflow transitions preserve complete institutional traceability. |

---

## 3. Forensic Investigation of Implementation Conflicts

Each architectural component that differs from or extends beyond the single-user V1 pilot scope has been audited and classified:

### 3.1. Independent Quality Officer Workflows
- **Current Implementation**:
  - `QualityOfficersController.cs` and `App.tsx` (Tab 3: "Quality Officers & Handover") provide a 3-step appointment wizard, historical lineage drawer, and independent removal modal (ADR-12).
- **V1 Impact**:
  - In V1, there are no independent operational Quality Officers logging into the system; the Quality Manager manages the Health Center's quality operations directly.
- **Decision**: **RETAIN AS INTERNAL DOMAIN CAPABILITY & QUALITY MANAGER ADMINISTRATIVE OPERATION**.
  - *Justification*: The Quality Officer management capability is already restricted exclusively to the Quality Manager (`isQualityManager` guard). It allows the Quality Manager to record official university appointments, terminations, and task handovers for university governance records without creating independent login requirements. It is valuable institutional recordkeeping and must not be removed.

---

### 3.2. Lead Auditor Operational Accounts & Exclusivity
- **Current Implementation**:
  - Backend: `EvidenceController.cs` line 242 enforces `if (!caller.IsLeadAuditor)` on `PUT /api/v1/evidence/mappings/{id}/evaluation`.
  - Frontend: `EvaluateSufficiencyModal.tsx` carries the subtitle *"Exclusive to the assigned Lead Auditor"*.
- **V1 Impact**:
  - In the V1 pilot, there is no separate operational Lead Auditor account. Requiring a separate Lead Auditor login to evaluate evidence sufficiency would block the Quality Manager from closing out the pilot audit workflow.
- **Decision**: **CONVERT INTO QUALITY MANAGER OPERATION IN V1**.
  - *Recommendation*: Update `EvidenceController.cs` line 242 to allow `ROLE_QUALITY_MANAGER` in addition to `ROLE_LEAD_AUDITOR` for sufficiency evaluation (`if (!caller.IsLeadAuditor && !caller.IsQualityManager) return StatusCode(403, ...);`). This empowers the Quality Manager to evaluate and approve Health Center evidence during the pilot while preserving Lead Auditor authorization for future phases.

---

### 3.3. Evidence Upload UI Permission Guard
- **Current Implementation**:
  - Backend: `EvidenceController.cs` line 138 explicitly permits both:
    ```csharp
    if (!caller.IsQualityManager && !caller.IsQualityOfficer) return StatusCode(403, ...);
    ```
  - Frontend: `EvidenceWorkspaceModal.tsx` line 432 checked:
    ```tsx
    {isAssignedQualityOfficer && (
      <button onClick={() => openUploadForDocument()}>
    ```
- **V1 Impact**:
  - The UI unintentionally prevented the Quality Manager from uploading evidence because it checked `isAssignedQualityOfficer` instead of `(isAssignedQualityOfficer || isQualityManager)`.
- **Decision**: **CONVERT INTO QUALITY MANAGER OPERATION**.
  - *Recommendation*: Ensure `EvidenceWorkspaceModal.tsx` permits the Quality Manager to trigger `openUploadForDocument()` for the Health Center audit during `EvidenceCollection`.

---

### 3.4. Multi-Role Development Login
- **Current Implementation**:
  - `DevLoginModal.tsx` allowed switching between `qm.dev`, `qo.it`, and `auditor.lead`.
- **V1 Impact**:
  - Bypasses institutional authentication and introduces confusing multi-actor testing workflows.
- **Decision**: **REMOVED (DELETED)**.
  - *Action Taken*: `DevLoginModal.tsx` has been deleted from the repository. The application uses the dedicated `LoginPage.tsx` requiring Employee Number + Password.

---

### 3.5. Multi-Unit Organizational Hierarchy
- **Current Implementation**:
  - Database contains faculties, deanships, departments, and centers.
  - Frontend offers multi-unit filtering dropdowns and a full institutional hierarchy tab.
- **V1 Impact**:
  - In V1, the Health Center is the pilot unit. However, viewing the institutional hierarchy provides essential context for the university's governance structure.
- **Decision**: **RETAIN AS INTERNAL DOMAIN CAPABILITY**.
  - *Justification*: The Health Center is properly categorized as a `Center` unit. Filtering allows selecting the Health Center specifically, while the schema remains fully prepared for Phase 2 rollout across faculties.

---

## 4. V1 Alignment Strategy Matrix

| Component / Feature | Current State | Target V1 Disposition | Implementation Action |
|---|---|:---:|---|
| `LoginPage.tsx` | 4–6 digit employee authentication | **ACTIVE (V1)** | Retain as standard login screen. |
| `DevLoginModal.tsx` | Unreferenced development modal | **DELETED** | Removed from repository. |
| `HealthCenter` Unit Pilot | Seeded in DB (`HC_01`) | **ACTIVE (V1)** | Primary target for pilot audit cycles. |
| Quality Manager Dashboard | Real-time PostgreSQL KPIs | **ACTIVE (V1)** | Retain with live DB aggregation. |
| Evidence Workspace Modal | Document, version & mapping UI | **ACTIVE (V1)** | Ensure QM upload button visibility. |
| Sufficiency Evaluation | Backend restricted to Lead Auditor | **CONVERT (V1)** | Allow Quality Manager evaluation in pilot. |
| Quality Officer Lineage (ADR-12)| Handover wizard & removal modal | **RETAIN (V1)** | Managed exclusively by Quality Manager. |
| Multi-Unit Hierarchy | Seeded in DB & displayed in Tab 4 | **RETAIN (V1)** | Kept intact for architectural fidelity. |

---

## 5. Summary Conclusion

The repository's domain model, backend API, and frontend components strongly support the University Quality Manager's authoritative governance. No destructive pruning of valid domain relationships is required. The system cleanly fulfills the V1 pilot requirements for the Health Center while maintaining a solid foundation for future university-wide expansion.

