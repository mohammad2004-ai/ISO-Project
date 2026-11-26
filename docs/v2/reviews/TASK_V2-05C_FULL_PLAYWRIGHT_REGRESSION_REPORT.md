# TASK V2-05-C — Full Playwright Regression Closure Report

**Isolated Live Environment:**
- Backend: `http://127.0.0.1:5299` (`ASPNETCORE_ENVIRONMENT=Development`, `JsonStorage__StorageRootPath` = isolated temp directory, `ZU_JSON_STORAGE_ROOT` = same isolated temp directory)
- Frontend: `http://127.0.0.1:5174` (`VITE_API_PROXY_TARGET=http://127.0.0.1:5299`)

---

## 1. Non-AI Playwright Regression Suite (Specs `01`–`08` and `10`–`13`)

**Result: `21 / 21 PASSED (6.6m)`** (`0` failed, `0` skipped):

| Spec | Tests | Status | Notes |
| :--- | :---: | :--- | :--- |
| `01-auth-and-governance.spec.ts` | 5 | **5 / 5 Passed** | Aligned Test 5 non-operational unit check from `FAC_IT` (now operational college) to `PRESIDENCY` |
| `02-standards-and-scope.spec.ts` | 3 | **3 / 3 Passed** | Standards honesty, decree check, scope snapshot |
| `03-health-center-full-workflow-and-scanner.spec.ts` | 1 | **1 / 1 Passed** | Full HC Draft -> Closed workflow + scanner + CAP + report |
| `04-rtl-ltr-visual.spec.ts` | 2 | **2 / 2 Passed** | Desktop-1440 & laptop-1024 RTL/LTR layout |
| `05-restart-persistence.spec.ts` | 1 | **1 / 1 Passed** | Persistence verified across backend restart |
| `06-official-checklist-and-report-alignment.spec.ts` | 1 | **1 / 1 Passed** | Official 13/31/36 HC checklist & PDF/DOCX exports |
| `07-health-center-submission-workflow.spec.ts` | 1 | **1 / 1 Passed** | HC Rep lifecycle + 7-state submission workflow |
| `08-urgent-review-workflow.spec.ts` | 2 | **2 / 2 Passed** | Urgent review & non-QM gating |
| `10-v2-multi-entity-operational.spec.ts` | 1 | **1 / 1 Passed** | V2 8-entity profiles + `FAC_IT` vs `FAC_NURSING` + `LIBRARY` |
| `11-v2-16-colleges-and-30-officials.spec.ts` | 2 | **2 / 2 Passed** | All 16 colleges + 7 entities + `9915`/`9922`/`9923` isolation |
| `12-v2-05a-qm-command-center.spec.ts` | 1 | **1 / 1 Passed** | University-wide QM Command Center + RTL/LTR + 5 screenshots |
| `13-v2-05b-authorization-and-rep-lifecycle.spec.ts` | 1 | **1 / 1 Passed** | Rep replacement lifecycle + all 16 college reps (`9908`–`9923`) isolation |

---

## 2. External/Offline AI Runtime Spec (`09-ai-multi-agent-e2e.spec.ts`)

- Executed in full `npx playwright test --reporter=list` run (`task-28320`): **0 / 3 passed, 3 failed (blocked by offline Ollama / Python AI multi-agent runtime)**.
- Kept separate from non-AI application regression results per Section 7.4; AI architecture and enhancement remain reserved for the dedicated AI task.
