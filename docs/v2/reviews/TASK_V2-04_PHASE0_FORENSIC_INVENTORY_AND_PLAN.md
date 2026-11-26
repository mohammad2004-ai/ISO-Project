# TASK V2-04 — Phase 0 Forensic Inventory & Implementation Plan

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting Commit:** `2e35c941bf9fd59da6ddbb8c8dc01dbbe4a680c8`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  

---

## 1. Classification Key

Every entity restriction discovered during Phase 0 is classified into one of four categories:
1. **Legitimate V1 compatibility boundary** — explicit V1-only construct to preserve without breaking V1 contracts.
2. **V2 implementation restriction to redesign** — hard-coded `HEALTH_CENTER` / `V1PilotUnitCode` block preventing the 8 V2 entities from operating.
3. **Security or data-integrity control to preserve** — tenant/unit isolation, ownership, fail-closed scan, or snapshot integrity guard that must be preserved and generalized across all 8 entities.
4. **Undocumented assumption requiring investigation** — silent `?? "HEALTH_CENTER"` fallback or hard-coded DTO default.

---

## 2. Backend Service-Level Entity Restrictions Inventory

| Component | Exact Location(s) | Restriction / Behavior | Classification |
| :--- | :--- | :--- | :---: |
| `QualityManagerAuthorizationGuard.cs` | `L25` | `public const string V1PilotUnitCode = "HEALTH_CENTER";` | **2** |
| `AuditService.cs` | `L150–153`, `L806–816`, `L1432–1434`, `L1877–1879`, `L1988–1990`, `L2046–2048` | `CreateAuditAsync`, `ValidateTransitionRulesAsync`, `LogAuditFindingAsync`, `UpsertAuditScopeClassificationsAsync`, `AuthorizeScopeExemptionAsync`, `RatifyAuditScopeAsync` hard-block any unit != `HEALTH_CENTER` with `ScopeViolation` (403). | **2** |
| `SubmissionService.cs` | `L59`, `L108–109`, `L156–161`, `L219–243`, `L1462–1475`, `L1521` | Filters audits/requests to `V1PilotUnitCode`, hard-codes `UnitCode = V1PilotUnitCode`, and delegates to `AuthorizeHealthCenterSubmissionAsync`. | **2** (V1 filter) & **3** (`OrganizationalUnitId == callerUnitId` tenant isolation) |
| `EvidenceService.cs` | `L66–71`, `L456–462`, `L733–739`, `L875–881`, `L1037–1043`, `L1175–1181` | `CreateDocumentAsync`, `UploadVersionAsync`, `MapRequirementAsync`, `EvaluateSufficiencyAsync`, `SupersedeVersionAsync`, `RevokeVersionAsync` hard-block any unit != `HEALTH_CENTER`. | **2** |
| `CapService.cs` | `L369–383`, `L814–821` | `SubmitEventAsync` and `RebuildProjectionAsync` hard-block any audit unit != `HEALTH_CENTER`. | **2** |
| `PolicyService.cs` | `L666–668`, `L764–783` | `LinkPolicyAuditAsync` blocks != `HEALTH_CENTER`; `ResolvePilotUnitAsync` silently defaults `null` to `HEALTH_CENTER` and rejects others. | **2** & **4** |
| `AiAnalysisService.cs` | `L334`, `L1211–1215`, `L1671–1675` | `FastApiAnalyzeAuditRequest.EntityCode = "HEALTH_CENTER"` default; `RunAdvisoryAnalysisAsync` and `RecordQmDecisionAsync` hard-block != `HEALTH_CENTER`. | **4** (`L334`) & **2** (`L1211`, `L1671`) |
| `HealthCenterRepService.cs` | `L60–68`, `L251`, `L352`, `L455`, `L490`, `L521–555` | Explicitly scoped to `ROLE_HEALTH_CENTER_REP` and `HEALTH_CENTER`. | **1** (preserve for V1; add generalized unit-rep support for V2) |
| `InstitutionalChecklistService.cs` | `L86–88`, `L174`, `L554–556`, `L855`, `L1650–1652` | Silent `?? "HEALTH_CENTER"` fallbacks (`L86–88`, `L174`, `L855`); `LinkEvidenceToSlotAsync` (`L554–556`) and `EnsureEditablePilotAuditAsync` (`L1650–1652`) hard-block != `HEALTH_CENTER`. | **4** (silent defaults), **2** (`L1650`), **3** (cross-unit evidence guard `L554` -> generalize to `evDoc.OrganizationalUnitId == audit.OrganizationalUnitId`) |

---

## 3. Domain Model, `OrganizationalUnits` Seed & Controller Findings

### 3.1 Critical `OrganizationalUnits` Seed Gap (Class 3)
- `IsoDbContext.cs`, `FileSystemJsonStore.cs` (`L189–254`, `L336–351`), and `PostgreSqlToJsonMigrationService.cs` (`L279–340`) do **not** seed V2 `OrganizationalUnits`.
- Only **6** units exist from `zu_iso_db.dump`: `PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, and `HEALTH_CENTER`.
- **Missing V2 unit records:** `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN` (plus `COLLEGES` profile mapping).
- **Colleges structure:** Colleges exist as **3 separate `UnitType = "Faculty"` units** (`FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`) under `PRESIDENCY`, NOT as a single `COLLEGES` unit.
  - **Design rule:** Do NOT invent new college names/hierarchies beyond the existing approved `Faculty` units (`FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`) and any `UnitType == "Faculty"` units present in `OrganizationalUnits`. Map `UnitType == "Faculty"` -> catalogue profile `"COLLEGES"` (`13/32/36`), while isolating operational data (`Audits`, `Submissions`, `Evidence`, `Findings`, `CAP`, `Policies`, `Reports`) strictly by each college's individual `OrganizationalUnitId`.

### 3.2 Checklist & Catalogue Resolution
- `InstitutionalAuditDomain.ApplicableUnitCode` and `V2CatalogueImportService` already store/import all 8 entity profiles (`39` domains, `72` questions, `83` evidence items) keyed by the 8 V2 entity codes.
- `Audit.InstitutionalChecklistId` snapshots the active checklist at audit creation (`AuditService.cs:270`), and `InstitutionalChecklistService` filters domains by `DomainScope == "Shared" || ApplicableUnitCode == resolvedProfileCode`.

### 3.3 Controllers
- `AuditsController`, `EvidenceController`, `CapController`, `AiAdvisoryController`: rely on `ROLE_QUALITY_MANAGER` / operational role checks without unit-level checks; service layer enforced `HEALTH_CENTER`.
- `SubmissionsController`: `[Authorize(Roles = CallerAccessContext.HealthCenterRepRole)]` restricts rep endpoints to `ROLE_HEALTH_CENTER_REP` only (must expand to include `ROLE_UNIT_REPRESENTATIVE` with strict `OrganizationalUnitId` matching).
- `PoliciesController`, `OrganizationController`, `QualityOfficersController`, `InstitutionalChecklistController` (`entities/{unitCode}/guide`): already use `_authz.GetAllowedUnitCodesAsync` / `GetAllowedUnitIdsAsync` for non-QM roles.

---

## 4. Frontend & E2E Findings

- `App.tsx` (`L415–418`, `L605–642`, `L825–851`, `L987–1045`, `L1341–1427`): hardcodes `isOperationalV1User = isQualityManager || isPureHealthCenterRep` and `isPilot = unit.code === 'HEALTH_CENTER'`.
- `QualityManagerAuditList.tsx` (`L274–279`, `L366–417`), `AuditScopeModal.tsx` (`L56–59`), `AuditChecklistModal.tsx` (`L78`, `L111`, `L176–177`), `AuditFindingsCapModal.tsx` (`L117–118`), `AuditReportModal.tsx` (`L117`, `L742`): hardcode `HEALTH_CENTER` mutability locks.
- `PolicyManagerView.tsx` (`L53`, `L130`, `L258`, `L354`) & `StandardsCatalogView.tsx` (`L46`): hardcode `'HEALTH_CENTER'`.
- `V2EntityWorkspace.tsx` (`frontend/src/entities/V2EntityWorkspace.tsx`): currently a read-only catalogue + QM dry-run viewer disconnected from audits, colleges (`FAC_*`), and operational modals.

---

## 5. Controlled Implementation Plan (Stages 1–9)

1. **Stage 1 — Entity-Scoped Domain & Seed Model (`EntityScopeResolver` + V2 Unit Seeding):**
   - Introduce `EntityScopeResolver` mapping `OrganizationalUnit` -> `(IsOperationalV2Entity, CatalogueProfileCode)`:
     - Supported operational entities: `HEALTH_CENTER`, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`, `COLLEGES`, and any unit with `UnitType == "Faculty"` (resolving its catalogue profile to `"COLLEGES"` while keeping `OrganizationalUnitId` isolated per college).
     - Unsupported units (`PRESIDENCY`, `DEAN_QUALITY`, unknown/inactive codes) continue to fail closed with `403 ScopeViolation`.
   - Seed the missing 6 V2 administrative/support units (`LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`) idempotently on store initialization if absent (preserving existing `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`, `PRESIDENCY`, `DEAN_QUALITY`).
2. **Stage 2 — Generalized Authorization & Unit Representative Support:**
   - Support `ROLE_UNIT_REPRESENTATIVE` alongside `ROLE_HEALTH_CENTER_REP` in `CallerAccessContext`, `ResourceAuthorizationService`, `SubmissionsController`, and `SubmissionService` with strict `OrganizationalUnitId` ownership checks.
   - Preserve `HealthCenterRepService` & `ROLE_HEALTH_CENTER_REP` V1 compatibility untouched.
3. **Stage 3 — Remove `HEALTH_CENTER` Hard-Blocks in Operational Services:**
   - Update `AuditService`, `SubmissionService`, `EvidenceService`, `CapService`, `PolicyService`, `InstitutionalChecklistService`, and `AiAnalysisService` to use `EntityScopeResolver` + cross-unit `OrganizationalUnitId` isolation (`evDoc.OrganizationalUnitId == audit.OrganizationalUnitId`, `submission.OrganizationalUnitId == audit.OrganizationalUnitId`, etc.) and remove silent `?? "HEALTH_CENTER"` fallbacks.
   - Ensure `AuditService.CreateAuditAsync` binds to a checklist containing the entity's domains (auto-activating/supporting V2 `2.0` when needed or binding cleanly).
4. **Stage 4 — Backend Unit, Integration & Cross-Entity Isolation Tests:**
   - Update V1-only `FAC_IT` negative assertions where `FAC_IT` is now an operational `COLLEGES` unit (preserving `403 ScopeViolation` assertions against `PRESIDENCY`/`DEAN_QUALITY`), and add comprehensive tests covering all 8 entities + per-college isolation (`FAC_IT` vs `FAC_NURSING` vs `FAC_PHARMACY`), cross-entity read/write/evidence/submission/report denial, invalid/missing entity scope, and 15 synthetic users.
5. **Stage 5 — Frontend Operational Enablement & Per-College Workspaces:**
   - Replace `HEALTH_CENTER` mutability locks with `isOperationalEntityCode` / unit-type awareness across `App.tsx`, `QualityManagerAuditList.tsx`, `ScheduleAuditModal.tsx`, `AuditScopeModal.tsx`, `AuditChecklistModal.tsx`, `AuditFindingsCapModal.tsx`, `AuditReportModal.tsx`, `PolicyManagerView.tsx`, and `StandardsCatalogView.tsx`.
   - Enable `ROLE_UNIT_REPRESENTATIVE` portal in `App.tsx` + generalized `UnitSubmissionsWorkspace`.
   - Wire `V2EntityWorkspace.tsx` to real audits, scheduling, and operational modals, including distinct per-college workspace selector (`FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`) under `COLLEGES`.
6. **Stage 6 — Frontend Vitest, Live Playwright E2E for All 8 Entities & Final Acceptance Report (`docs/v2/reviews/TASK_V2-04_MULTI_ENTITY_OPERATIONAL_WORKFLOW_ENABLEMENT_REPORT.md`).**
