# TASK V2-05 — Playwright E2E Report

**Branch:** `v2/planning`  
**Live Isolated Servers:** Backend `http://127.0.0.1:5299` (`Users=36`, `Collections=52`, `RecoveryRollbacks=0`) + Vite Frontend `http://127.0.0.1:5174`

---

## 1. Executed Specs & Results

Command:
```powershell
npx playwright test tests/10-v2-multi-entity-operational.spec.ts tests/11-v2-16-colleges-and-30-officials.spec.ts --reporter=list
```
Result: **`3 passed (47.6s)`** (`0` failed, `0` console/page/5xx errors via `attachTelemetry`).

1. **`10-v2-multi-entity-operational.spec.ts` (`16.5s`):** QM switches across all 8 entity tabs, isolates `FAC_IT` vs `FAC_NURSING` audits, schedules & transitions `LIBRARY` audit (`Ready -> EvidenceCollection`), and opens Checklist modal.
2. **`11-v2-16-colleges-and-30-officials.spec.ts` — Test 1 (`18.9s`):** QM inspects and captures screenshots for all **16 official colleges** (`college-FAC_SHARIA.png` .. `college-FAC_TECHNICAL_COLLEGE.png`) + all **7 service/admin entities** (`entity-HEALTH_CENTER.png` .. `entity-PRESIDENCY_DIWAN.png`), schedules a `FAC_DENTISTRY` audit, and verifies `FAC_SHARIA` remains isolated at `0`.
3. **`11-v2-16-colleges-and-30-officials.spec.ts` — Test 2 (`10.6s`):** Logs in via real UI as synthetic college reps `9915` (`FAC_DENTISTRY`), `9922` (`FAC_GRADUATE_STUDIES`), and `9923` (`FAC_TECHNICAL_COLLEGE`), verifies their isolated submissions & real backend guides (`/entities/{code}/guide`), and confirms `9915` receives `403 Forbidden` when requesting `FAC_SHARIA`'s guide.

## 2. Captured Screenshots

`24` PNG screenshots saved in `e2e/test-results/v2-05-screenshots/` (`16` colleges + `7` service/admin entities + `rep-9915-dentistry-guide.png`).
