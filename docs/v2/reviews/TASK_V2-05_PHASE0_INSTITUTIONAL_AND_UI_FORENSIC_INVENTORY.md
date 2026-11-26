# TASK V2-05 — Phase 0 Institutional & UI Forensic Inventory

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting Commit:** `75698e18ddb17ebf4e9bb254219b60ab8165c619`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

---

## 1. Verified Official College Inventory (16 Colleges — Zarqa University)

Verified against official university website `https://www.zu.edu.jo/ar/index.aspx` (`zu.edu.jo` college pages, including `كلية الدراسات العليا` / `عمادة الدراسات العليا` and `الكلية التقنية`):

| # | Official Arabic Name | Official English Name | Entity Code | UnitType | Catalogue Profile | Current DB/Seed Status |
|---:|---|---|---|---|---|---|
| 1 | كلية الشريعة | Faculty of Sharia | `FAC_SHARIA` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 2 | كلية الآداب | Faculty of Arts | `FAC_ARTS` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 3 | كلية الاقتصاد والعلوم الإدارية | Faculty of Economics and Administrative Sciences | `FAC_ECON_ADMIN` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 4 | كلية العلوم التربوية | Faculty of Educational Sciences | `FAC_EDU` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 5 | كلية الحقوق | Faculty of Law | `FAC_LAW` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 6 | كلية الفنون والتصميم | Faculty of Arts and Design | `FAC_ARTS_DESIGN` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 7 | كلية الإعلام | Faculty of Media | `FAC_MEDIA` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 8 | كلية طب الأسنان | Faculty of Dentistry | `FAC_DENTISTRY` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 9 | كلية الصيدلة | Faculty of Pharmacy | `FAC_PHARMACY` | `Faculty` | `COLLEGES` (`13/32/36`) | **Existing** (`55555555-5555-5555-5555-555555555555`) |
| 10 | كلية التمريض | Faculty of Nursing | `FAC_NURSING` | `Faculty` | `COLLEGES` (`13/32/36`) | **Existing** (`44444444-4444-4444-4444-444444444444`) |
| 11 | كلية العلوم الطبية المساندة | Faculty of Allied Medical Sciences | `FAC_ALLIED_MEDICAL` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 12 | كلية العلوم | Faculty of Science | `FAC_SCIENCE` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 13 | كلية تكنولوجيا المعلومات | Faculty of Information Technology | `FAC_IT` | `Faculty` | `COLLEGES` (`13/32/36`) | **Existing** (`33333333-3333-3333-3333-333333333333`) |
| 14 | كلية الهندسة التكنولوجية | Faculty of Technological Engineering | `FAC_TECH_ENG` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 15 | كلية الدراسات العليا | Faculty of Graduate Studies | `FAC_GRADUATE_STUDIES` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |
| 16 | الكلية التقنية | Zarqa Technical College | `FAC_TECHNICAL_COLLEGE` | `Faculty` | `COLLEGES` (`13/32/36`) | Missing — create |

**Strict Scope Rule:** Departments and specializations (e.g., Computer Science, Software Engineering, Cybersecurity inside `FAC_IT`, or Medical Labs inside `FAC_ALLIED_MEDICAL`) are **not** counted or modeled as separate colleges.

---

## 2. Other Approved Institutional Entities (Preserved)

| Entity Code | Arabic Name | English Name | UnitType | Operational Scope | Existing Record |
|---|---|---|---|---|---|
| `HEALTH_CENTER` | المركز الصحي | Health Center | `Center` | Operational (`13/31/36`, V1 Pilot + V2) | `66666666-6666-6666-6666-666666666666` |
| `LIBRARY` | المكتبة المركزية | Central Library | `SupportUnit` | Operational (`13/31/35`) | `77777777-0001-4000-8000-000000000001` |
| `COMPUTER_CENTER` | مركز الحاسوب | Computer Center | `Center` | Operational (`12/30/34`) | `77777777-0002-4000-8000-000000000002` |
| `ADMISSIONS_REGISTRATION` | القبول والتسجيل | Admissions & Registration | `Administrative` | Operational (`13/30/36`) | `77777777-0003-4000-8000-000000000003` |
| `PROCUREMENT` | المشتريات واللوازم | Procurement & Supplies | `Administrative` | Operational (`13/30/36`) | `77777777-0004-4000-8000-000000000004` |
| `SCIENTIFIC_RESEARCH` | البحث العلمي | Scientific Research Deanship | `Deanship` | Operational (`13/29/34`) | `77777777-0005-4000-8000-000000000005` |
| `PRESIDENCY_DIWAN` | ديوان الرئاسة | Presidency Diwan | `Administrative` | Operational (`12/27/32`) | `77777777-0006-4000-8000-000000000006` |
| `PRESIDENCY` | رئاسة الجامعة | University Presidency | `Presidency` | Structural / Non-operational in V1/V2 | `11111111-1111-1111-1111-111111111111` |
| `DEAN_QUALITY` | عمادة الجودة والتطوير | Deanship of Quality | `Deanship` | Structural / Non-operational in V1/V2 | `22222222-2222-2222-2222-222222222222` |

---

## 3. Existing Frontend & Backend Forensic Findings

### 3.1 Frontend Screen Inventory & Gaps
- `App.tsx`: Renders QM tabs (`dashboard`, `audits`, `submissions`, `standards`, `policies`, `officers`, `quality-officers`, `v2-entities`, `units`) and a Rep view (`HealthCenterSubmissionsWorkspace`, `HealthCenterRequirementsGuide`).
  - **Gap 1:** `V2EntityWorkspace.tsx` only lists 3 colleges (`FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`) because the other 13 colleges are not seeded.
  - **Gap 2:** All 16 colleges need genuinely distinct, domain-aligned workspace experiences (e.g., Sharia & Humanities, Economics/Law/Media/Arts, Medical/Health-Sci Colleges, STEM/Engineering/IT, Graduate Studies, Technical College) with dedicated operational overview, sub-navigation (Overview, Audits & Schedule, Submissions, Applicable Checklist, Policies, Findings/CAP), and entity-specific metrics/guides—never a single generic page with swapped titles.
  - **Gap 3:** `HealthCenterRequirementsGuide.tsx` hardcodes `fetchHealthCenterRequirementsGuide()`, which fails (`403`) for non-HC `ROLE_UNIT_REPRESENTATIVE` users; `PolicyManagerView.tsx` and `StandardsCatalogView.tsx` hardcode `'HEALTH_CENTER'`.
  - **Gap 4:** `App.tsx` does not resolve `currentUser.assignedUnitCode` for `ROLE_UNIT_REPRESENTATIVE` so unit reps cannot see their own entity identity/guide cleanly.

### 3.2 Backend Authorization & Data-Isolation Gaps
- `ResourceAuthorizationService.GetCallerContextAsync` (`L115-119`): Only populates `ActiveUnitIds` and `PrimaryUnitId` for `ROLE_HEALTH_CENTER_REP`, leaving `ROLE_UNIT_REPRESENTATIVE` with empty `ActiveUnitIds` and `PrimaryUnitId = null`.
- `ResourceAuthorizationService.GetAllowedUnitIdsAsync` (`L185`): Returns empty set for `ROLE_UNIT_REPRESENTATIVE` because `HasAnyOperationalRole` excludes `IsUnitRepresentative`. This blocks `GET /api/v1/checklist/entities/{unitCode}/guide` and `GET /api/v1/policies` for unit reps.
- `AuthController.GetCurrentUser` (`L115-122`) and `AuthService` login DTO (`UserProfileDto`): Do not include `AssignedUnitCode`, `AssignedUnitNameAr`, `AssignedUnitNameEn`, so unit reps (who are intentionally blocked from `/api/v1/organization/units` per V1 `P2BSubmissionWorkflowTests.cs:320`) lack their unit code/name in the UI.
- `EntityScopeResolver.cs`: Only seeds 6 administrative/service units; does not seed the 13 missing Zarqa University colleges.
- `SyntheticV2TestUsers.cs`: Currently defines `15` identities; must be upgraded to **exactly `30` synthetic official test accounts** covering QM, Lead Auditor, Quality Officers, Health Center Rep, all **16 college representatives**, and all other V2 entity representatives, with idempotent dev/test-only seeding and `Production` rejection.

---

## 4. Implementation Plan (Phases 1–4)

1. **Backend Entity Seed & 30 Synthetic Officials:**
   - Extend `EntityScopeResolver.cs` with `CreateMissingV2Colleges(presidencyParentId, utcNow)` for the 13 missing colleges (preserving `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY` unchanged) and invoke idempotently in `Program.cs`, `FileSystemJsonStore.cs`, and `TestWebApplicationFactory.cs` (leaving `PostgreSqlToJsonMigrationService.cs` pure).
   - Upgrade `SyntheticV2TestUsers.cs` to **exactly 30** synthetic accounts covering all 16 colleges + all 7 non-college operational V2 entities + QM/LA/QO roles, plus `DevUsersSeeder` hook in `Development`/`Test` only.
2. **Backend Authorization & Auth Profile Fixes:**
   - Update `ResourceAuthorizationService.GetCallerContextAsync` and `GetAllowedUnitIdsAsync` to populate `ActiveUnitIds`/`PrimaryUnitId` for `ROLE_UNIT_REPRESENTATIVE` (while keeping `OrganizationController.GetUnits` returning `403` for `ROLE_HEALTH_CENTER_REP` to preserve V1 `P2BSubmissionWorkflowTests:320`).
   - Return `AssignedUnitCode`, `AssignedUnitNameAr`, `AssignedUnitNameEn` in `UserProfileDto` (`AuthService.cs`) and `AuthController.GetCurrentUser()`.
   - Update `InstitutionalChecklistController.GetEntityRequirementsGuide` so `FAC_*` college codes resolve to `"COLLEGES"` profile (`EntityScopeResolver.ResolveCatalogueProfileCode(unit.Code, unit.UnitType)`) while still enforcing per-college `AllowedUnitCodes` authorization!
3. **Frontend Distinct Operational Workspaces:**
   - Create `frontend/src/entities/collegeProfiles.ts` & `EntityOperationalWorkspace.tsx` providing distinct, entity-specific workspace architectures (Academic/Humanities, Medical/Health-Science Faculties, STEM/IT/Engineering, Graduate Studies, Zarqa Technical College, plus each of the 7 service/admin entities) with live sub-tabs (`Overview`, `Audits & Schedule`, `Checklist & Requirements`, `Submissions`, `Policies`, `Findings/CAP`), real backend data, RTL/LTR, and zero mock data.
   - Generalize `HealthCenterRequirementsGuide.tsx`, `HealthCenterSubmissionsWorkspace.tsx`, `PolicyManagerView.tsx`, and `StandardsCatalogView.tsx` to accept/select any operational unit/college code while preserving V1 defaults and `data-testid`s.
   - Wire `ROLE_UNIT_REPRESENTATIVE` portal in `App.tsx` so each of the 30 synthetic reps sees ONLY their assigned college/entity workspace, guide, and submissions.
4. **Verification, E2E & Reports:**
   - Backend unit/integration tests for all 16 colleges, 7 non-college entities, 30 synthetic users (idempotency + production guard), and cross-college isolation.
   - Frontend Vitest + lint + build.
   - Playwright E2E verifying every single one of the 16 colleges + other entities + cross-college denial + screenshots.
   - Produce all 7 required V2-05 reports and commit/push to `origin/v2/planning`.
