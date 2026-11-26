# TASK V2-04 — Multi-Entity Operational Workflow Enablement Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Working Branch:** `v2/planning`  
**Starting Commit:** `2e35c941bf9fd59da6ddbb8c8dc01dbbe4a680c8`  
**Latest Code Commit (before this report):** `6550aa6`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

---

## 1. Acceptance Verdict

**Verdict:** **`PARTIALLY COMPLETE — SPECIFIC GATES REMAIN`**

All eight institutional entities (`HEALTH_CENTER`, `COLLEGES` via distinct `FAC_IT`/`FAC_NURSING`/`FAC_PHARMACY` units, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`) now have **real, server-side operational audit lifecycles, unit-scoped submissions, evidence management, entity-specific checklists, findings/CAP, policies, and reports**, verified by **751 / 751 passing backend tests**, **83 / 83 passing frontend Vitest tests**, **0 lint errors**, clean **TypeScript + Vite build**, and live Chromium E2E (`10-v2-multi-entity-operational.spec.ts`).

The following specific gates remain before unconditional `READY FOR FINAL ACCEPTANCE`:
1. **Live AI Environment Unavailable:** `09-ai-multi-agent-e2e.spec.ts` (3 tests) and 2 live-Ollama pytest probes require an active `ai-service` + Ollama (`qwen3:4b-instruct`) runtime, which is offline in this environment.
2. **Full Browser E2E Suite Re-run & V1-Era Non-Pilot Spec Alignment:** Live Chromium E2E verified `10-v2-multi-entity-operational.spec.ts` (`1/1` passed), while V1-era specs (`01-auth-and-governance.spec.ts:331` and `08-urgent-review-workflow.spec.ts:76`, which still assert `FAC_IT` is V1 Read-Only/excluded) were not re-run after V2-04 enabled `FAC_IT` as an operational `COLLEGES` entity.
3. **University-Owned External Dependencies:** Institutional IAM/SSO (`V2-ADR-004`), authoritative malware scanner (`V2-ADR-005`), production hosting/DR (`V2-ADR-006`), and external reference/calibration PDF corpora (`@pytest.mark.external_fixtures`).

---

## 2. Phase 0 Forensic Findings Summary

Full Phase 0 inventory documented prior to any code edits in [TASK_V2-04_PHASE0_FORENSIC_INVENTORY_AND_PLAN.md](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-04_PHASE0_FORENSIC_INVENTORY_AND_PLAN.md):
- **Class 1 (Legitimate V1 compatibility boundaries — preserved):** `HealthCenterRepService.cs`, `ROLE_HEALTH_CENTER_REP` -> `HEALTH_CENTER` strict binding in `ResourceAuthorizationService.cs` & `JsonIntegrityValidator.cs`.
- **Class 2 (V2 implementation restrictions — redesigned):** `V1PilotUnitCode = "HEALTH_CENTER"` hard-blocks across `AuditService.cs` (6 sites), `SubmissionService.cs` (5 sites), `EvidenceService.cs` (6 sites), `CapService.cs` (2 sites), `PolicyService.cs` (2 sites), `AiAnalysisService.cs` (2 sites), `InstitutionalChecklistService.cs` (2 sites), `JsonIntegrityValidator.cs` (2 sites), `SubmissionsController.cs`, and frontend modals/views.
- **Class 3 (Seed/structural mismatch — resolved):** Only 6 `OrganizationalUnits` existed in `zu_iso_db.dump` (`PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`); the 6 administrative/support V2 units were missing, and colleges existed as 3 separate `Faculty` units rather than a single `COLLEGES` unit.
- **Class 4 (Undocumented defaults — removed/resolved):** Silent `?? "HEALTH_CENTER"` fallbacks in `InstitutionalChecklistService.cs` (`L174`, `L855`), `PolicyService.ResolvePilotUnitAsync` (`L764`), and `AiAnalysisService.FastApiAnalyzeAuditRequest.EntityCode` (`L334`).

---

## 3. Architectural Changes Implemented

### 3.1 Entity Scoping & V2 Unit Seeding
- Added [EntityScopeResolver.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Compliance/EntityScopeResolver.cs):
  - Maps operational units (`HEALTH_CENTER`, `COLLEGES`, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`, plus `UnitType == "Faculty" | "College"` -> `"COLLEGES"` profile) while keeping per-unit `OrganizationalUnit.Id` isolation.
  - Rejects unsupported/inactive structural units (`PRESIDENCY`, `DEAN_QUALITY`, unknown codes) with `403 ScopeViolation`.
- Idempotently seeds the 6 V2 administrative/support units (`LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`) under `PRESIDENCY` in `Program.cs`, `FileSystemJsonStore.cs`, and `TestWebApplicationFactory.cs` without altering `PostgreSqlToJsonMigrationService.cs` dump round-trip fidelity.

### 3.2 Generalized Authorization & Unit Representative Support
- Added `CallerAccessContext.UnitRepRole` (`"ROLE_UNIT_REPRESENTATIVE"`), `IsUnitRepresentative`, and `IResourceAuthorizationService.AuthorizeUnitSubmissionAsync(...)` in [ResourceAuthorizationService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Security/ResourceAuthorizationService.cs).
- Preserved strict V1 binding: `ROLE_HEALTH_CENTER_REP` remains exclusively valid when assigned to `HEALTH_CENTER`, while `ROLE_UNIT_REPRESENTATIVE` supports any operational V2 entity/college scoped strictly to its assigned `OrganizationalUnitId`.
- Updated `SubmissionsController.cs` to authorize `ROLE_HEALTH_CENTER_REP,ROLE_UNIT_REPRESENTATIVE` on rep endpoints.

### 3.3 Operational Services & Storage Validator
- Replaced `V1PilotUnitCode` hard-blocks with `EntityScopeResolver.IsOperationalUnit(...)` and `EntityScopeResolver.ResolveCatalogueProfileCode(...)` across `AuditService.cs`, `SubmissionService.cs`, `EvidenceService.cs`, `CapService.cs`, `PolicyService.cs`, `AiAnalysisService.cs`, `InstitutionalChecklistService.cs`, and `JsonIntegrityValidator.cs` (`QualityPolicies` and `UnitSubmissionRequests`).
- Removed silent `?? "HEALTH_CENTER"` fallbacks in `InstitutionalChecklistService.GetAuditChecklistWorkspaceAsync`, `UpdateAuthorizationGateAsync`, `PolicyService.ResolvePilotUnitAsync`, and `AiAnalysisService.FastApiAnalyzeAuditRequest`.

### 3.4 Frontend Operational Enablement & Per-College Workspaces
- Added `resolveEntityExperienceCode` and `isOperationalEntityUnit` in [entityExperiences.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/entityExperiences.ts).
- Removed `HEALTH_CENTER` mutability locks across `QualityManagerAuditList.tsx`, `ScheduleAuditModal.tsx`, `AuditScopeModal.tsx`, `AuditChecklistModal.tsx`, `AuditFindingsCapModal.tsx`, and `AuditReportModal.tsx`.
- Added `ROLE_UNIT_REPRESENTATIVE` recognition and `V2EntityWorkspace` operational wiring in `App.tsx`.
- Upgraded [V2EntityWorkspace.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/V2EntityWorkspace.tsx) with a **distinct per-college workspace selector** (`FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`) under `COLLEGES`, unit-isolated audit lists, `"Schedule Audit for Entity"`, and direct modal action buttons (`Promote`, `Collect`, `Transition`, `Scope`, `Checklist`, `Evidence`, `Findings/CAP`, `AI Review`, `Report`).

---

## 4. Test Commands & Actual Results

| Suite | Command | Result |
| :--- | :--- | :--- |
| **Backend Full Suite** | `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal` | **751 passed, 0 failed, 0 skipped** (`3 m 41 s`) |
| **Frontend Build** | `npm run build` (`tsc -b && vite build`) | **Succeeded** (`1.15s`, `2064` modules) |
| **Frontend Lint** | `npm run lint` (`oxlint`) | **0 errors**, `48` warnings (`57` files) |
| **Frontend Unit/UI** | `npx vitest run` | **14 files passed, 83 tests passed** (`12.54s`) |
| **Live Playwright V2 E2E** | `npx playwright test tests/10-v2-multi-entity-operational.spec.ts --reporter=list` | **1 passed (16.5s)** (isolated backend `127.0.0.1:5299` + Vite `127.0.0.1:5174`) |
| **AI Service (from V2-03)** | `.\.venv\Scripts\python.exe -m pytest` | **217 passed, 2 skipped (offline Ollama), 2 deselected (`external_fixtures`)** |

---

## 5. Exact Files Changed in TASK V2-04

- **Docs:** `docs/v2/reviews/TASK_V2-04_PHASE0_FORENSIC_INVENTORY_AND_PLAN.md`, `docs/v2/reviews/TASK_V2-04_MULTI_ENTITY_OPERATIONAL_WORKFLOW_ENABLEMENT_REPORT.md`
- **Backend Production:** `EntityScopeResolver.cs` (new), `Program.cs`, `FileSystemJsonStore.cs`, `JsonIntegrityValidator.cs`, `ResourceAuthorizationService.cs`, `SubmissionsController.cs`, `AuditService.cs`, `SubmissionService.cs`, `EvidenceService.cs`, `CapService.cs`, `PolicyService.cs`, `AiAnalysisService.cs`, `InstitutionalChecklistService.cs`
- **Backend Tests:** `V2MultiEntityOperationalWorkflowTests.cs` (new), `TestWebApplicationFactory.cs`, `AuditTransitionTests.cs`, `AuditSchedulingTests.cs`, `AuditCyclesAndHierarchyTests.cs`, `P2BSubmissionWorkflowTests.cs`, `Rem05SecurityAndScopingTests.cs`, `Stage3ServiceEnforcementAndControllerMappingTests.cs`
- **Frontend:** `entityExperiences.ts`, `V2EntityWorkspace.tsx`, `App.tsx`, `QualityManagerAuditList.tsx`, `ScheduleAuditModal.tsx`, `AuditScopeModal.tsx`, `AuditChecklistModal.tsx`, `AuditFindingsCapModal.tsx`, `AuditReportModal.tsx`
- **E2E:** `e2e/tests/10-v2-multi-entity-operational.spec.ts` (new)
