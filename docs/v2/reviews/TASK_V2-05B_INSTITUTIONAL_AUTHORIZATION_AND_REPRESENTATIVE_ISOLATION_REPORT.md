# TASK V2-05-B — Institutional Authorization & Representative Isolation Report

**Task:** `TASK V2-05-B` (integrated into `TASK V2-05`)  
**Branch:** `v2/planning`  
**Starting Commit:** `effc002` (`effc002f897767f43afde8277e4d02cb19d9485b`)  
**Frozen V1 Baseline (`main` & `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  
**Verdict:** **COMPLETE FOR V2-05-B MANDATORY GATES** (`757/757` backend tests, `86/86` frontend Vitest tests across `15` files, `0` TS errors, `5/5` live Playwright V2 E2E specs passing with all 16 synthetic college reps verified).

---

## 1. Existing Authorization Forensic Findings

1. **Missing University-Wide Representative Lifecycle API & UI:**
   - `/api/v1/health-center-rep` (`HealthCenterRepController` / `HealthCenterRepService`) exclusively managed `ROLE_HEALTH_CENTER_REP` on `HEALTH_CENTER`. There was no endpoint or QM UI to assign, replace, revoke, or view history for `ROLE_UNIT_REPRESENTATIVE` across the 16 colleges and 6 other service/admin entities.
2. **Multi-Explicit-Assignment Inconsistency in `SubmissionService.cs`:**
   - `GetSubmissionsAsync`, `GetSubmissionDetailAsync`, and `GetDashboardSubmissionSummaryAsync` filtered using a single `resolvedUnitId` (`repAssignments[0]`) when `unitId` was omitted, rather than `caller.ActiveUnitIds` + `r.OrganizationalUnit.IsActive`.
3. **Frontend Representative Display Bugs Caught by Live E2E:**
   - `App.tsx` header badge fell through to `"مسؤول جودة — خارج نطاق V1"` for `ROLE_UNIT_REPRESENTATIVE` accounts.
   - `HealthCenterRequirementsGuide.tsx` displayed hardcoded `HEALTH_CENTER` badge text even when rendering a college rep's guide (`FAC_ARTS`).

---

## 2. Assignment Lifecycle Design

Implemented via `IUnitRepresentativeService` / `UnitRepresentativeService` and `UnitRepresentativesController` (`/api/v1/unit-representatives`, `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]`):
- **Assign (`POST /api/v1/unit-representatives/assign`):** Validates active user (`User.IsActive`), active operational unit (`EntityScopeResolver.IsOperationalUnit(unit)`), and rejects duplicate active `(UserId, OrganizationalUnitId, ROLE_UNIT_REPRESENTATIVE)` assignments with `409 Conflict`. Rejects non-operational (`PRESIDENCY`) or inactive units with `400 Bad Request`.
- **Replace (`POST /api/v1/unit-representatives/replace`):** Sets `RevokedAtUtc = DateTime.UtcNow` on any active `ROLE_UNIT_REPRESENTATIVE` assignment(s) for that unit (preserving history without deletion) and creates a new active `UserRoleAssignment`.
- **Revoke (`POST /api/v1/unit-representatives/revoke`):** Sets `RevokedAtUtc = DateTime.UtcNow` on the target assignment (`404` if missing, `409` if already revoked), immediately revoking access on the next request.
- **History (`GET /api/v1/unit-representatives/history`):** Returns both active (`RevokedAtUtc == null`) and historical (`RevokedAtUtc != null`) assignments.

---

## 3. Quality Manager Authority Implementation

- `ROLE_QUALITY_MANAGER` retains university-wide operational oversight across all **23** active operational entities (`16` colleges + `7` admin/service entities) enforced by `ResourceAuthorizationService` and `DashboardController` (`v2/*`).
- Quality Manager manages representative appointments/replacements/revocations via [UnitRepresentativesSection.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/officers/UnitRepresentativesSection.tsx) in the `officers` tab.

---

## 4. College Representative Restrictions

- Default single-college assignment (`ROLE_UNIT_REPRESENTATIVE` with explicit `OrganizationalUnitId`).
- Cannot view, enumerate, query, or mutate another college's submissions, requirements guides, audits, evidence, findings, or reports.
- Multi-entity access requires separate explicit `UserRoleAssignments` per entity (never inferred).

---

## 5. Other Unit Representative Restrictions

- `HEALTH_CENTER`, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, and `PRESIDENCY_DIWAN` representatives are isolated to their explicitly assigned `OrganizationalUnitId`.
- `ROLE_HEALTH_CENTER_REP` remains strictly restricted to `HEALTH_CENTER`.

---

## 6. Backend Authorization Changes

- [UnitRepresentativesController.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/UnitRepresentativesController.cs) & [UnitRepresentativeService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/UnitRepresentativeService.cs)
- [SubmissionService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/SubmissionService.cs): updated `GetSubmissionsAsync`, `GetSubmissionDetailAsync`, and `GetDashboardSubmissionSummaryAsync` to enforce `caller.ActiveUnitIds` + `OrganizationalUnit.IsActive`.
- Registered `IUnitRepresentativeService` in [Program.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Program.cs).

---

## 7. Resource Ownership Validation

- `GetSubmissionDetailAsync` loads the `UnitSubmissionRequest` from DB, resolves `request.OrganizationalUnitId` and `request.OrganizationalUnit.IsActive`, and rejects non-QM callers unless `caller.ActiveUnitIds.Contains(request.OrganizationalUnitId) && request.OrganizationalUnit.IsActive`.
- `AuthorizeUnitSubmissionAsync` validates `targetUnitId` against active DB `UserRoleAssignments` (`RevokedAtUtc == null`) and `EntityScopeResolver.IsOperationalUnit`.

---

## 8. Query-Level Isolation Verification

- `GetSubmissionsAsync` and `GetDashboardSubmissionSummaryAsync` filter at the EF `IQueryable` level by `caller.ActiveUnitIds` (or `resolvedUnitId` when `unitId` is specified) before returning records.
- Non-QM callers requesting `/api/v1/dashboard/v2/overview`, `search`, `findings`, `evidence`, or `reports` are rejected with `403 Forbidden`.

---

## 9. Database Changes

- No schema migration was required: `UserRoleAssignments` (`Id`, `UserId`, `RoleName`, `OrganizationalUnitId`, `AssignedAtUtc`, `AssignedByUserId`, `RevokedAtUtc`) already models active vs. historical assignments non-destructively.

---

## 10. Security Test Matrix & Results (`V2InstitutionalAuthorizationMatrixTests.cs`)

| Scenario | Description | Expected | Result |
| :--- | :--- | :--- | :--- |
| **A** | Same-college access (`FAC_ARTS` rep -> `FAC_ARTS` guide & submissions) | `200 OK` | **PASS** |
| **B** | Cross-college access (`FAC_ARTS` rep -> all other 15 colleges + `HEALTH_CENTER` + `LIBRARY`) | `403 Forbidden` | **PASS** |
| **C** | Direct API manipulation (`?unitId=<otherCollege>`) | `403 Forbidden` | **PASS** |
| **D** | Resource IDOR (`GET /api/v1/submissions/{pharmRequestId}`, `PUT .../draft`) | `403 Forbidden` | **PASS** |
| **E** | Query leakage (`GET /api/v1/submissions` returns only `FAC_ARTS`) | Scoped | **PASS** |
| **F** | Multiple explicit assignments (`FAC_ARTS` + `FAC_SCIENCE`, denied `FAC_IT`) | `200` / `403` | **PASS** |
| **G** | Assignment termination (`POST /api/v1/unit-representatives/revoke` -> immediate `403` with existing JWT, history preserved) | `403` + History | **PASS** |
| **H** | Representative replacement (`POST .../replace` -> old rep `403`, new rep `200`, history preserved) | `403` / `200` | **PASS** |
| **I** | Non-operational unit (`PRESIDENCY`) assignment rejection | `400 Bad Request` | **PASS** |
| **J** | Quality Manager university-wide access across all 23 entities | `200 OK` | **PASS** |
| **K** | Unauthorized role escalation (rep -> `/api/v1/dashboard/v2/*`, `/api/v1/unit-representatives/*`) | `403 Forbidden` | **PASS** |
| **L** | Health Center regression (`ROLE_HEALTH_CENTER_REP` -> `HEALTH_CENTER` `200`, `LIBRARY`/`FAC_ARTS` `403`) | Preserved | **PASS** |

**Backend Full Suite:** `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal` -> **757 / 757 Passed** (`0` failed, `0` skipped, `4 m 14 s`).

### Entity-by-Entity Authorization Matrix (All 16 Colleges + 7 Admin/Service Entities)

| # | Entity Code | Category | Synthetic Rep | Own Guide/Workspace | Cross-Entity Access | QM Access |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | `FAC_SHARIA` | College | `9908` | `200 OK` | `403 Forbidden` | `200 OK` |
| 2 | `FAC_ARTS` | College | `9909` | `200 OK` | `403 Forbidden` | `200 OK` |
| 3 | `FAC_ECON_ADMIN` | College | `9910` | `200 OK` | `403 Forbidden` | `200 OK` |
| 4 | `FAC_EDU` | College | `9911` | `200 OK` | `403 Forbidden` | `200 OK` |
| 5 | `FAC_LAW` | College | `9912` | `200 OK` | `403 Forbidden` | `200 OK` |
| 6 | `FAC_ARTS_DESIGN` | College | `9913` | `200 OK` | `403 Forbidden` | `200 OK` |
| 7 | `FAC_MEDIA` | College | `9914` | `200 OK` | `403 Forbidden` | `200 OK` |
| 8 | `FAC_DENTISTRY` | College | `9915` | `200 OK` | `403 Forbidden` | `200 OK` |
| 9 | `FAC_PHARMACY` | College | `9916` | `200 OK` | `403 Forbidden` | `200 OK` |
| 10 | `FAC_NURSING` | College | `9917` | `200 OK` | `403 Forbidden` | `200 OK` |
| 11 | `FAC_ALLIED_MEDICAL` | College | `9918` | `200 OK` | `403 Forbidden` | `200 OK` |
| 12 | `FAC_SCIENCE` | College | `9919` | `200 OK` | `403 Forbidden` | `200 OK` |
| 13 | `FAC_IT` | College | `9920` | `200 OK` | `403 Forbidden` | `200 OK` |
| 14 | `FAC_TECH_ENG` | College | `9921` | `200 OK` | `403 Forbidden` | `200 OK` |
| 15 | `FAC_GRADUATE_STUDIES` | College | `9922` | `200 OK` | `403 Forbidden` | `200 OK` |
| 16 | `FAC_TECHNICAL_COLLEGE` | College | `9923` | `200 OK` | `403 Forbidden` | `200 OK` |
| 17 | `HEALTH_CENTER` | AdminService | `9907` (`syn.rep.hc.07`; separate V1 baseline `48920` `samer.khaled`) | `200 OK` | `403 Forbidden` | `200 OK` |
| 18 | `LIBRARY` | AdminService | `9924` | `200 OK` | `403 Forbidden` | `200 OK` |
| 19 | `COMPUTER_CENTER` | AdminService | `9925` | `200 OK` | `403 Forbidden` | `200 OK` |
| 20 | `ADMISSIONS_REGISTRATION` | AdminService | `9926` | `200 OK` | `403 Forbidden` | `200 OK` |
| 21 | `PROCUREMENT` | AdminService | `9927` | `200 OK` | `403 Forbidden` | `200 OK` |
| 22 | `SCIENTIFIC_RESEARCH` | AdminService | `9928` | `200 OK` | `403 Forbidden` | `200 OK` |
| 23 | `PRESIDENCY_DIWAN` | AdminService | `9929` | `200 OK` | `403 Forbidden` | `200 OK` |

---

## 11. Playwright E2E Results

Command against isolated live backend (`127.0.0.1:5299`) + Vite (`127.0.0.1:5174`):
```powershell
npx playwright test tests/10-v2-multi-entity-operational.spec.ts tests/11-v2-16-colleges-and-30-officials.spec.ts tests/12-v2-05a-qm-command-center.spec.ts tests/13-v2-05b-authorization-and-rep-lifecycle.spec.ts --reporter=list
```
Result: **`5 passed (1.3m)`** (`0` failed, `0` console/page/5xx errors).

---

## 12. Health Center Regression Results

- `Scenario_L_HealthCenterRep_RemainsExclusivelyScopedToHealthCenter` passed.
- V1 `HealthCenterRepSection.test.tsx`, `AppOfficersWorkflow.test.tsx`, and `V1UiCompletion.test.tsx` all passed (**86 / 86** Vitest tests).

---

## 13. Remaining Risks & Limitations

- No Critical or High authorization defects remain in `TASK V2-05-B`.
- Legacy Playwright specs `01`–`09` and offline Ollama AI service were outside scope and not re-run.

---

## 14. Changed Files

- `backend/ZU.IsoSystem.Api/Controllers/UnitRepresentativesController.cs`
- `backend/ZU.IsoSystem.Api/Models/DTOs/UnitRepresentativeDtos.cs`
- `backend/ZU.IsoSystem.Api/Services/UnitRepresentativeService.cs`
- `backend/ZU.IsoSystem.Api/Services/SubmissionService.cs`
- `backend/ZU.IsoSystem.Api/Program.cs`
- `backend/ZU.IsoSystem.Api.Tests/V2InstitutionalAuthorizationMatrixTests.cs`
- `frontend/src/components/officers/UnitRepresentativesSection.tsx`
- `frontend/src/components/submissions/HealthCenterRequirementsGuide.tsx`
- `frontend/src/App.tsx`
- `frontend/src/services/api.ts`
- `frontend/src/types/api.ts`
- `e2e/tests/13-v2-05b-authorization-and-rep-lifecycle.spec.ts`
- `docs/v2/reviews/TASK_V2-05B_INSTITUTIONAL_AUTHORIZATION_AND_REPRESENTATIVE_ISOLATION_REPORT.md`

---

## 15. Commit Hashes & Branch Verification

- Starting commit (`v2/planning`): `effc002f897767f43afde8277e4d02cb19d9485b`
- Frozen V1 baseline (`main` / `origin/main`): `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)
- `TASK V2-05-B` commit: recorded in `git log -1` on `v2/planning`.
