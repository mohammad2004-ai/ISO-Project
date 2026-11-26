# TASK V2-06 — Phase 0 Forensic Baseline Inventory

**Repository:** `mohammad2004-ai/ISO-Project`  
**Current Branch:** `v2/planning`  
**Baseline Commit:** `22261fce6994da5b4fa03ae9c89181cfe77394c7`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (verified untouched)

---

## 1. Implemented V2 Modules Inspected

- **Frontend:** `App.tsx`, `QmCommandCenter.tsx`, `V2EntityWorkspace.tsx`, `collegeProfiles.ts`, `entityExperiences.ts`, `UnitRepresentativesSection.tsx`, `HealthCenterRepSection.tsx`, `HealthCenterRequirementsGuide.tsx`, `HealthCenterSubmissionsWorkspace.tsx`, `QmIncomingSubmissionsView.tsx`, `PolicyManagerView.tsx`, `services/api.ts`, `types/api.ts`.
- **Backend:** `DashboardController.cs` / `DashboardService.cs`, `UnitRepresentativesController.cs` / `UnitRepresentativeService.cs`, `SubmissionsController.cs` / `SubmissionService.cs`, `InstitutionalChecklistController.cs` / `InstitutionalChecklistService.cs`, `AuditsController.cs`, `EvidenceController.cs`, `AuditReportsController.cs`, `EntityScopeResolver.cs`, `V2EntityExperienceRegistry.cs`, `ResourceAuthorizationService.cs`, `SyntheticV2TestUsers.cs`.
- **Storage Engine:** Native JSON Storage Engine (`FileSystemJsonStore`, SHA-256 manifest integrity, WAL journal recovery, evidence binary storage).
- **Institutional Scope:** `25` active `OrganizationalUnits` (`23` operational = `16` colleges + `7` admin/service entities; `2` structural non-operational = `PRESIDENCY`, `DEAN_QUALITY`), `30` synthetic accounts in `Development`/`Testing` (blocked in `Production`).

---

## 2. Existing Test Inventory & Baseline Coverage

- **Backend (`ZU.IsoSystem.Api.Tests`):** `757` unit/integration/security/latency/storage tests.
- **Frontend (`Vitest`):** `86` tests across `15` files (`npm run build` + `oxlint`).
- **Playwright E2E (`e2e/tests/`):** `13` spec files (`01`–`08` and `10`–`13` non-AI = `21` tests; `09-ai-multi-agent-e2e.spec.ts` = `3` tests dependent on external Ollama/Python AI runtime).

---

## 3. Identified Coverage Gaps to Close in V2-06

1. **All 7 Admin/Service Representative Matrix in Live E2E:** E2E spec `13` tested all 16 college reps (`9908`–`9923`), while the 7 admin/service reps (`9907`, `9924`–`9929`) need explicit cross-service + cross-college Playwright verification.
2. **Tablet (`768px`) & Mobile (`390px`) Responsive + Keyboard/WCAG Accessibility Audit:** Spec `04` tests `1440px` and `1024px`; V2-06 adds `768px` and `390px` + keyboard focus/landmark checks.
3. **Adversarial Input, Concurrency & Production Guard Verification:** Dedicated tests for XSS/SQLi/path-traversal inputs on V2-05A/05B endpoints, concurrent rep/QM activity, and `IsProduction()` synthetic-user guard.
4. **Production-Equivalent `dotnet publish` Release & Backup/Restore Rehearsal:** End-to-end Release publish, isolated boot, backup/restore artifact verification, and latency benchmarking.

---

## 4. External Dependencies (University-Owned / Offline)

- University IAM/SSO, external production malware scanner, university hosting/PostgreSQL/backup infrastructure, and offline Ollama/Python AI runtime (`09-ai-multi-agent-e2e.spec.ts`).
