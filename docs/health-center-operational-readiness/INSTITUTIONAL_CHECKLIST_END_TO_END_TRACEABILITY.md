# Institutional Checklist End-to-End Traceability (Workstream B)

**Scope:** Official Zarqa University Internal Audit Instruction Book (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK v1.0`) — 13 Domains (9 shared `A01`–`A09` + 4 Health Center-specific `H01`–`H04`), 31 Questions, 36 Required Evidence Items — executed for `HEALTH_CENTER` independently of ISO normative catalogs.

> **Governance Reminder:** Passing synthetic end-to-end execution proves software path correctness against PostgreSQL 18.6 and Chromium. It does NOT represent a real conducted or approved 2026/2027 Health Center audit.

---

## 1. Architectural Independence from ISO Standards Catalogs

1. **Separate Tables & Entities:**
   - Official institutional structure resides in dedicated tables:
     - `institutional_checklists`
     - `institutional_audit_domains` (`13` rows: `A01`–`A09`, `H01`–`H04`)
     - `institutional_checklist_questions` (`31` rows)
     - `institutional_required_evidence_items` (`36` rows)
     - `institutional_question_required_evidence`
     - `institutional_historical_records` (`7` read-only baseline rows)
     - `audit_checklist_assessments`, `audit_checklist_evidence_slot_observations`, `audit_checklist_evidence_links`, `audit_checklist_finding_links`, `audit_authorization_gates`
   - Verified in PostgreSQL 18.6 (`127.0.0.1:55438`) on clean greenfield initialization: `ISO_21001_2025` contains `0` clauses and `0` requirements, while `chk_domains = 13`, `chk_questions = 31`, `chk_ev_items = 36`.
2. **No Silent Substitution & No Fake Normative Clause Creation:**
   - `ISO_21001_2025` renders honestly empty (`0` requirements) and blocks ISO scope ratification (Playwright `02-standards-and-scope.spec.ts`), while `HEALTH_CENTER` audits load and complete the full 13/31/36 institutional checklist workspace (Playwright `06-official-checklist-and-report-alignment.spec.ts`).
   - Informative ISO hints remain descriptive metadata and are never stored as ratified `iso_requirements`.

---

## 2. End-to-End Step Traceability Matrix

| Step | Workstream B Requirement | UI Component / Browser Path | API Endpoint & Controller | Service & Domain Enforcement | PostgreSQL Tables & Constraints | Verification Evidence |
| :---: | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | Open official checklist for `HEALTH_CENTER` audit regardless of ISO 21001 state | `QualityManagerAuditList` -> `AuditChecklistModal` (`data-testid="audit-checklist-modal"`) | `GET /api/v1/audits/{auditId}/checklist` (`InstitutionalChecklistController`) | `InstitutionalChecklistService.GetAuditChecklistWorkspaceAsync` | Reads `institutional_*` + `audit_checklist_*` + `audit_authorization_gates`; independent of `iso_clauses` | Playwright `06`, `Dev07OfficialChecklistTests`, `Dev07PostgreSqlChecklistIntegrationTests` |
| 2 | Load all 13 domains (`9` shared + `4` HC) and 31 questions | `AuditChecklistModal` -> `ChecklistQuestionCard` | `GET /api/v1/audits/{auditId}/checklist` | Filters domains applicable to `HEALTH_CENTER` (`A01`–`A09` + `H01`–`H04`) | `institutional_audit_domains` (13), `institutional_checklist_questions` (31), `institutional_required_evidence_items` (36) | Playwright `06` verifies 13 domains / 31 questions / 36 evidence items |
| 3 | Record question assessment using only official values (`NotAssessed` never compliant; `NotApplicable` rejected) | `ChecklistQuestionCard` status selector + Save button | `PUT /api/v1/audits/{auditId}/checklist/questions/{questionId}/assessment` | Validates supported statuses and rejects `NotApplicable` (`400 BadRequest`) | `audit_checklist_assessments` + DB check constraint rejecting `NotApplicable` | `Dev07OfficialChecklistTests`, `Dev07PostgreSqlChecklistIntegrationTests` |
| 4 | Record evidence-slot observation | `AuditChecklistModal` Domain Required Evidence panel (`NotSubmitted`, `Submitted`, `Missing`, `Outdated`, `DraftUnsigned`, `Verified`) | `PUT /api/v1/audits/{auditId}/checklist/evidence-items/{itemId}/observation` | `InstitutionalChecklistService.UpsertEvidenceSlotObservationAsync` | `audit_checklist_evidence_slot_observations` | `Dev07OfficialChecklistTests`, Playwright `06` |
| 5 | Link existing evidence version to matching audit | `AuditChecklistModal` "Link Evidence" control | `POST /api/v1/audits/{auditId}/checklist/evidence-items/{itemId}/links` | Verifies evidence version belongs to the SAME `auditId` | `audit_checklist_evidence_links` | `Dev07OfficialChecklistTests`, Playwright `03`, `06` |
| 6 | Reject cross-audit evidence linking | `POST .../checklist/evidence-items/{itemId}/links` with foreign `EvidenceVersionId` | `InstitutionalChecklistController` (`[Authorize(Roles="ROLE_QUALITY_MANAGER")]`) | Rejects cross-audit ownership mismatch (`400 BadRequest` / `403`) | Enforced before insert to `audit_checklist_evidence_links` | `Dev07OfficialChecklistTests`, `Dev07PostgreSqlChecklistIntegrationTests` |
| 7 | Raise finding directly from institutional checklist question without requiring ISO requirement | `ChecklistQuestionCard` -> Finding / CAP action -> `CreateChecklistQuestionFindingRequest` | `POST /api/v1/audits/{auditId}/checklist/questions/{questionId}/findings` | `InstitutionalChecklistService.CreateFindingForQuestionAsync` (rejects mixed `OptionalIsoRequirementId` per DEV08-01) | `audit_findings` with `checklist_question_id != NULL` and `iso_requirement_id IS NULL` (`chk_audit_findings_req_or_question` XOR) | `Dev08OperationalReadinessGateTests`, `Dev08PostgreSqlGateIntegrationTests`, Playwright `06` |
| 8 | Create & manage sequential CAPA workflow | `AuditFindingsCapModal` -> CAP modal | `/api/v1/cap/...` (`CapController`) | `CapService` sequential state machine (1..5 -> `ActionVerifiedAndClosed`) + audit ownership | `corrective_action_plans` + `cap_events` (append-only) | `AuditTransitionTests`, Playwright `03` & `05` |
| 9 | Preserve distinction between Nonconformities (Section 5) and Observations (Section 6) | `AuditReportModal` Sections 5 & 6 | `GET /api/v1/audits/{auditId}/report` (`AuditReportsController`) | `AuditReportService` keeps `Observation` items out of Section 5 Nonconformities and renders Section 6 separately | `audit_findings.finding_type` + `official_audit_reports` | `AuditReportModal.test.tsx`, `Dev04WorkflowPoliciesAndReportsTests`, Playwright `06` |
| 10 | Create standalone recommendation when there are zero nonconformities | `AuditReportModal` Section 7 standalone recommendation input | `POST /api/v1/audits/{auditId}/report/recommendations` | `AuditReportService.AddRecommendationAsync` | `official_audit_report_recommendations` | `AuditReportModal.test.tsx`, `Dev07OfficialChecklistTests`, Playwright `06` |
| 11 | Produce official 10-section report and checklist appendix | `AuditReportModal` Sections 1–10 + Checklist Appendix | `GET` / `POST .../report/finalize` | Uses Section 10 book roles (Auditor, Team Lead, Entity Representative) and locks official report after `AuthorizedByReference` gate passes | `official_audit_reports` + `snapshot_payload` + `content_sha256` | `Dev07OfficialChecklistTests`, `Dev08OperationalReadinessGateTests`, Playwright `03`, `06` |
| 12 | Export PDF and DOCX in Arabic RTL & English LTR | `AuditReportModal` PDF / DOCX download actions & RTL/LTR switcher | `GET .../report/export/pdf` & `.../report/export/docx` | Bilingual RTL/LTR HTML/PDF & DOCX generation | Validated `%PDF-` / PK-ZIP OOXML signatures + zero horizontal overflow | `Dev07OfficialChecklistTests`, Playwright `03`, `04`, `06` |
| 13 | Persist complete workflow across real API process restart | Login -> inspect closed audit, report SHA-256, Passed scan, CAP step 5, QO handover | New `ZU.IsoSystem.Api.dll` process (`127.0.0.1:5299`) against same PG `127.0.0.1:55438` | Stateless JWT + full DB/file-system persistence | PG rows (`audits=3, auth_gates=2, official_reports=1, ev_versions=2, audit_findings=2` post-E2E) verified directly + UI reload | Playwright `05-restart-persistence.spec.ts` (`1 / 1` passed after process kill & restart) |

