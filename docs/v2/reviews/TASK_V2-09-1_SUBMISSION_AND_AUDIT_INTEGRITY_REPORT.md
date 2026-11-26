# TASK V2-09.1 — Entity Representative Submission & Audit-Trail Integrity Closure Report

- **Date:** 2026-11-26
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Target Branch:** `v2/planning`
- **Starting HEAD:** `f07c4035e730035b152b90f8562aa07a9e7096bf`
- **Frozen V1 Baseline (`main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (verified untouched)

---

## 1. Exact Scope & Files Changed

### Frontend
- Created [UnitSubmissionsWorkspace.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/submissions/UnitSubmissionsWorkspace.tsx): Entity-aware submission workspace receiving explicit `unit: OrganizationalUnit` (`unit.id`, `unit.code`, `unit.nameAr`, `unit.nameEn`), authenticated `currentUser`, `isRtl`, and permitted callbacks; calls `listSubmissions({ unitId: unit.id })` and `fetchSubmissionSummary(unit.id)`; distinguishes `loading`, `forbidden` (`401`/`403`), `error` (+ retry), and `success` (empty vs populated).
- Updated [HealthCenterSubmissionsWorkspace.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/submissions/HealthCenterSubmissionsWorkspace.tsx): Preserved as V1 Health Center compatibility adapter over `UnitSubmissionsWorkspace` (`compatibilityTestId="hc-submissions-workspace"`).
- Updated [EntityEvidenceComponents.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/EntityEvidenceComponents.tsx): Replaced `HealthCenterSubmissionsWorkspace` with `UnitSubmissionsWorkspace` for V2 representatives and wired `DomainStatusBanner` for QM evidence/submission loading/error/forbidden states.
- Updated [api.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts): Added optional `unitId?: string` query parameter to `fetchSubmissionSummary(unitId?)` and `listSubmissions({ auditId?, status?, unitId? })`.
- Created [DomainStatusBanner.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/DomainStatusBanner.tsx) and updated [entityWorkspaceTypes.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/registry/entityWorkspaceTypes.ts), [useEntityWorkspaceData.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/useEntityWorkspaceData.ts), [EntityWorkspaceBody.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/EntityWorkspaceBody.tsx), [EntityOverviewComponents.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/EntityOverviewComponents.tsx), [EntityFindingsComponents.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/EntityFindingsComponents.tsx), [EntityPolicyComponents.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/EntityPolicyComponents.tsx), and [EntityReportComponents.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/entities/shared/EntityReportComponents.tsx) so failed or forbidden backend calls are never converted to empty states and stale entity data is cleared on entity switch.
- Created [V2091SubmissionAndErrorStates.test.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/V2091SubmissionAndErrorStates.test.tsx).

### Backend
- Updated [SubmissionService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/SubmissionService.cs):
  - Added `ResolveSubmissionActorRoleAsync(Guid callerUserId, Guid organizationalUnitId, CancellationToken cancellationToken)` resolving active user, active operational unit, and unrevoked assignment for the exact `organizationalUnitId`.
  - Replaced all 4 hardcoded `CallerAccessContext.HealthCenterRepRole` event attributions (`DraftSaved`, `AttachmentUploaded`, `AttachmentRemoved`, `Submitted`/`Resubmitted`) with `actorRole`.
  - Rejects missing, revoked, inactive, cross-unit, non-HC `ROLE_HEALTH_CENTER_REP`, and ambiguous dual-role assignments with `SubmissionForbiddenException` (`403 Forbidden`), without ever falling back to `ROLE_HEALTH_CENTER_REP`.
  - Historical `UnitSubmissionEvents` records were **not** rewritten or deleted.
- Updated [V2InstitutionalAuthorizationMatrixTests.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/V2InstitutionalAuthorizationMatrixTests.cs): Added `Scenario_P` (V1 HC Rep attribution), `Scenario_Q` (V2 Unit Rep attribution), `Scenario_R` (cross-unit mutation rejection + zero events written), `Scenario_S` (invalid/revoked/inactive/ambiguous assignment rejection), and `Scenario_T` (all **23** operational entities executing submission guide/list/draft/submit with exact `ActorRole` persistence and cross-entity `403` isolation).

### End-to-End Playwright
- Updated [11-v2-16-colleges-and-30-officials.spec.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/11-v2-16-colleges-and-30-officials.spec.ts) (`unit-submissions-workspace-FAC_DENTISTRY`) and [03-health-center-full-workflow-and-scanner.spec.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/03-health-center-full-workflow-and-scanner.spec.ts).
- Created [16-v2-09-1-representative-submission-integrity.spec.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/16-v2-09-1-representative-submission-integrity.spec.ts).

---

## 2. Executed Test Commands & Observed Results

| Suite | Command | Scope | Result |
|---|---|---|---|
| Frontend Build | `npm run build` (`tsc -b && vite build`) | Full TypeScript & Vite production bundle | **Passed** (`0` errors, `1.21s`) |
| Frontend Lint | `npm run lint` (`oxlint`) | Full frontend codebase | **Passed** (`0` errors) |
| Frontend Vitest | `npx vitest run` | `18` files (incl. `V2091SubmissionAndErrorStates.test.tsx`) | **97 / 97 passed** (`0` failed) |
| Backend xUnit (without `--no-build`) | `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal` | Full suite + `Scenario_P`..`Scenario_T` (all `23` entities) | **769 / 769 passed** (`0` failed, `0` skipped, `5m 29s`) |
| Non-AI Playwright E2E (`01`–`08`, `10`–`15`) | `npx playwright test tests/01-* ... tests/08-* tests/10-* ... tests/15-*` | `14` specs against isolated JSON storage | **24 / 24 passed** (`0` failed) |
| V2-09.1 Playwright E2E (`16`) | `npx playwright test tests/16-*` | `FAC_IT` (`9920`), `LIBRARY` (`9924`), `PROCUREMENT` (`9927`), `500`+retry, actor role, LTR/mobile, `403` cross-entity | **1 / 1 passed** (`13.2s`) |
| AI Playwright E2E (`09`) | `09-ai-assistant-and-retrieval-e2e.spec.ts` | Ollama + Python AI service | **Not executed** (local AI runtime not started; AI remains optional & isolated) |

---

## 3. Governance & Safety Confirmations

1. **Historical Integrity:** Zero historical `UnitSubmissionEvents`, revisions, attachments, or audit records were rewritten or deleted.
2. **Production Safety:** All tests executed strictly against isolated JSON storage (`e2e/tmp-v2091-pw`, deleted after run); no production records, credentials, or database platforms were modified.
3. **V1 Freeze:** `main` remains `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
4. **Final Acceptance Verdict:** **ACCEPTED** — the full institutional identity chain (`Authenticated User → Active Role Assignment → Organizational Unit → Dedicated Workspace → Backend Authorization → Persistent Submission → Historical Audit Event`) is verified end-to-end.
