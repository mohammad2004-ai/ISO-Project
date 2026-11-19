# PostgreSQL Backend Integration Report — V1

**Target Backend:** `.NET 10` (`ZU.IsoSystem.Api`)  
**Isolated API Endpoint:** `http://127.0.0.1:5199`  
**Isolated Database:** `PostgreSQL 18.6` on `127.0.0.1:55432` (`zu_iso_v1_verify_20261113_2130`, role `zu_iso_v1_verify_role`)  
**Operational Scope Verified:** `ROLE_QUALITY_MANAGER` sole V1 operational user; `HEALTH_CENTER` sole pilot unit

---

## 1. Execution Method & Scope Clarification

Because all **9 PostgreSQL integration test suites (`151` tests)** aborted at startup against `zu_iso_v1_verify_20261113_2130` due to hardcoded `'zu_iso_test_db'` safety guards in `TestWebApplicationFactory.cs` and `V14_1_ScannerPostgreSqlIntegrationTests.cs`, real PostgreSQL backend integration was verified by:
1. Running `ZU.IsoSystem.Api` live on `http://127.0.0.1:5199` backed by the isolated PostgreSQL `18.6` database.
2. Executing authenticated and unauthenticated HTTP requests end-to-end through ASP.NET Core controllers, EF Core `Npgsql`, stored functions, and PostgreSQL triggers.
3. Restarting the API process (`task-10450` -> `task-10500`) and verifying persistent PostgreSQL state across restart.

*(Note: Phase 3 excluded offline tests passed `313/313` in Phase 7 and Vitest passed `56/56`, but offline InMemory tests are NOT treated as PostgreSQL verification evidence.)*

---

## 2. Live API + PostgreSQL 18.6 Verified Workflows (Passed)

| Area | Endpoint(s) & Operations Executed | HTTP Status | Observed PostgreSQL Result |
|---|---|---|---|
| Health | `GET /api/v1/health` | `200` | `Healthy` / `Connected` |
| Auth Boundary | Unauthenticated `GET /api/v1/audits`, invalid credentials on `POST /api/v1/auth/login` | `401` | Rejected as required |
| Authentication | `POST /api/v1/auth/login` (`41082`, `42015`, `43108`), `GET /api/v1/auth/me` | `200` | JWT issued and resolved against PostgreSQL user table |
| Reference Read APIs | `GET /api/v1/organization/units`, `/standards`, `/standards/{id}/catalog`, `/audit-cycles`, `/quality-officers`, `/policies` | `200` | Read cleanly from PostgreSQL |
| V1 Role Governance | Non-QM Lead/QO `POST /api/v1/audits`; QO `POST /api/v1/quality-officers/appoint` | `403` | Rejected (`ROLE_QUALITY_MANAGER` sole V1 operator) |
| V1 Scope Governance (`Audits` & `Policies`) | `POST /api/v1/audits` and `POST /api/v1/policies` targeting non-pilot unit `FAC_IT` | `403` | Rejected (`AUDIT_SCOPE_VIOLATION`, `POLICY_SCOPE_VIOLATION`) |
| Quality Officers CRUD | `POST /api/v1/quality-officers/appoint` & remove endpoint for `HEALTH_CENTER` | `201` / `200` | Appointment & removal persisted (`HC Officer=سامر خالد`) |
| Standards Ratification | Empty catalog `ISO_21001_2025` ratify; `PENDING` decree ratify | `400` | Rejected (`T04_CATALOG_EMPTY_OR_MISSING`, `T04_CATALOG_NOT_RATIFIED`) |
| Standards Ratification | Valid `ISO_9001_2015` ratify | `200` | Persisted cleanly |
| Audit Creation & Idempotency | `POST /api/v1/audits` (`HEALTH_CENTER`), duplicate idempotency key replay | `201` / `200` | Created cleanly; replay returned `200` with `isReplay=true` |
| Audit Lifecycle & Transitions | `T-01` without lead auditor rejected (`400 LEAD_AUDITOR_REQUIRED`), `PATCH /lead-auditor` (`200`), `T-01` (`200`), invalid `Ready->Closed` (`409 INVALID_TRANSITION_SEQUENCE`), `PUT /scope/classifications` (`200`), `T-02` (`200`), `T-03` (`200`) | `400`/`409`/`200` | Enforced state machine and persisted `AuditStatus=Assessment`, `Transitions=4`, `Scope=5/5` |
| Evidence Document Metadata | `POST /api/v1/evidence/documents` | `201` | Document metadata persisted (`uq_unit_doc_code` active) |
| Audit Findings | `POST /api/v1/audits/{id}/findings` | `200` | Finding persisted cleanly |
| CAP Event Store & Projections | `POST /api/v1/cap/events` (`ActionAssigned` + replay `200`; illegal `ActionVerifiedAndClosed` `409 CAP_ILLEGAL_STATE_TRANSITION`; `ActionPlanSubmitted` `200`; `ActionPlanApproved` `200`), `GET /cap/findings/{id}/projection?auditId=...` (`200`), `GET /cap/findings/{id}/events?auditId=...` (`200`), `POST /cap/findings/{id}/rebuild-projection?auditId=...` (`200`) | `200`/`409` | Event store + projections verified (`3` CAP events, `PlanApproved`, `seq=3`) |
| Policies Lifecycle & Protection | Create policy, version, upload PDF, link requirement, link audit, archive | `201`/`200` | `Policies=2` persisted cleanly |
| Policy Delete Protection | `DELETE /api/v1/policies/{id}` | `409` | Rejected (`POLICY_DESTRUCTIVE_DELETE_FORBIDDEN`) |
| AI Offline Graceful Degradation | `GET /api/v1/audits/{id}/ai-status` (with Python MAS offline) | `200` | Returned `SERVICE_UNAVAILABLE` payload gracefully without 500 |
| Cross-Restart Persistence | API stopped (`task-10450`) and restarted (`task-10500`) | `200` | Retained `Health=Healthy/Connected`, `AuditStatus=Assessment`, `Transitions=4`, `Scope=5/5`, `CAP events=3 (PlanApproved, seq=3)`, `Policies=2`, `HC Officer=سامر خالد` |

---

## 3. Critical Live PostgreSQL Integration Failures Discovered

### 3.1 `evidence_versions.audit_id` Missing Schema Column — P0 Blocker (`HTTP 500`)
All live API requests touching `EvidenceVersions` in PostgreSQL threw unhandled **HTTP `500`** `Npgsql.PostgresException (42703): column e.audit_id does not exist`:
- `POST /api/v1/evidence/upload` -> `500`
- `GET /api/v1/evidence/documents` -> `500`
- `GET /api/v1/evidence/audits/{id}` -> `500`
- `GET /api/v1/evidence/audits/{id}/versions` -> `500`
- `GET /api/v1/evidence/documents/{docId}/versions` -> `500`
- `POST /api/v1/audits/{id}/report/preview` -> `500`
- `GET /api/v1/audits/{id}/report` -> `500`
- `GET /api/v1/dashboard/metrics` (once `recentAudits.Count > 0`) -> `500` (`DashboardService.cs:120-124` queries `_db.EvidenceVersions.AsNoTracking().Where(v => v.AuditId.HasValue && recentAuditIds.Contains(v.AuditId.Value))` whenever recent audits exist; previously returned `200` only while 0 audits existed)

### 3.2 `AuditService.CreateOrGetScopeSnapshotAsync` EF Core LINQ Translation Crash — P0 Blocker (`HTTP 500`)
- `POST /api/v1/audits/{id}/scope/ratify` threw **HTTP `500` `System.InvalidOperationException`**.
- **Exact Source Location (`AuditService.cs:2005-2010`):**
  ```csharp
  var catalogRequirements = await _db.IsoRequirements.Include(r => r.IsoClause).AsNoTracking().Where(r => r.IsoClause.IsoStandardId == isoStandardId).OrderBy(r => r.RequirementCode, StringComparer.Ordinal).ToListAsync();
  ```
- **Root Cause:** Passing `StringComparer.Ordinal` to `.OrderBy(...)` on an `IQueryable<IsoRequirement>` before `.ToListAsync()` cannot be translated to SQL by Npgsql. This defect was completely masked by EF Core InMemory offline tests.

### 3.3 `QualityOfficerService.AppointOfficerAsync` Missing V1 Pilot Unit Enforcement — P1 Governance Gap
- `POST /api/v1/quality-officers/appoint` allowed `ROLE_QUALITY_MANAGER` to appoint a Quality Officer on non-pilot unit `FAC_IT` (`HTTP 201`), contradicting the V1 governance rule restricting active mutations to `HEALTH_CENTER` (`AuditService` and `PolicyService` properly returned `403`). The synthetic `FAC_IT` appointment created during testing was subsequently removed via `/remove` (`HTTP 200`).

### 3.4 Phase 3 Automated Test Suite Exclusion Gap
- All `151` tests across the 9 PostgreSQL suites failed immediately with `InvalidOperationException` because `TestWebApplicationFactory.cs` and `V14_1_ScannerPostgreSqlIntegrationTests.cs` reject non-`zu_iso_test_db` database names, leaving automated test execution unverified against the isolated PostgreSQL instance.

