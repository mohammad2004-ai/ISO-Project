# Quality Manager (`ROLE_QUALITY_MANAGER`) V1 Governance & Lead Auditor Verification

**Scope Audited:** Backend API Controllers/Services, PostgreSQL Migration Constraints/Triggers, and React Quality Manager UI  
**Governance Mandate Under Test:** `ROLE_QUALITY_MANAGER` is the sole V1 operational user; `HEALTH_CENTER` is the sole operational pilot unit.

---

## 1. V1 Operational Role Enforcement (`ROLE_QUALITY_MANAGER`)

Direct source inspection confirms strict single-role operational write control across all V1 modules:

| Module | Backend Enforcement (`Controller` & `Service`) | Frontend UI Enforcement |
|---|---|---|
| **Audit Scheduling, Scope, Findings, Transitions, Standards** | `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` on `CreateAudit`, `TransitionAudit`, `AssignLeadAuditor`, `UpsertAuditScope`, `AuthorizeScopeExemption`, `RatifyAuditScope`, `LogAuditFinding` ([AuditsController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L120-L494)) and `RatifyStandardCatalog` ([StandardsController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/StandardsController.cs#L79)). `QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync` verifies both role and active user flag. | `isQualityManager` gates Schedule, Promote (`Draft -> Ready`), T-02..T-10 transitions, Scope, Findings, Catalog Ratification (`App.tsx`, `QualityManagerAuditList.tsx`, `StandardsCatalogView.tsx`). |
| **Evidence Management & Mapping** | `CreateDocument`, `UploadVersionAsync`, `MapRequirementAsync`, `Evaluate` strictly require `isQualityManager` ([EvidenceController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L68); [EvidenceService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L249-L252,L567-L570)). Machine scan endpoint (`RecordSecurityScanResult`) rejects human `employee_number` tokens and requires `UniversityScannerAuth` + `ROLE_SECURITY_SCANNER_SERVICE` ([EvidenceController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L403-L459)). | Evidence Workspace write actions operate under QM session only. |
| **Corrective Action Plans (CAP)** | `SubmitEvent` and `RebuildProjection` carry `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` ([CapController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/CapController.cs#L25,L54)) and `CapService.AuthorizeEventActor` checks `ROLE_QUALITY_MANAGER` on all 7 CAP event types ([CapService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/CapService.cs#L1211-L1229)). DB trigger in `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` also enforces active `ROLE_QUALITY_MANAGER`. | Finding & CAP ledger drawer accessible to QM for `HEALTH_CENTER`. |
| **Quality Policies Registry** | `CreatePolicy`, `UpdatePolicy`, `CreateVersion`, `UploadDocument`, `LinkRequirements`, `LinkAudit`, `ArchivePolicy` enforce `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` ([PoliciesController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/PoliciesController.cs#L79)). | Policy creation, file upload, and linking UI restricted to QM (`HEALTH_CENTER` unit locked). |
| **Official 10-Section Reports** | `Finalize` requires `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` ([AuditReportsController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditReportsController.cs)). Report generation preserves QM editorial authority and auditor attribution rules. | Report preview, finalize, and PDF/DOCX export controls available to QM. |
| **AI Advisory Analysis (`DEV-06-A`)** | Entire `AiAdvisoryController` has class-level `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` ([AiAdvisoryController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AiAdvisoryController.cs#L15)). AI outputs remain strictly advisory drafts without lifecycle authority. | Existing `AI استشاري` button limited to QM on `HEALTH_CENTER` (`QualityManagerAuditList.tsx:380`). |
| **Quality Officers Governance** | `GetCandidates`, `AppointOfficer`, remove/handover actions enforce `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` ([QualityOfficersController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/QualityOfficersController.cs#L74-L83)). | Officer governance controls restricted to QM. |

---

## 2. V1 Pilot Unit Isolation (`HEALTH_CENTER` Only)

- **Backend & DB Enforcement:** `AuditService` scope/transition/finding/report methods, `EvidenceService` upload/map methods (`L255-260`, `L552-559`), `CapService` CAP event ingestion (`L364-379` + `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` `CAP_ORGANIZATIONAL_SCOPE_VIOLATION`), `PolicyService` (`ResolvePilotUnitAsync`), and DB constraint `chk_quality_policies_unit_v1` ([DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql#L50)) all restrict operational V1 writes strictly to `HEALTH_CENTER`.
- **UI Enforcement:** `App.tsx`, `ScheduleAuditModal.tsx`, and `QualityManagerAuditList.tsx` render clear read-only V1 scope indicators (`للعرض فقط V1` / read-only banner) for non-pilot units such as `FAC_IT`, keeping write controls focused exclusively on `HEALTH_CENTER`.

---

## 3. Critical Lead Auditor Verification (T-01 / T-02 / T-03 Prerequisite)

### Verified Code Behavior
1. **Mandatory `LeadAuditorUserId` on Audit Promotion & Execution ([AuditService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L816-L893)):**
   - **T-01 (`Draft -> Ready`):** Throws `TransitionValidationException(AuditTransitionErrorCodes.LeadAuditorRequired)` if `leadAuditorUserId == null` or the referenced user does not exist or has `IsActive == false`.
   - **T-02 (`Ready -> EvidenceCollection`):** Repeats the same non-null active `leadAuditorUserId` check.
   - **T-03 (`EvidenceCollection -> Assessment`):** Repeats the same non-null active `leadAuditorUserId` check.
2. **UI Enforcement ([PromoteAuditModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/modals/PromoteAuditModal.tsx#L91-L92,L335-L376)):**
   - Computes `hasLeadAuditor = Boolean(localLeadId || audit.leadAuditorUserId)`. When absent, disables promotion (`canProceed`) and renders an **inline Lead Auditor assignment dropdown + button** inside the modal.
3. **No Separate Operational Login or `ROLE_LEAD_AUDITOR` Required in Code:**
   - `AuditService.AssignLeadAuditorAsync` (`L305-L353`) and `ValidateTransitionRulesAsync` (`L816-L893`) check **only** `_db.Users.FindAsync(leadAuditorUserId.Value)` and `user.IsActive`. They do **not** require `ROLE_LEAD_AUDITOR` in `UserRoleAssignments`, and do **not** forbid `leadAuditorUserId == callerUserId` (the logged-in Quality Manager assigning themselves).
   - `QualityOfficerService.GetCandidatesAsync` ([QualityOfficerService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/QualityOfficerService.cs#L127-L141)) returns `_db.Users.Where(u => u.IsActive)` — all active user records, including the Quality Manager themselves.
   - `ScheduleAuditModal` (`App.tsx:396`) pre-populates `schedAuditorId` with `candidates[0].id` when creating an audit, though leaving it empty at `Draft` creation is allowed and resolved inline during `PromoteAuditModal`.

### Governance Assessment & Institutional Decision Point
- **Software Operational Compatibility:** Because `ROLE_QUALITY_MANAGER` can select any active user record inline (including their own user record if desired in a single-operator pilot), the Quality Manager does **not** need a second login session or separate Lead Auditor operational account to execute T-01, T-02, or T-03.
- **Institutional Governance Clarification Required (No Silent Modification Made):**
  - If Zarqa University operates the live pilot strictly with **one user (`ROLE_QUALITY_MANAGER`)**, assigning `leadAuditorUserId = QM user` satisfies the DB schema FK (`audits.lead_auditor_user_id REFERENCES users(id)`) and enables full lifecycle operation — **provided** the Quality Assurance Deanship formally waives strict ISO 19011 auditor independence for the V1 single-operator pilot (or documents who served as field auditor in the official report's `AuditorSignOffName`).
  - Conversely, if Zarqa University insists that `lead_auditor_user_id` must name a **distinct non-QM Lead Auditor** (recorded in audit metadata and the official report header while `ROLE_QUALITY_MANAGER` still performs all system actions in V1), then a second active university user record must exist in `users` (e.g., seeded university auditor identity), **not** synthetic `auditor.lead`.
  - Per project rules, auditor independence and role rules were **left strictly unmodified**.

