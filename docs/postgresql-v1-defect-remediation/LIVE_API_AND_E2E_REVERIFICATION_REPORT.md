# Live API & Frontend Reverification Report

## 1. Live `.NET` API Runtime Verification Against PostgreSQL 18.6

**Target:** `ZU.IsoSystem.Api` bound to loopback `http://127.0.0.1:5199` connected to disposable `zu_iso_test_db` on `127.0.0.1:55433` (`zu_iso_test_user` & `zu_iso_scanner_worker`).

| Check / Endpoint | Observed HTTP Status / Result | Verified Behavior |
|---|---|---|
| `GET /api/v1/health` | `200 OK` | Database connection healthy against PG 18.6 |
| `POST /api/v1/auth/login` (`employeeNumber: "41082"`) | `200 OK` | JWT issued for `qm.dev` (`ROLE_QUALITY_MANAGER`) |
| `GET /api/v1/dashboard/metrics` | `200 OK` | No `42703` SQL error |
| `GET /api/v1/evidence/documents?unitId=66666666-...` | `200 OK` | `HEALTH_CENTER` document list returned |
| `POST /api/v1/evidence/documents` (`PRESIDENCY`) | `403 Forbidden` | Non-pilot unit creation properly blocked |
| `POST /api/v1/evidence/documents` (`HEALTH_CENTER`) | `201 Created` | Created document `fe5ed652-f813-4f3a-a205-22778bcfe856` |
| `POST /api/v1/evidence/upload` (PDF + `RevisionReason`) | `200 OK` | Version `49c9376f-...` stored with `auditId = 66666666-aaaa-bbbb-cccc-000000000001`, `fileSecurityScanStatus = PendingScan` |
| `GET /api/v1/evidence/audits/{id}` | `200 OK` | `evidence_versions.audit_id` join succeeds (`V1-PG-01` resolved) |
| `GET /api/v1/evidence/audits/{id}/versions` | `200 OK` | Returns persisted audit evidence versions |
| `GET /api/v1/evidence/documents/{docId}/versions` | `200 OK` | Returns version history without `42703` |
| `GET /api/v1/audits/{id}/report/preview` | `200 OK` | Report preview executes cleanly against PG |
| `GET /api/v1/audits/{id}/report` | `200 OK` | Structured report endpoint executes cleanly against PG |
| `POST /api/v1/audits` (`HEALTH_CENTER`) -> `POST /scope/ratify` | `201 Created` -> `400 T04_CATALOG_NOT_RATIFIED` | `EnsureFrozenScopeSnapshotAsync` executes cleanly without HTTP 500 `StringComparer.Ordinal` exception (`V1-PG-02` resolved) |
| `POST /api/v1/quality-officers/appoint` & `/remove` (`FAC_IT`) | `201 Created` -> `200 OK` | Central university-wide QM QO governance verified (`V1-PG-06` compliant by design) |
| **Cross-Restart Persistence Check** (API process stopped & restarted) | `200 OK` | `POST_RESTART_DOC_VERSIONS_COUNT=1`, `AUDIT_ID=66666666-aaaa-bbbb-cccc-000000000001`, `SCAN_STATUS=PendingScan`; `GET /api/v1/audits/{id}` returned `status=Ready` |

## 2. Frontend Verification (`frontend/`)

Executed after all backend edits:
- **`npm test`** (`vitest run --config vitest.config.ts`): **7 test files passed, 56/56 tests passed (exit `0`)**.
- **`npm run lint`** (`oxlint`): **0 errors, 25 warnings across 35 files (exit `0`)**.
- **`npm run build`** (`tsc -b && vite build`): **Succeeded cleanly in `1.10s` (exit `0`)**, emitting `dist/index.html`, `dist/assets/index-BWCc504m.css`, and `dist/assets/index-C6H8GsZe.js`.
- **Playwright / Browser E2E Note:** No `playwright.config.*` E2E test suite exists in the repository; live Chromium UI E2E against a running dev server was not executed in this remediation phase.

