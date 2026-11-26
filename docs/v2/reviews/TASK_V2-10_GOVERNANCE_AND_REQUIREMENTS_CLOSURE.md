# TASK V2-10 — Governance, Role/Permission Matrix & Requirements Closure

**Date:** 2026-11-26  
**Branch:** `v2/planning`  
**Frozen V1 Baseline (`main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  

---

## 1. Reconciled V2 Requirements Baseline

| Req ID | Requirement Statement | Source | Implementation Location | Verification | Status |
|---|---|---|---|---|---|
| `REQ-V2-01` | Preserve V1 Quality Manager sole operational authority on V1 workflows & Health Center pilot compatibility | `V2_MASTER_SPECIFICATION.md`, `V2-ADR-008` | `QualityManagerAuthorizationGuard.cs`, `HealthCenterSubmissionsWorkspace.tsx` | `V1UiCompletion.test.tsx`, `07-*`, `Scenario_P`, `Scenario_U` | Implemented & Verified |
| `REQ-V2-02` | Support all 23 operational entities (`16` colleges + `7` admin/service) with dedicated workspaces, excluding 2 structural units (`ROOT`, `ACADEMIC_AFFAIRS`) | `V2-ADR-002`, `V2-ADR-011` | `entityWorkspaceRegistry.ts`, `V2EntityExperienceRegistry.cs` | `V209EntityWorkspaces.test.tsx`, `17-*`, `18-*` (23/23 browser) | Implemented & Verified |
| `REQ-V2-03` | Activate 8 institutional catalogue profiles (`39` domains, `72` questions, `83` evidence items) from verified PDF/JSON without inferring ISO clause hints or per-question derived links | `V2-ADR-003`, `V2_CATALOGUE_SOURCE_REGISTER.md` | `V2CatalogueImportService.cs`, `zu_university_internal_audit_catalogue_iso21001_2025.json` | `Stage6V2CatalogueImportAndActivationTests.cs` (`7/7`) | Implemented & Verified |
| `REQ-V2-04` | Complete bilingual Arabic/English support (`PROJECT_PRODUCED_UNRATIFIED` for V2 catalogue; RTL/LTR UI) | `TASK V2-10` Workstream A4 | `zu_university_internal_audit_catalogue_iso21001_2025.json`, `safeApiError.ts` | `Stage6`, `safeApiError.test.ts`, `04-rtl-ltr-visual.spec.ts`, `18-*` | Implemented & Verified |
| `REQ-V2-05` | Enforce strict server-side unit isolation & actor-role attribution (`ROLE_HEALTH_CENTER_REP` vs `ROLE_UNIT_REPRESENTATIVE`) | `V2-ADR-008`, `TASK V2-09.1/2/3` | `ResourceAuthorizationService.cs`, `SubmissionService.cs` | `V2InstitutionalAuthorizationMatrixTests.cs` (`Scenario_P`–`Y`), `18-*` | Implemented & Verified |
| `REQ-V2-06` | Freeze audit checklist & report snapshots at scope ratification / finalization; fail-closed JSON storage with WAL recovery | `V2-ADR-007`, `V2-ADR-012` | `FileSystemJsonStore.cs`, `JsonIntegrityValidator.cs`, `LegacyAuditChecklistBackfillService.cs` | `Stage2`–`Stage5` backend tests, `05-restart-persistence.spec.ts` | Implemented & Verified |
| `REQ-V2-07` | Keep AI optional, isolated, and advisory-only (`PROPOSED_BY_SYSTEM`, `AiServiceSettings.Enabled=false` in Production) | `V2-ADR-009` | `AiAdvisoryService.cs`, `ai-service/` | `ai-service/tests/`, `V1WorkflowAndAi.test.tsx` | Implemented & Verified |
| `REQ-V2-08` | Suppress raw backend error diagnostics in submission UI via strict allowlisted `errorCode` mapping | `TASK V2-09.3` Workstream C | `frontend/src/utils/safeApiError.ts`, `components/submissions/*.tsx` | `safeApiError.test.ts` (`7/7`), `V2091SubmissionAndErrorStates.test.tsx` | Implemented & Verified |

---

## 2. Role & Permission Matrix (Actual Implemented Roles)

Actual role identifiers in `QualityManagerAuthorizationGuard.cs` and `ResourceAuthorizationService.cs`:
- `ROLE_QUALITY_MANAGER` (University-wide Quality Director)
- `ROLE_LEAD_AUDITOR` (Assigned Lead Auditor)
- `ROLE_QUALITY_OFFICER` (Unit-scoped Quality Officer)
- `ROLE_HEALTH_CENTER_REP` (V1 Health Center Representative — single active assignment per `HEALTH_CENTER`)
- `ROLE_UNIT_REPRESENTATIVE` (V2 Operational Entity Representative — unit-scoped)

| Action Category | `ROLE_QUALITY_MANAGER` | `ROLE_LEAD_AUDITOR` | `ROLE_QUALITY_OFFICER` | `ROLE_HEALTH_CENTER_REP` | `ROLE_UNIT_REPRESENTATIVE` | Separation-of-Duties / Enforcement |
|---|---|---|---|---|---|---|
| Authentication / Session (`login`, `me`) | Allow | Allow | Allow | Allow | Allow | JWT + active `User.IsActive` & unrevoked `UserRoleAssignment` checked server-side |
| University Overview (`dashboard/v2/overview`) | Allow | Conditional (assigned audits) | Deny (`403`) | Deny (`403`) | Deny (`403`) | `QualityManagerAuthorizationGuard` |
| Entity Workspace & Guide (`/checklist/entities/{code}/guide`) | Allow (all 23) | Conditional (assigned audit unit) | Conditional (assigned unit) | Conditional (`HEALTH_CENTER` only; `403` others) | Conditional (assigned `unitCode` only; `403` others) | `ResourceAuthorizationService` + `ChecklistController` |
| Audit Creation & Scope Assignment | Allow | Deny | Deny | Deny | Deny | Quality Manager exclusive |
| Audit Execution / Checklist Assessment | Allow | Conditional (assigned Lead Auditor) | Read-only | Deny | Deny | SoD: Unit reps cannot assess their own audits |
| Submission Request Creation & Review (`start-review`, `return`, `accept`) | Allow | Deny | Deny | Deny | Deny | `SubmissionService` + `[Authorize(Roles = QualityManagerRole)]` |
| Submission Draft Save, Upload, Delete Attachment, Submit | Deny (rep-only) | Deny | Deny | Conditional (`HEALTH_CENTER` draft only) | Conditional (own unit draft only) | `SubmissionService.ResolveSubmissionActorRoleAsync` rejects ambiguous dual-role (`Scenario_S`, `Scenario_Y`) & revoked/inactive (`Scenario_X`, `Scenario_X2`) |
| Attachment Download | Allow | Conditional (assigned) | Conditional (assigned unit) | Conditional (`HEALTH_CENTER` only) | Conditional (own unit only) | Cross-unit returns `403` (`18-*`) |
| Evidence Promotion (`promote-evidence`) | Allow | Deny | Deny | Deny | Deny | Quality Manager exclusive; requires security scan pass |
| Findings, CAP & Verification | Allow | Conditional (assigned) | Read-only / Unit-scoped | Deny | Deny | `QualityManagerAuthorizationGuard` |
| Official Report Generation & Finalization | Allow | Conditional (draft/review) | Deny | Deny | Deny | Finalized snapshot immutable (`Stage4`) |
| V2 Catalogue Import & Backfill (`v2-import/*`, `backfill/*`) | Allow | Deny | Deny | Deny | Deny | Requires explicit QM approval + dry-run fingerprint |
| Rep & Officer Lifecycle (`/unit-representatives/*`, `/health-center-rep/*`) | Allow | Deny | Deny | Deny | Deny | Quality Manager exclusive; preserves audit history |
| Cross-Entity Access | Allow (governed) | Deny outside assignment | Deny outside unit | Deny (`403`) | Deny (`403`) | Verified across all 23 entities in `18-*` |

---

## 3. Ownership & Verification Matrix (8 Profiles / 23 Entities)

- **Catalogue Ownership:** The Quality Manager (`ROLE_QUALITY_MANAGER`) owns institutional catalogue import, activation, and translation governance; formal university ratification remains university-owned (`institutional_ratification_reference: null`).
- **Profile Mapping (`8` Profiles -> `23` Operational Entities):**
  - `COLLEGES` (`13` domains / `32` questions / `36` evidence): `FAC_SHARIA`, `FAC_ARTS`, `FAC_ECON_ADMIN`, `FAC_EDU`, `FAC_LAW`, `FAC_ARTS_DESIGN`, `FAC_MEDIA`, `FAC_DENTISTRY`, `FAC_PHARMACY`, `FAC_NURSING`, `FAC_ALLIED_MEDICAL`, `FAC_SCIENCE`, `FAC_IT`, `FAC_TECH_ENG`, `FAC_GRADUATE_STUDIES`, `FAC_TECHNICAL_COLLEGE` (`16` distinct workspaces; each verified in `V209EntityWorkspaces.test.tsx`, `17-*`, `18-*`).
  - `HEALTH_CENTER` (`13` / `31` / `36`): V1 + V2 compatible (`07-*`, `17-*`, `18-*`, `Scenario_U`, `Scenario_Y`).
  - `LIBRARY` (`13` / `31` / `35`): `16-*`, `17-*`, `18-*`, `Scenario_W`.
  - `COMPUTER_CENTER` (`12` / `30` / `34`): `14-*`, `17-*`, `18-*`.
  - `ADMISSIONS_REGISTRATION` (`13` / `30` / `36`): `14-*`, `17-*`, `18-*`.
  - `PROCUREMENT` (`13` / `30` / `36`): `14-*`, `16-*`, `17-*`, `18-*`.
  - `SCIENTIFIC_RESEARCH` (`13` / `29` / `34`): `14-*`, `17-*`, `18-*`.
  - `PRESIDENCY_DIWAN` (`12` / `27` / `32`): `14-*`, `17-*`, `18-*`.
