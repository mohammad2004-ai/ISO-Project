# TASK V2-09 — Dedicated Institutional Workspaces & End-to-End Backend Integration Acceptance Report

- **Date:** 2026-11-26
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Target Branch:** `v2/planning`
- **Starting Reference Commit:** `24f56140b6ba87ff76ec795e8434fc0be087dc1c`
- **Frozen V1 Baseline (`main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (verified untouched)

---

## 1. Dedicated 23 Entity Workspaces & Frontend Module Mapping

All **23** operational entities (**16** independent colleges + **7** administrative/service entities) are explicitly registered in `frontend/src/entities/registry/entityWorkspaceRegistry.ts` and resolved via `resolveEntityWorkspace()` in `frontend/src/entities/registry/entityWorkspaceResolver.ts`:

### A. Sixteen Independent College Workspaces (`frontend/src/entities/colleges/`)
1. `FAC_SHARIA` → `FacultyShariaWorkspace.tsx` (`colleges/fac-sharia`)
2. `FAC_ARTS` → `FacultyArtsWorkspace.tsx` (`colleges/fac-arts`)
3. `FAC_ECON_ADMIN` → `FacultyEconomicsAdminWorkspace.tsx` (`colleges/fac-econ-admin`)
4. `FAC_EDU` → `FacultyEducationWorkspace.tsx` (`colleges/fac-edu`)
5. `FAC_LAW` → `FacultyLawWorkspace.tsx` (`colleges/fac-law`)
6. `FAC_ARTS_DESIGN` → `FacultyArtDesignWorkspace.tsx` (`colleges/fac-arts-design`)
7. `FAC_MEDIA` → `FacultyMediaWorkspace.tsx` (`colleges/fac-media`)
8. `FAC_DENTISTRY` → `FacultyDentistryWorkspace.tsx` (`colleges/fac-dentistry`)
9. `FAC_PHARMACY` → `FacultyPharmacyWorkspace.tsx` (`colleges/fac-pharmacy`)
10. `FAC_NURSING` → `FacultyNursingWorkspace.tsx` (`colleges/fac-nursing`)
11. `FAC_ALLIED_MEDICAL` → `FacultyAlliedMedicalWorkspace.tsx` (`colleges/fac-allied-medical`)
12. `FAC_SCIENCE` → `FacultyScienceWorkspace.tsx` (`colleges/fac-science`)
13. `FAC_IT` → `FacultyInformationTechnologyWorkspace.tsx` (`colleges/fac-it`)
14. `FAC_TECH_ENG` → `FacultyTechnologyEngineeringWorkspace.tsx` (`colleges/fac-tech-eng`)
15. `FAC_GRADUATE_STUDIES` → `FacultyGraduateStudiesWorkspace.tsx` (`colleges/fac-graduate-studies`)
16. `FAC_TECHNICAL_COLLEGE` → `FacultyTechnicalCollegeWorkspace.tsx` (`colleges/fac-technical-college`)

### B. Seven Administrative & Service Entity Workspaces (`frontend/src/entities/units/`)
17. `HEALTH_CENTER` → `HealthCenterWorkspace.tsx` (`units/health-center`)
18. `LIBRARY` → `LibraryWorkspace.tsx` (`units/library`)
19. `COMPUTER_CENTER` → `ComputerCenterWorkspace.tsx` (`units/computer-center`)
20. `ADMISSIONS_REGISTRATION` → `AdmissionsRegistrationWorkspace.tsx` (`units/admissions-registration`)
21. `PROCUREMENT` → `ProcurementWorkspace.tsx` (`units/procurement`)
22. `SCIENTIFIC_RESEARCH` → `ScientificResearchWorkspace.tsx` (`units/scientific-research`)
23. `PRESIDENCY_DIWAN` → `PresidencyDiwanWorkspace.tsx` (`units/presidency-diwan`)

### C. Shared Domain Primitives (`frontend/src/entities/shared/`)
- `useEntityWorkspaceData.ts`, `EntityWorkspaceShell.tsx`, `EntityWorkspaceBody.tsx`, `EntityOverviewComponents.tsx`, `EntityAuditComponents.tsx`, `EntityChecklistComponents.tsx`, `EntityEvidenceComponents.tsx`, `EntityFindingsComponents.tsx`, `EntityPolicyComponents.tsx`, `EntityReportComponents.tsx`, `UnmappedEntityWorkspace.tsx`.
- Structural units (`ROOT`, `ACADEMIC_AFFAIRS`) and unknown codes resolve to `status: 'unmapped'` and render `UnmappedEntityWorkspace` — never silently opening `HealthCenterWorkspace`.

---

## 2. Routing, Defect Closures & Backend Integration

1. **Representative Interface Routing (`frontend/src/App.tsx`):**
   - `ROLE_HEALTH_CENTER_REP` preserves the V1 Health Center Submission Portal & Guide (`isPureHealthCenterRep`).
   - `ROLE_UNIT_REPRESENTATIVE` (`isPureV2UnitRep`) routes directly via `resolveEntityWorkspace(currentUser.assignedUnitCode, ...)` to the assigned entity's dedicated workspace component (`dedicated-workspace-${unit.code}`) with `v2-rep-nav` and entity-specific labels.
2. **Global Search & Status Accuracy (`frontend/src/components/dashboard/QmCommandCenter.tsx`):**
   - Removed `?? 'HEALTH_CENTER'` fallback on global search navigation; uses `resolveEntityExperienceCode` and blocks unmapped navigation.
   - Distinguished Open Findings (`openFindings`), Active CAPs (`correctiveActionsInProgress`), and Overdue CAPs (`overdueCorrectiveActions`) in KPI cards.
3. **Policy-to-Audit Cross-Unit Scope (`backend/ZU.IsoSystem.Api/Services/PolicyService.cs`):**
   - `LinkPolicyAuditAsync` now enforces `audit.OrganizationalUnitId == policy.OrganizationalUnitId` and throws `403 Forbidden` (`ScopeViolation`) on cross-unit link attempts.
4. **Entity-to-Backend API & Native JSON Persistence:**
   - Every workspace loads live backend data via `/api/v1/checklist/entities/{unitCode}/guide`, `/api/v1/audits`, `/api/v1/submissions`, `/api/v1/policies?unitCode={unitCode}`, `/api/v1/dashboard/v2/findings?unitId={unitId}`, `/api/v1/dashboard/v2/evidence-overview?unitId={unitId}`, and `/api/v1/dashboard/v2/reports?unitId={unitId}` backed by the native JSON persistence engine (`FileSystemJsonStore`).

---

## 3. Entity-by-Entity Acceptance Matrix (All 23 Operational Entities)

| Entity Code | Dedicated Module | Registry & Routing | Backend Guide & Isolation Verified | Browser E2E Verified |
|---|---|---|---|---|
| `FAC_SHARIA` | `FacultyShariaWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_ARTS` | `FacultyArtsWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `14`, `15` |
| `FAC_ECON_ADMIN` | `FacultyEconomicsAdminWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_EDU` | `FacultyEducationWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_LAW` | `FacultyLawWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_ARTS_DESIGN` | `FacultyArtDesignWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_MEDIA` | `FacultyMediaWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_DENTISTRY` | `FacultyDentistryWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_PHARMACY` | `FacultyPharmacyWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_NURSING` | `FacultyNursingWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `10`, `11`, `13`, `15` |
| `FAC_ALLIED_MEDICAL` | `FacultyAlliedMedicalWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_SCIENCE` | `FacultyScienceWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_IT` | `FacultyInformationTechnologyWorkspace` | Explicit | `Scenario_A..O`, `Scenario_N` (`403` cross-link) | Spec `10`, `11`, `13`, `15` |
| `FAC_TECH_ENG` | `FacultyTechnologyEngineeringWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_GRADUATE_STUDIES` | `FacultyGraduateStudiesWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `FAC_TECHNICAL_COLLEGE` | `FacultyTechnicalCollegeWorkspace` | Explicit | `Scenario_A..O` (`200` own / `403` cross) | Spec `11`, `13`, `15` |
| `HEALTH_CENTER` | `HealthCenterWorkspace` | Explicit | `Scenario_L`, `P2B` (`403` cross) | Spec `03`, `05`, `06`, `07`, `14`, `15` |
| `LIBRARY` | `LibraryWorkspace` | Explicit | `Scenario_O` (`200` own / `403` `PROCUREMENT`) | Spec `10`, `11`, `14`, `15` |
| `COMPUTER_CENTER` | `ComputerCenterWorkspace` | Explicit | `Scenario_O` (`200` own / `403` cross) | Spec `10`, `11`, `14`, `15` |
| `ADMISSIONS_REGISTRATION` | `AdmissionsRegistrationWorkspace` | Explicit | `Scenario_O` (`200` own / `403` cross) | Spec `10`, `11`, `14`, `15` |
| `PROCUREMENT` | `ProcurementWorkspace` | Explicit | `Scenario_O` (`200` own / `403` `HEALTH_CENTER`) | Spec `10`, `11`, `14`, `15` |
| `SCIENTIFIC_RESEARCH` | `ScientificResearchWorkspace` | Explicit | `Scenario_O` (`200` own / `403` cross) | Spec `10`, `11`, `14`, `15` |
| `PRESIDENCY_DIWAN` | `PresidencyDiwanWorkspace` | Explicit | `Scenario_O` (`200` own / `403` cross) | Spec `10`, `11`, `14`, `15` |

---

## 4. Executed Automated Test Suites

| Suite | Command | Result |
|---|---|---|
| Frontend Build | `npm run build` (`tsc -b && vite build`) | **Passed** (`0` errors) |
| Frontend Lint | `npm run lint` (`oxlint`) | **Passed** (`0` errors) |
| Frontend Vitest | `npx vitest run` | **17 / 17 files, 93 / 93 tests passed** |
| Backend xUnit (without `--no-build`) | `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal` | **764 / 764 passed** (`0` failed, `0` skipped, `4m 26s`) |
| Non-AI Playwright E2E (isolated JSON) | `npx playwright test tests/01-* ... tests/08-* tests/10-* ... tests/15-*` | **24 / 24 passed** (`5.6m`) |
| AI Playwright E2E (`09`) | `09-ai-assistant-and-retrieval-e2e.spec.ts` | **Not executed** (Ollama / Python AI runtime not started; AI remains optional & isolated) |

---

## 5. Governance, Production Safety & Verdict

- **Historical Records & Integrity:** All audit events, snapshots, policy versions, and assignment histories remain preserved intact.
- **Production Safety:** All tests executed strictly against isolated JSON storage (`e2e/tmp-v209-pw` cleaned up after run); no production records, credentials, or database platforms were modified; synthetic accounts remain restricted to Dev/Testing.
- **Final Release Acceptance Verdict:** **ACCEPTED** — all 23 institutional entities operate with dedicated frontend workspace modules, explicit registry routing, live backend persistence, and server-enforced cross-entity isolation.
