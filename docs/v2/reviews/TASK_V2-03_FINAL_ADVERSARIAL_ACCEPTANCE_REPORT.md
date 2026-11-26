# TASK V2-03 — Final Adversarial Acceptance, Entity Workflow Verification & Live E2E Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Working Branch:** `v2/planning`  
**Base Commit (before report):** `d1e45e151cb238f82ac5d4e9d7f7832f9c60c073`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

---

## 1. Honest Acceptance Verdict

**Verdict:** **`PARTIALLY READY — SPECIFIC APPLICATION GATES REMAIN`**

All core automated unit/integration suites pass (`749/749` backend, `83/83` frontend Vitest, `217` AI pytest passed with `2` live-Ollama skips and `2` external-fixture deselections), `16/16` live Playwright Chromium E2E tests (`01`–`08` specs) pass against isolated live servers, and the V2 planning/architecture documentation is reconciled to `REQUIRED_PER_SUPERVISOR_DIRECTION` for `COLLEGES`.

However, two genuine application-level acceptance gates prevent an unconditional `READY FOR HANDOVER` verdict:

1. **Operational Audit Execution for 7 Non-Health-Center Entities:** `V2EntityExperienceRegistry`, `InstitutionalChecklistController` (`entity-profiles`, `entities/{unitCode}/guide`, `v2-import/*`, `backfill/*`), and `V2EntityWorkspace.tsx` provide live bilingual catalogue exploration, provenance, and QM dry-run/import governance for all 8 entities. However, operational audit scheduling, unit-rep submissions, evidence promotion, checklist scoring, CAP, policies, and AI analysis remain hard-guarded to `V1PilotUnitCode = "HEALTH_CENTER"` in `AuditService.cs`, `SubmissionService.cs`, `EvidenceService.cs`, `CapService.cs`, `PolicyService.cs`, `AiAnalysisService.cs`, `HealthCenterRepService.cs`, and `InstitutionalChecklistService.cs`. For the other 7 entities, the workflow steps and report emphasis in `V2EntityWorkspace.tsx` are **descriptive/presentational**, not executable per-entity audit/submission/CAP workflows.
2. **Live AI Browser E2E (`09-ai-multi-agent-e2e.spec.ts`):** All `3` tests in `09-ai-multi-agent-e2e.spec.ts` failed in live Chromium (`State: READY` not reached within 20s) because `ai-service` / local Ollama (`qwen3:4b-instruct`) was not running in this test environment.

---

## 2. Backend Benchmark Resolution & Full Suite Verification

### 2.1 Root Cause of `LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets`

- **Observed failure (prior run):** `100 PK reads` took `5062ms` against the `< 3000ms` threshold during full-suite parallel execution, while passing standalone in `1707ms` (avg `17.07ms`/read).
- **Root cause:** `JsonStorageEngineAndMigrationTests` lacked `[Collection("DatabaseIntegrationTests")]`, so xUnit executed its `100` `ServiceScope` PK reads concurrently with heavy `WebApplicationFactory` integration test classes (`ApiIntegrationTests`, `AuditTransitionTests`, `V2MultiEntityAndSyntheticUsersTests`, etc.), causing CPU contention.
- **Remediation:** Added `[Collection("DatabaseIntegrationTests")]` to `JsonStorageEngineAndMigrationTests` in `backend/ZU.IsoSystem.Api.Tests/JsonStorageEngineAndMigrationTests.cs` (commit `d1e45e1`). **The `< 3000ms` threshold and all benchmark assertions were preserved unchanged.**

### 2.2 Full Backend Test Execution

Command:
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal
```
Result:
- **`Passed! - Failed: 0, Passed: 749, Skipped: 0, Total: 749, Duration: 4 m 39 s`**

---

## 3. Frontend Verification

Commands (executed in `frontend/`):
```powershell
npx vitest run
npm run lint
npm run build
```
Results:
- **Vitest:** `Test Files 14 passed (14)`, `Tests 83 passed (83)` (`Duration 38.46s`).
- **Oxlint (`npm run lint`):** `Found 48 warnings and 0 errors` (`57 files`, `116 rules`).
- **TypeScript + Vite Build (`npm run build`):** `tsc -b && vite build` succeeded cleanly (`2064 modules transformed`, `dist/assets/index-DYFqSH1z.js 818.80 kB`).

---

## 4. Live Playwright Browser E2E Execution (`e2e/`)

Executed against live isolated servers:
- Backend: `http://127.0.0.1:5299` (`ASPNETCORE_ENVIRONMENT=Development`, isolated temp `JsonStorage__StorageRootPath` & `EvidenceStorage__RootPath`, `Collections=52`, `RecoveryRollbacks=0`, `Users=6`).
- Frontend: `http://127.0.0.1:5174` (`npx vite --host 127.0.0.1 --port 5174 --strictPort`, `VITE_API_PROXY_TARGET=http://127.0.0.1:5299`).
- Runner: `npx playwright test --reporter=list` in `e2e/` (`19` tests, `1` worker, Chromium `chromium-1243`).

### Results Breakdown (`16 passed, 3 failed`, `7.6m`)

| Spec File | Passed | Failed | Verified Scope |
| :--- | :---: | :---: | :--- |
| `01-auth-and-governance.spec.ts` | 5 | 0 | Invalid credentials rejection, QM login/reload/logout, non-QM 403 gating, QO lifecycle (appoint/replace/revoke/history), non-pilot (`PRESIDENCY`/`FAC_IT`) read-only 403 |
| `02-standards-and-scope.spec.ts` | 3 | 0 | ISO 21001:2025 empty-catalog honesty, ISO 9001 `PENDING` decree rejection, synthetic catalog ratification + SHA-256 scope snapshot |
| `03-health-center-full-workflow-and-scanner.spec.ts` | 1 | 0 | Full `HEALTH_CENTER` `Draft -> Closed` lifecycle, fail-closed scanner, sequential CAP ledger, policies, finalized reports |
| `04-rtl-ltr-visual.spec.ts` | 2 | 0 | Arabic RTL & English LTR rendering without overflow (`1440px` desktop & `1024px` laptop) |
| `05-restart-persistence.spec.ts` | 1 | 0 | Cross-restart persistence of closed audit, evidence, CAP, policy, scope snapshot, finalized report, QO state |
| `06-official-checklist-and-report-alignment.spec.ts` | 1 | 0 | Official `13/31/36` HC checklist workflow, `TOP-0365` rejection, 10-section report, PDF/DOCX export |
| `07-health-center-submission-workflow.spec.ts` | 1 | 0 | HC Rep UI lifecycle, 7-state submission workflow, Rep replacement, stale JWT denial & revoke |
| `08-urgent-review-workflow.spec.ts` | 2 | 0 | Urgent Review target accuracy, loading/disabled guard, T-07/T-10 modals, non-QM gating |
| `09-ai-multi-agent-e2e.spec.ts` | 0 | 3 | Failed waiting for `State: READY` (`ai-service` / live Ollama offline in test environment) |

---

## 5. Eight-Entity Experience Matrix (Operational vs. Descriptive/Presentational)

Source of truth: `backend/ZU.IsoSystem.Api/Services/Compliance/V2EntityExperienceRegistry.cs`, `frontend/src/entities/entityExperiences.ts`, `frontend/src/entities/V2EntityWorkspace.tsx`, and backend operational guards (`AuditService.cs`, `SubmissionService.cs`, `EvidenceService.cs`, `CapService.cs`, `PolicyService.cs`, `AiAnalysisService.cs`, `InstitutionalChecklistService.cs`).

| Unit Code | Domains / Qs / Evidence (Source PDF Page) | Catalogue, Guide & QM Dry-Run (`V2EntityWorkspace`) | Operational Audit, Submission, CAP & Report Execution | Notes / Provenance |
| :--- | :---: | :--- | :--- | :--- |
| `HEALTH_CENTER` | `13 / 31 / 36` (`p.5`) | **Operational** (`ACTIVE_V1_AND_V2`) | **Operational (Full E2E Verified)** | Full `Draft -> Closed` audit, HC Rep submissions, scanner gate, CAP, policy, 10-section PDF/DOCX report |
| `COLLEGES` | `13 / 32 / 36` (`p.4`) | **Operational** (`REQUIRED_PER_SUPERVISOR_DIRECTION`) | **Blocked by `V1PilotUnitCode` Guard** (Descriptive steps `COL-1..4`) | Distinct per-college workspace active in `V2EntityWorkspace.tsx`; docs reconciled |
| `LIBRARY` | `13 / 31 / 35` (`p.4`) | **Operational** (`ACTIVE_V2`) | **Blocked by `V1PilotUnitCode` Guard** (Descriptive steps `LIB-1..4`) | Preserves `LIB-03`/`LIB-04` repeated labels verbatim per source fidelity |
| `COMPUTER_CENTER` | `12 / 30 / 34` (`p.4`) | **Operational** (`ACTIVE_V2`) | **Blocked by `V1PilotUnitCode` Guard** (Descriptive workflow) | Live profile, guide, search, AR/EN, QM dry-runs |
| `ADMISSIONS_REGISTRATION` | `13 / 30 / 36` (`p.5`) | **Operational** (`ACTIVE_V2`) | **Blocked by `V1PilotUnitCode` Guard** (Descriptive workflow) | Live profile, guide, search, AR/EN, QM dry-runs |
| `PROCUREMENT` | `13 / 30 / 36` (`p.5`) | **Operational** (`ACTIVE_V2`) | **Blocked by `V1PilotUnitCode` Guard** (Descriptive workflow) | Live profile, guide, search, AR/EN, QM dry-runs |
| `SCIENTIFIC_RESEARCH` | `13 / 29 / 34` (`p.6`) | **Operational** (`ACTIVE_V2`) | **Blocked by `V1PilotUnitCode` Guard** (Descriptive workflow) | Live profile, guide, search, AR/EN, QM dry-runs |
| `PRESIDENCY_DIWAN` | `12 / 27 / 32` (`p.6`) | **Operational** (`ACTIVE_V2`) | **Blocked by `V1PilotUnitCode` Guard** (Descriptive workflow) | Live profile, guide, search, AR/EN, QM dry-runs |

---

## 6. Documentation Reconciliation (`REQUIRED_PER_SUPERVISOR_DIRECTION`)

Updated all 5 V2 planning/architecture documents in commit `d1e45e1` to remove outdated "deferred college UX" statements and align with supervisor direction (distinct per-college workspace inside the shared React app using the `COLLEGES` `13/32/36` profile):
- `docs/v2/V2_MASTER_SPECIFICATION.md`
- `docs/v2/V2_ENTITY_SPECIFIC_EXPERIENCE_ARCHITECTURE.md`
- `docs/v2/V2_CATALOGUE_SOURCE_REGISTER.md`
- `docs/v2/V2_IMPLEMENTATION_ROADMAP.md`
- `docs/v2/V2_ARCHITECTURE_DECISION_REGISTER.md` (`V2-ADR-011`)

---

## 7. AI Service Test Exclusions & Trust-Boundary Verification

Command (`ai-service/`):
```powershell
.\.venv\Scripts\python.exe -m pytest
```
Result: **`217 passed, 2 skipped, 2 deselected`**

Exact excluded tests and reasons:
1. **Deselected (2)** via `ai-service/pyproject.toml` (`addopts = ["-v", "-m", "not external_fixtures"]`):
   - `test_external_reference_dossier_corpus_inventory` (`ai-service/tests/test_external_reference_corpus.py:16`)
   - `test_external_calibration_scanned_pdf_corpus` (`ai-service/tests/test_external_reference_corpus.py:28`)
   - *Reason:* Require externally supplied university reference/calibration PDFs via `ZU_EXTERNAL_FIXTURES_ENABLED=true`, `ZU_REFERENCE_DIR`, and `ZU_CALIBRATION_DIR`.
2. **Skipped (2)** transparently at runtime because local Ollama daemon / `qwen3:4b-instruct` is offline:
   - `test_langgraph_real_ollama_integration_contract` (`ai-service/tests/test_langgraph_multi_agent.py:414`)
   - `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` (`ai-service/tests/test_multi_agent_integration_matrix.py:376`)
   - *Reason:* Live inference probes skip cleanly without faking AI responses when Ollama is unavailable.

---

## 8. Persistence, Recovery & Security Acceptance Evidence

- **Persistence & WAL Recovery:** Verified by `JsonStorageEngineAndMigrationTests` (including `LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets`), `Stage2ClosureRemediationTests` (`RemediationA_PostFinalizationFreezesAllRelatedCollections`, `RemediationB_ReassigningRecordsIntoOrOutOfFinalizedAudit_IsBlocked`, `RemediationC_GenuinePreparedWalCrash_RestoresCleanlyWithValidManifest`, `RemediationD_FinalizedSnapshot_ValidNoChanges_PreservesIntegrity`), `Stage5LegacyAuditChecklistBackfillTests.Scenario_26_DurablePersistenceAcrossReopenedStore_PreservesUnrelatedCollectionsAndSnapshots`, `Stage6V2CatalogueImportAndActivationTests.Scenario_20_SimulatedWalCrashDuringActivation_RollsBackAllCollectionsCleanly`, and live Playwright `05-restart-persistence.spec.ts`.
- **Security & Authorization:** Verified by `P2AP0SecurityRemediationTests` (`P0A`–`P0D`: object-level authorization, revoked-role enforcement, strict Lead Auditor & scanner fail-closed gates, finalized report immutability), `V2MultiEntityAndSyntheticUsersTests` (`SyntheticV2TestUsers_HasExactly15Identities_AndIsBlockedInProduction` verifying `SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION` in `SyntheticV2TestUsers.cs:57-60`), and live Playwright `01-auth-and-governance.spec.ts` / `08-urgent-review-workflow.spec.ts`.

---

## 9. University-Owned External Dependencies (Outside Project Scope)

The following remain university-owned per `V2_ARCHITECTURE_DECISION_REGISTER.md` and `V2_MASTER_SPECIFICATION.md`:
1. Institutional IAM/SSO identity provider configuration and integration (`V2-ADR-004`).
2. Authoritative malware/security scanning service integration (`V2-ADR-005`).
3. Production server provisioning, TLS, reverse proxy, backup/DR operations, and live production smoke verification (`V2-ADR-006`, `V2-ADR-012`).
4. External university reference/calibration PDF corpus (`external_fixtures`) and target-host Ollama (`qwen3:4b-instruct`) deployment if live AI advisory mode is enabled.
