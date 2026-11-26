# TASK V2-10 — Final Regression, Security, Performance & Backup/Restore Gate Report

**Date:** 2026-11-26  
**Branch:** `v2/planning`  
**Verified RC Code Commit SHA:** `19a3b38a6134db2721213c300955afa9e4c94180` (Backend tests verified on `06a139f435a0a4f30448081f5f345105c57562c1`, identical backend/AI source)  
**Frozen V1 Baseline (`main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  

---

## 1. Automated Test Suites Summary

| Verification Area | Command / Tool | Result | Evidence | Commit SHA |
|---|---|---|---|---|
| Frontend Production Build | `cd frontend && npm run build` | **PASS** (`17.82s`, `0` errors) | Vite 8.3.5 + `tsc -b` (`dist/` generated) | `19a3b38a6134db2721213c300955afa9e4c94180` |
| Frontend Lint | `cd frontend && npm run lint` | **PASS** (`0` errors, `56` warnings) | `oxlint` across `106` files | `19a3b38a6134db2721213c300955afa9e4c94180` |
| Frontend Unit & Integration | `cd frontend && npx vitest run` | **PASS** (`19/19` files, `106/106` tests, `33.46s`) | Includes `safeApiError`, `V2091`, `V209`, `V1UiCompletion`, `SubmissionWorkflow` | `19a3b38a6134db2721213c300955afa9e4c94180` |
| Backend Full Build & Test | `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal` | **PASS** (`775/775` passed, `0` failed, `0` skipped, `6m 58s`) | Covers `Stage2`–`Stage6`, `Dev06AiMasIntegrationTests`, `V2_06`, `Scenarios P–Y` | `06a139f435a0a4f30448081f5f345105c57562c1` (backend code unchanged in `19a3b38`) |
| AI Service Unit & Contract Tests | `cd ai-service && .\.venv\Scripts\python.exe -m pytest -q` | **PASS** (`218` passed, `2` skipped, `2` deselected, `188.36s`) | Skipped/deselected tests require live Ollama LLM | `eeef1c2d2fb6e4a3fe74b91d661eb7430b6e46c9` (AI code unchanged) |
| AI Startup Config Check | `cd ai-service && python -m src.api --check-config` | **PASS** (`Configuration OK`) | Verified SQLite init, registry load, loopback config | `19a3b38a6134db2721213c300955afa9e4c94180` |
| Playwright E2E Non-AI Suite (`01`–`08`, `10`–`18`) | `npx playwright test tests/01-* ... tests/08-* tests/10-* ... tests/18-*` (isolated `tmp-v210-pw`) | **27/28 PASS** (`01`–`06`, `08`, `10`–`18` passed in `9.0m`; `07` had 1 transient Windows file-lock `500` on `unit_submission_attachments.json`) | Clean re-run of `tests/07-*` (`tmp-v210-07`): **PASS (`1/1`, `51.7s`)** | `19a3b38a6134db2721213c300955afa9e4c94180` |
| Playwright E2E AI Spec (`09`) | `e2e/tests/09-ai-multi-agent-e2e.spec.ts` | **NOT RUN** | Local Ollama daemon not running on `127.0.0.1:11434` | `19a3b38a6134db2721213c300955afa9e4c94180` |

---

## 2. Security Gate Results

| Check | Tool / Scope | Result | Findings |
|---|---|---|---|
| Frontend Dependency Audit | `cd frontend && npm audit --audit-level=high` | **PASS** | `found 0 vulnerabilities` |
| Backend Dependency Audit | `cd backend && dotnet list ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj package --vulnerable` | **PASS** | `no vulnerable packages given the current sources` |
| Tracked Source Secret Scan | `git grep -n -E "(BEGIN ... PRIVATE KEY\|AKIA...\|ghp_...\|sk-...)" -- backend frontend ai-service` | **PASS** | `0` matches |
| Authorization, Isolation & Error Safety | `V2InstitutionalAuthorizationMatrixTests` (`P`–`Y`), `18-*` (`23/23` browser), `safeApiError.test.ts` | **PASS** | `0` Critical/High findings; strict allowlisted error mapping active |

---

## 3. Performance, Reliability & Backup/Restore Verification

### Isolated API Performance & Concurrency (`http://127.0.0.1:5299`, 28-E2E-populated JSON store)
- `GET /api/v1/dashboard/v2/overview` (10 samples): `min=145.6ms`, `avg=158.0ms`, `p95=168.8ms`, `max=195.1ms` (`19,772 bytes`)
- `GET /api/v1/organization/units` (10 samples): `min=80.9ms`, `avg=88.1ms`, `p95=101.2ms`, `max=102.2ms` (`5,696 bytes`)
- `GET /api/v1/checklist/entities/FAC_IT/guide` (10 samples): `min=84.1ms`, `avg=92.9ms`, `p95=98.3ms`, `max=112.2ms` (`23,027 bytes`)
- `GET /api/v1/submissions` (10 samples): `min=52.5ms`, `avg=53.8ms`, `p95=55.2ms`, `max=55.8ms` (`6,038 bytes`)
- Concurrent 10-worker burst (`20` requests): `20/20` HTTP `200`, `avg=345.7ms`, `max=510.1ms`
- **Architecture Limitation:** Native JSON storage enforces a single-process exclusive writer lock (`JsonStorage:AllowMultiInstance = false`). External direct writes to state files during active reads can hit Windows file-sharing contention (observed once in `07-*` when `e2e/helpers/db.ts` directly modified `unit_submission_attachments.json`).

### Isolated Backup & Restore Rehearsal (`e2e\tmp-v210-pw` -> `e2e\tmp-v210-restore`)
- `manifest.json` SHA-256 verified identical pre- and post-copy: `C548BE72ADC72300365A358252DFDCB8EFDDC69AE389D52F6048BA3634515658`
- Record counts preserved: `audits.json` (`6`), `unit_submission_requests.json` (`6`), `unit_submission_events.json` (`6`), `institutional_checklists.json` (`6`)
- Restored backend startup: `Collections=52, RecoveryRollbacks=0`, `Users=38, Audits=12`
- Restored API check: `Health: Healthy | V2 Entities: 23 | Audits: 12 | Submissions: 6`
