# TASK V2-09.3 — Final Representative Browser Coverage & Error-Safety Closure Report

**Date:** 2026-11-26  
**Repository:** `mohammad2004-ai/ISO-Project`  
**Target Branch:** `v2/planning`  
**Starting HEAD:** `35635c21ffa1007b69fdf5d420126ab5d16e4769`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

---

## 1. Executive Summary & Final Acceptance Verdict

**Verdict:** **ACCEPTED (Isolated Development/Testing Verification Complete; Production Go-Live Not Claimed)**

`TASK V2-09.3` closed all three remaining verification and hardening gaps identified during the independent review of `TASK V2-09.2`:

1. **23/23 Representative Browser Sessions Passed:** Every one of the 23 operational entities (`16` colleges + `7` administrative/service entities) completed an actual authenticated browser login via `loginViaUi`, verified their dedicated workspace (`dedicated-workspace-{CODE}` for V2 entities; `hc-submissions-workspace` for V1 `HEALTH_CENTER`), opened their entity-aware submissions portal (`unit-submissions-workspace-{CODE}` / `hc-submissions-workspace`), verified Arabic/English names and operational tabs, passed own-unit (`200`) and cross-unit/QM (`403`) API isolation checks using the browser session JWT, and cleanly logged out (`sessionStorage` cleared).
2. **Ambiguous Dual-Role & Inactive-User Attachment Removal Rejection:** Added `Scenario_Y_AmbiguousDualRoleAssignment_CannotRemoveAttachment` and `Scenario_X2_InactiveUser_CannotRemoveAttachment` in `backend/ZU.IsoSystem.Api.Tests/V2InstitutionalAuthorizationMatrixTests.cs`, proving `DELETE /api/v1/submissions/{requestId}/attachments/{attachmentId}` returns `403 Forbidden` with zero attachment mutation and zero `AttachmentRemoved` event written.
3. **Strict Allowlisted Business Error Mapping:** Replaced pattern-based message filtering in `frontend/src/utils/safeApiError.ts` with a strict explicit allowlist of actual backend `SubmissionErrorCodes` and `EvidenceErrorCodes` (`ALLOWLISTED_ERROR_CODES`), applied across all submission-lifecycle components, and verified against hostile backend messages.

---

## 2. Changed Files

| File | Purpose |
|---|---|
| `frontend/src/utils/safeApiError.ts` | Replaced pattern-based filtering with strict explicit `ALLOWLISTED_ERROR_CODES` mapping; unknown/unlisted codes and raw server messages never pass through |
| `frontend/src/utils/__tests__/safeApiError.test.ts` | Added 7 unit tests covering all 15 Workstream C5 requirements (allowlisted codes, unknown 400/422/409 fallbacks, hostile messages, network, bilingual AR/EN) |
| `frontend/src/V2091SubmissionAndErrorStates.test.tsx` | Updated `409` test expectation to verify strict fallback without `errorCode` and allowlisted `SUBMISSION_CONCURRENCY_CONFLICT` |
| `frontend/src/components/submissions/CreateSubmissionRequestModal.tsx` | Replaced raw `err?.message` with `mapSafeApiError(err, isRtl).message` |
| `frontend/src/components/submissions/HealthCenterRequirementsGuide.tsx` | Replaced raw `err.message` with `mapSafeApiError(err, isRtl).message` |
| `frontend/src/components/submissions/QmIncomingSubmissionsView.tsx` | Replaced raw `err?.message` with `mapSafeApiError(err, isRtl).message` |
| `frontend/src/components/submissions/SubmissionReviewModal.tsx` | Replaced all 6 raw `err?.message` catch blocks with `mapSafeApiError(err, isRtl).message` |
| `backend/ZU.IsoSystem.Api.Tests/V2InstitutionalAuthorizationMatrixTests.cs` | Added `Scenario_X2_InactiveUser_CannotRemoveAttachment` and `Scenario_Y_AmbiguousDualRoleAssignment_CannotRemoveAttachment` |
| `e2e/tests/18-v2-09-3-all-23-representative-browser-verification.spec.ts` | Added 23-representative authenticated browser verification suite |
| `docs/v2/reviews/TASK_V2-09-3_FINAL_REPRESENTATIVE_BROWSER_AND_ERROR_SAFETY_REPORT.md` | This acceptance report |

---

## 3. Authoritative 23-Entity Inventory & Representative Resolution Method

- **Backend Inventory Parity:** Verified `GET /api/v1/dashboard/v2/overview` returns `23` operational entities (`16` colleges + `7` administrative/service entities) and `GET /api/v1/organization/units` returns `25` units (the `23` operational entities plus the `2` non-operational structural units `ROOT` and `ACADEMIC_AFFAIRS`).
- **Representative Resolution Method:**
  - **22 V2 Entities:** Resolved dynamically from `GET /api/v1/unit-representatives` (`activeAssignments` filtered by `unitCode`, `isActive === true`, `revokedAtUtc == null`, `roleName === 'ROLE_UNIT_REPRESENTATIVE'`, and non-empty `employeeNumber`).
  - **V1 `HEALTH_CENTER`:** Resolved dynamically from `GET /api/v1/health-center-rep` (`hasActiveRep` + `employeeNumber`); when unassigned in a fresh isolated store, assigned an eligible candidate from `GET /api/v1/health-center-rep/candidates` (`48920` / `samer.khaled` or first non-conflicting eligible candidate) with `ROLE_HEALTH_CENTER_REP` via `POST /api/v1/health-center-rep/assign`.
  - **Authenticated Browser Identity Verification:** Each browser session verified `/api/v1/auth/me` returned the expected `employeeNumber` and role (`ROLE_HEALTH_CENTER_REP` for `HEALTH_CENTER`; `ROLE_UNIT_REPRESENTATIVE` for all 22 V2 entities).

---

## 4. 23-Entity Representative Browser Verification Matrix

All 23 entities below passed in `e2e/tests/18-v2-09-3-all-23-representative-browser-verification.spec.ts` (`1/1` passed in `1.9m` during the combined `07/13/16/17/18` run):

| # | Entity Code | Representative Identity Verified | Browser Login | Correct Workspace | Correct Submission Portal | Correct Entity Scope (`200` own / `403` foreign & QM) | V1/V2 Role Correct | Result |
|---|---|---|---|---|---|---|---|---|
| 1 | `FAC_SHARIA` | Active `/unit-representatives` rep (`9908`) | Passed | Passed (`dedicated-workspace-FAC_SHARIA`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_SHARIA`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 2 | `FAC_ARTS` | Active `/unit-representatives` rep (`9909` / `9904`) | Passed | Passed (`dedicated-workspace-FAC_ARTS`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_ARTS`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 3 | `FAC_ECON_ADMIN` | Active `/unit-representatives` rep (`9910`) | Passed | Passed (`dedicated-workspace-FAC_ECON_ADMIN`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_ECON_ADMIN`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 4 | `FAC_EDU` | Active `/unit-representatives` rep (`9911`) | Passed | Passed (`dedicated-workspace-FAC_EDU`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_EDU`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 5 | `FAC_LAW` | Active `/unit-representatives` rep (`9912`) | Passed | Passed (`dedicated-workspace-FAC_LAW`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_LAW`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 6 | `FAC_ARTS_DESIGN` | Active `/unit-representatives` rep (`9913`) | Passed | Passed (`dedicated-workspace-FAC_ARTS_DESIGN`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_ARTS_DESIGN`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 7 | `FAC_MEDIA` | Active `/unit-representatives` rep (`9914`) | Passed | Passed (`dedicated-workspace-FAC_MEDIA`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_MEDIA`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 8 | `FAC_DENTISTRY` | Active `/unit-representatives` rep (`9915`) | Passed | Passed (`dedicated-workspace-FAC_DENTISTRY`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_DENTISTRY`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 9 | `FAC_PHARMACY` | Active `/unit-representatives` rep (`9916`) | Passed | Passed (`dedicated-workspace-FAC_PHARMACY`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_PHARMACY`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 10 | `FAC_NURSING` | Active `/unit-representatives` rep (`9917`) | Passed | Passed (`dedicated-workspace-FAC_NURSING`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_NURSING`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 11 | `FAC_ALLIED_MEDICAL` | Active `/unit-representatives` rep (`9918`) | Passed | Passed (`dedicated-workspace-FAC_ALLIED_MEDICAL`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_ALLIED_MEDICAL`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 12 | `FAC_SCIENCE` | Active `/unit-representatives` rep (`9919`) | Passed | Passed (`dedicated-workspace-FAC_SCIENCE`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_SCIENCE`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 13 | `FAC_IT` | Active `/unit-representatives` rep (`9920`) | Passed | Passed (`dedicated-workspace-FAC_IT`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_IT`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 14 | `FAC_TECH_ENG` | Active `/unit-representatives` rep (`9921`) | Passed | Passed (`dedicated-workspace-FAC_TECH_ENG`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_TECH_ENG`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 15 | `FAC_GRADUATE_STUDIES` | Active `/unit-representatives` rep (`9922`) | Passed | Passed (`dedicated-workspace-FAC_GRADUATE_STUDIES`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_GRADUATE_STUDIES`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 16 | `FAC_TECHNICAL_COLLEGE` | Active `/unit-representatives` rep (`9923`) | Passed | Passed (`dedicated-workspace-FAC_TECHNICAL_COLLEGE`, RTL+LTR) | Passed (`unit-submissions-workspace-FAC_TECHNICAL_COLLEGE`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 17 | `HEALTH_CENTER` | Active `/health-center-rep` (`48920`) | Passed | Passed (`hc-submissions-workspace`) | Passed (`hc-submissions-workspace`, `HEALTH_CENTER` badge) | Passed | `ROLE_HEALTH_CENTER_REP` | **Passed (Browser + API + Spec `07`)** |
| 18 | `LIBRARY` | Active `/unit-representatives` rep (`9924`) | Passed | Passed (`dedicated-workspace-LIBRARY`, RTL+LTR) | Passed (`unit-submissions-workspace-LIBRARY`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 19 | `COMPUTER_CENTER` | Active `/unit-representatives` rep (`9925`) | Passed | Passed (`dedicated-workspace-COMPUTER_CENTER`, RTL+LTR) | Passed (`unit-submissions-workspace-COMPUTER_CENTER`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 20 | `ADMISSIONS_REGISTRATION` | Active `/unit-representatives` rep (`9926`) | Passed | Passed (`dedicated-workspace-ADMISSIONS_REGISTRATION`, RTL+LTR) | Passed (`unit-submissions-workspace-ADMISSIONS_REGISTRATION`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 21 | `PROCUREMENT` | Active `/unit-representatives` rep (`9927`) | Passed | Passed (`dedicated-workspace-PROCUREMENT`, RTL+LTR) | Passed (`unit-submissions-workspace-PROCUREMENT`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 22 | `SCIENTIFIC_RESEARCH` | Active `/unit-representatives` rep (`9928`) | Passed | Passed (`dedicated-workspace-SCIENTIFIC_RESEARCH`, RTL+LTR) | Passed (`unit-submissions-workspace-SCIENTIFIC_RESEARCH`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |
| 23 | `PRESIDENCY_DIWAN` | Active `/unit-representatives` rep (`9929`) | Passed | Passed (`dedicated-workspace-PRESIDENCY_DIWAN`, RTL+LTR) | Passed (`unit-submissions-workspace-PRESIDENCY_DIWAN`) | Passed | `ROLE_UNIT_REPRESENTATIVE` | **Passed (Browser + API)** |

---

## 5. Backend Attachment-Removal & Actor-Role Attribution Evidence

All scenarios in `backend/ZU.IsoSystem.Api.Tests/V2InstitutionalAuthorizationMatrixTests.cs` executed and passed inside the full `dotnet test` run (`775/775`):

- **Scenario P & Q:** V1 (`ROLE_HEALTH_CENTER_REP`) and V2 (`ROLE_UNIT_REPRESENTATIVE`) submission actor attribution.
- **Scenario R & S:** Cross-unit mutation rejection and invalid/ambiguous draft save rejection.
- **Scenario T:** All-23 operational entity backend submission and actor-role matrix.
- **Scenario U:** V1 `HEALTH_CENTER` attachment removal persists `AttachmentRemoved` with `ActorRole = ROLE_HEALTH_CENTER_REP`.
- **Scenario V:** V2 `FAC_IT` attachment removal persists `AttachmentRemoved` with `ActorRole = ROLE_UNIT_REPRESENTATIVE`.
- **Scenario W:** Cross-unit `LIBRARY` attachment removal on `FAC_IT` draft returns `403 Forbidden`, preserves attachment (`IsRemoved == false`), and writes no `AttachmentRemoved` event.
- **Scenario X:** Revoked assignment (`RevokedAtUtc != null`) attempting `DELETE /api/v1/submissions/{requestId}/attachments/{attachmentId}` returns `403 Forbidden`, preserves attachment, and writes no `AttachmentRemoved` event.
- **Scenario X2:** Inactive user (`IsActive == false`) attempting `DELETE /api/v1/submissions/{requestId}/attachments/{attachmentId}` returns `403 Forbidden`, preserves attachment, and writes no `AttachmentRemoved` event.
- **Scenario Y:** Ambiguous dual-role assignment (`ROLE_HEALTH_CENTER_REP` + `ROLE_UNIT_REPRESENTATIVE` simultaneously active on `HEALTH_CENTER`) attempting `DELETE /api/v1/submissions/{requestId}/attachments/{attachmentId}` returns `403 Forbidden`, preserves attachment (`IsRemoved == false`), keeps `Revisions.Count == 1`, keeps original `AttachmentUploaded` event intact, and writes zero `AttachmentRemoved` events.

---

## 6. Strict Allowlisted Error Mapping Evidence

- `frontend/src/utils/safeApiError.ts` contains **no** regex diagnostic blocklist and **never** returns `err.message` or `errData.message`.
- Only recognized codes from `SubmissionErrorCodes` and `EvidenceErrorCodes` in `ALLOWLISTED_ERROR_CODES` map to specific authored Arabic/English messages.
- Unlisted `400`/`422` codes map strictly to the authored validation fallback; unlisted `409` codes map strictly to the authored conflict fallback; `401`, `403`, `404`, `413`/`429`, `5xx`, and network errors map to fixed authored bilingual messages.
- Hostile backend payloads (`System.NullReferenceException at SubmissionService.cs:402`, `SQLite IO error at /var/data/private`, `Npgsql.PostgresException: password=super-secret-value`, `Bearer fake-token`, `Internal storage path: /home/server/data`, `An unfamiliar internal message that passes the old pattern filter`) are verified in `frontend/src/utils/__tests__/safeApiError.test.ts` to never appear in rendered output.

---

## 7. Verification Commands & Observed Results

| Check | Command | Exit Code | Result |
|---|---|---|---|
| Frontend Build | `cd frontend && npm run build` | `0` | **Passed** (`806ms`, `0` errors) |
| Frontend Lint | `cd frontend && npm run lint` | `0` | **Passed** (`0` errors) |
| Frontend Vitest | `cd frontend && npx vitest run` | `0` | **Passed** (`19/19` files, `106/106` tests, `13.74s`) |
| Backend Full Build & Test | `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal` | `0` | **Passed** (`775/775`, `0` failed, `0` skipped, `5m 57s`, without `--no-build`) |
| Playwright E2E Targeted Regression (`07`, `13`, `16`, `17`, `18`) | `npx playwright test tests/07-* tests/13-* tests/16-* tests/17-* tests/18-*` (isolated JSON storage `e2e\tmp-v2093-pw`) | `0` | **Passed** (`6/6` tests passed in `4.4m`; `18-*` verified 23/23 browser sessions in `1.9m`) |
| Playwright E2E AI Spec (`09`) | `e2e/tests/09-*` | — | **Not executed** (Ollama / Python AI runtime not started) |
| Remaining Non-Submission Specs (`01`–`06`, `08`, `10`–`12`, `14`–`15`) | Previously passed on V2-09.2 baseline (`25/25` non-AI); not re-run in V2-09.3 | — | **Not re-run in V2-09.3** |

---

## 8. Safety, Isolation, and Baseline Confirmations

- **Production Data & University Infrastructure:** Untouched. All Playwright runs used an isolated temporary Native JSON storage directory (`e2e\tmp-v2093-pw`), which was deleted before commit.
- **Synthetic Identities:** Preserved at the approved 30-user Development/Testing inventory; never seeded into Production.
- **Historical Events & Records:** No historical submission events, evidence, attachments, revisions, or audit records were rewritten or deleted.
- **Frozen V1 Baseline:** `main` and `origin/main` remain untouched at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
- **Remaining Limitations:** AI E2E (`09-*`) was not executed in this task because the local Ollama/Python AI service was not started; university Production Go-Live approval is outside the scope of local isolated verification.
