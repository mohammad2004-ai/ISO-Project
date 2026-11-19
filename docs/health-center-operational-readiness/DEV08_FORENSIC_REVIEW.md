# DEV-08 Forensic Review — Health Center Operational Readiness & Authorization Gate

**Repository:** `C:\Users\moham\Desktop\ISO Frontend`  
**Phase:** DEV-08 — Health Center Operational Readiness & Authorization Gate  
**Target Environment:** .NET 10 / React 19 + TypeScript / PostgreSQL 18.6  
**Review Mode:** Source-code inspection, schema & constraint inspection, live disposable PostgreSQL 18.6 execution, and Chromium E2E acceptance.

---

## 1. Executive Summary of Workstream Findings (A–E)

A full forensic engineering inspection of DEV-07 across backend controllers, application services, Entity Framework/PostgreSQL constraints, database migrations/rollbacks, frontend React modals, Vitest tests, .NET tests, and Playwright E2E tests confirmed that the core 13-domain / 31-question / 36-evidence-item institutional checklist architecture is sound and strictly decoupled from `iso_standards`, `iso_clauses`, and `iso_requirements`.

However, forensic inspection identified **two verified software defects** requiring surgical remediation before the operational checklist and formal authorization gate path could be considered fail-closed:

| ID | Severity | Workstream | Summary | Status |
| :--- | :---: | :---: | :--- | :--- |
| `DEV08-01` | **P1** | Workstream A / B | `chk_audit_findings_req_or_question` used an inclusive `OR` (`iso_requirement_id IS NOT NULL OR checklist_question_id IS NOT NULL`), and API/UI paths allowed setting both `iso_requirement_id` and `checklist_question_id` simultaneously on a single finding. Because `AuditReportService` resolves source display using `f.IsoRequirement ?? f.ChecklistQuestion`, setting both silently shadowed checklist findings behind an ISO clause in official reports. | **Remediated & Verified** |
| `DEV08-02` | **P0** | Workstream C | `audit_authorization_gates` existed only as passive metadata: `FinalizeOfficialReportAsync` and `TransitionAuditAsync` (`T-10` `ReadyForClosure -> Closed`) did not validate the audit's authorization gate status; `UpdateAuthorizationGateAsync` permitted `DiagnosticPreAuditOnly -> AuthorizedByReference` promotion and accepted trivial placeholder codes (`"PENDING"`, `"TBD"`, etc.); frontend `AuditReportModal` did not surface or disable finalization when un-authorized; and PostgreSQL lacked CHECK constraints and triggers preventing `2025-2026` cycle labels, placeholder references, diagnostic promotion, unauthorized report finalization, and unauthorized closure. | **Remediated & Verified** |

All other inspected areas across Workstreams A, B, D, and E passed inspection without defect:
- **Workstream A (Official Checklist Schema):** Verified exact seeded baseline on clean greenfield PostgreSQL 18.6: `institutional_audit_domains = 13` (9 shared `A01`–`A09` + 4 Health Center-specific `H01`–`H04`), `institutional_checklist_questions = 31`, `institutional_required_evidence_items = 36`, `institutional_historical_records = 7`. `ISO_21001_2025` remains honestly empty (`0` clauses, `0` requirements), never falls back to `ISO_9001_2015`, and informative ISO hints are not materialized as ratified requirements.
- **Workstream A (Assessment State Machine):** Only official supported assessment values are permitted; `NotApplicable` remains rejected server-side and in PostgreSQL constraints; `NotAssessed` items never count as compliant.
- **Workstream D (Scanner Boundary):** External university scanner contract remains `PENDING_UNIVERSITY_INTEGRATION_CONTRACT` (`UniversityScannerHttpIntegrationSettings.PendingContractStatus`); absence/unavailability remains fail-closed (`PendingScan` cannot pass sufficiency evaluation or closure).
- **Workstream E (RBAC & Data Integrity):** `ROLE_QUALITY_MANAGER` remains the sole V1 operational human role, `HEALTH_CENTER` remains the sole V1 operational audit pilot unit, Quality Officer appointment/removal remains QM-exclusive university-wide, historical records remain immutable via operational APIs, and `secrete/` remains completely unmodified (`?? secrete/`).

---

## 2. Detailed Defect Analysis & Verified Fixes

### 2.1 `DEV08-01` (P1) — Ambiguous Finding Source Attribution (`iso_requirement_id` vs `checklist_question_id`)

- **Pre-Remediation Evidence:**
  - `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql` defined `chk_audit_findings_req_or_question` with inclusive `OR`, permitting both `iso_requirement_id` and `checklist_question_id` to be non-null simultaneously on `public.audit_findings`.
  - `AuditService.LogAuditFindingAsync` did not reject requests providing both `IsoRequirementId` and `ChecklistQuestionId`.
  - `InstitutionalChecklistService.CreateFindingForQuestionAsync` copied optional `request.OptionalIsoRequirementId` onto a checklist question finding, and `LinkExistingFindingToQuestionAsync` mutated `finding.ChecklistQuestionId` on an existing ISO-requirement finding.
  - `AuditFindingsCapModal.tsx` allowed sending both fields together instead of mutually exclusive attribution.
- **Remediation Applied:**
  1. `database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql`: hardened `chk_audit_findings_req_or_question` on `public.audit_findings` to strict exclusive-OR: `CHECK ((iso_requirement_id IS NOT NULL) <> (checklist_question_id IS NOT NULL))`.
  2. `backend/ZU.IsoSystem.Api/Services/AuditService.cs`: `LogAuditFindingAsync` rejects simultaneous non-empty `IsoRequirementId` and `ChecklistQuestionId` with validation error (`ArgumentException` -> HTTP `400`).
  3. `backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs`: `CreateFindingForQuestionAsync` rejects non-empty `OptionalIsoRequirementId`; `LinkExistingFindingToQuestionAsync` links only via `audit_checklist_finding_links` without mutating `finding.ChecklistQuestionId`.
  4. `frontend/src/components/audits/AuditFindingsCapModal.tsx`: enforces mutually exclusive selector behavior between ISO requirement attribution and institutional checklist question attribution.

### 2.2 `DEV08-02` (P0) — Authorization Gate Bypass Across Report Finalization, Audit Closure & Diagnostic Mode

- **Pre-Remediation Evidence:**
  - `AuditReportService.FinalizeOfficialReportAsync` finalized reports for audits in `PendingCurrentAuthorization` or `DiagnosticPreAuditOnly`.
  - `AuditService.TransitionAuditAsync` executed `T-10` (`ReadyForClosure -> Closed`) without checking `audit_authorization_gates`.
  - `InstitutionalChecklistService.UpdateAuthorizationGateAsync` allowed transitioning `DiagnosticPreAuditOnly` into `AuthorizedByReference`, accepted trivial placeholder codes (`"PENDING"`, `"TBD"`, etc.), and allowed downgrading authorization even after an official report was finalized.
  - PostgreSQL schema checked `TOP-0365` / `2025/2026` only inconsistently and had no database trigger blocking diagnostic promotion, unauthorized report finalization, or unauthorized audit closure.
- **Remediation Applied:**
  1. New policy helper `backend/ZU.IsoSystem.Api/Services/Compliance/AuditAuthorizationGatePolicy.cs`:
     - `ContainsHistoricalTop0365Or20252026(string?)`: normalizes whitespace/hyphens and rejects `TOP-0365`, `TOP0365`, `2025-2026`, `2025/2026`.
     - `ValidateProgrammeReferenceCode(string?)`: enforces minimum trimmed length >= 6, mixed alphanumeric presence, and rejects placeholder values (`PENDING`, `TBD`, `NONE`, `NULL`, `N/A`, `NA`, `TEST`, `DEMO`, `TEMP`, `DUMMY`, `FAKE`, `DEFAULT`, `PLACEHOLDER`, `UNKNOWN`, `DRAFT`, `000000`).
     - `EnsureAuthorizedForFormalCompletionAsync(...)`: rejects `PendingCurrentAuthorization`, `DiagnosticPreAuditOnly`, missing/historical/placeholder references with `AuditTransitionErrorCodes.AuditAuthorizationRequired` (`"AUDIT_AUTHORIZATION_REQUIRED"` -> HTTP `409 Conflict` via `AuditsController.cs`).
  2. `backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs`: `UpdateAuthorizationGateAsync` blocks any transition out of `DiagnosticPreAuditOnly`, validates programme reference & cycle label, and blocks downgrading gate after a finalized official report exists.
  3. `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`: `FinalizeOfficialReportAsync` invokes `EnsureAuthorizedForFormalCompletionAsync`.
  4. `backend/ZU.IsoSystem.Api/Services/AuditService.cs`: `TransitionAuditAsync` invokes `EnsureAuthorizedForFormalCompletionAsync` on `T-10` (`ReadyForClosure -> Closed`).
  5. `frontend/src/components/audits/AuditReportModal.tsx`: renders explicit blocking banner (`data-testid="report-auth-gate-warning"`) and disables Finalize button unless `authorizationGateStatus === 'AuthorizedByReference'`.
  6. `database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql`: adds/hardens `chk_audit_auth_gate_no_historical_cycle`, `chk_audit_auth_gate_ref_required`, and three fail-closed triggers (`trg_audit_auth_gate_no_diagnostic_promotion`, `trg_official_report_require_authorized_gate`, `trg_audit_closure_require_authorized_gate`).

---

## 3. Exact Files Created / Modified in DEV-08

- **Created Backend / Migration / Test / Documentation Files:**
  - `backend/ZU.IsoSystem.Api/Services/Compliance/AuditAuthorizationGatePolicy.cs`
  - `database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql`
  - `database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_ROLLBACK.sql`
  - `backend/ZU.IsoSystem.Api.Tests/Dev08OperationalReadinessGateTests.cs`
  - `backend/ZU.IsoSystem.Api.Tests/Dev08PostgreSqlGateIntegrationTests.cs`
  - `docs/health-center-operational-readiness/` (all 9 deliverables listed in Section 11)
- **Modified Source & Test Files:**
  - `backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs`
  - `backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs`
  - `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`
  - `backend/ZU.IsoSystem.Api/Services/AuditService.cs`
  - `backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs`
  - `frontend/src/components/audits/AuditFindingsCapModal.tsx`
  - `frontend/src/components/audits/AuditReportModal.tsx`
  - `backend/ZU.IsoSystem.Api.Tests/Dev04WorkflowPoliciesAndReportsTests.cs`
  - `backend/ZU.IsoSystem.Api.Tests/Dev07OfficialChecklistTests.cs`
  - `frontend/src/components/audits/AuditReportModal.test.tsx`
  - `e2e/tests/03-health-center-full-workflow-and-scanner.spec.ts`

