# Full-Stack API → Database → Browser Traceability

**Scope:** Clean post-regression Playwright E2E run against fresh ASP.NET Core `.NET 10` API (`127.0.0.1:5299`) + PostgreSQL `18.6` (`127.0.0.1:55434/zu_iso_test_db`) + Vite React UI (`127.0.0.1:5174`), followed by API process restart and `05-restart-persistence.spec.ts` re-verification.

---

## 1. End-to-End Entity & SHA-256 Traceability Matrix (Observed Final State)

| Domain Artifact | Browser / Playwright Action | Primary API Endpoints | PostgreSQL Table(s) & Persisted Keys / Values | Restart Persistence Verified (`05`) |
|---|---|---|---|---|
| **Synthetic Reference Standard** | Ratified `E2E_SYNTH_2026` in Standards tab with decree `E2E-SYNTH-DECREE-2026-01` | `POST /api/v1/standards/e2e00001-0000-0000-0000-000000000001/ratify` (`200`) | `iso_standards` (`E2E_SYNTH_2026`), `catalog_ratifications` (`ratification_status = 'Ratified'`, `catalog_sha256_fingerprint = b2789825129020c9f8d88b54e5c7e25ce8c2dacb5307367bfc9d20621d9e13f8`) | Verified (`E2E_SYNTH_2026` badge + `Officially Ratified` lock) |
| **Workflow #02 Scope Audit** | Scheduled & promoted in `02-standards-and-scope.spec.ts`, classified `SYNTH-REQ-01` (`Applicable`) & `SYNTH-REQ-02` (`NotApplicable`), frozen snapshot | `POST /api/v1/audits` (`201`), `PUT /scope/classifications`, `POST /scope/ratify` (`200`) | `audits` (`id = 21dcae64-3196-4c91-b986-7790c15d2826`, `current_status = 'Ready'`), `audit_scope_snapshots` (`total=2, applicable=1, not_applicable=1`, `scope_snapshot_sha256 = 1ae810a64f0429f5b76d9b8feaf90f7115452c6701b21ca4c62b168d8996fac7`) | Retained cleanly alongside closed audit |
| **Workflow #03 Full HEALTH_CENTER Audit** | Scheduled (`2026-11-18` → `2026-12-22`), transitioned `Draft → Ready → EvidenceCollection → Assessment → QualityReview → ReadyForClosure → Closed` (`Compliant`) | `POST /api/v1/audits` (`201`), `POST /api/v1/audits/{id}/transitions` (6 transitions `200`) | `audits` (`id = bc22aaf0-7135-4158-9dcc-d784d1da216a`, `organizational_unit_id = HEALTH_CENTER`, `current_status = 'Closed'`, `final_compliance_rating = 'Compliant'`), `workflow_transitions` | Verified (`Closed`, `Compliant`, read-only lock active after API restart) |
| **Audit #03 Frozen Scope Snapshot** | Classified `SYNTH-REQ-01`=`Applicable`, `SYNTH-REQ-02`=`NotApplicable` + justification, ratified & frozen | `PUT /api/v1/audits/{id}/scope/classifications`, `POST /api/v1/audits/{id}/scope/ratify` (`200`) | `audit_scope_snapshots` (`total=2, applicable=1, not_applicable=1`, `scope_snapshot_sha256 = 8c802ee368268c034718bebea4f3db8b9216cd9e502240e7bbe9fe6dd198b251`) | Verified exact `Scope SHA-256` match in Scope modal |
| **Evidence Document & Versions (`v1` & `v2`)** | Created `HC-E2E-DOC-048406`; uploaded PDF `v1`; simulated isolated scanner `Passed` on `v1`; mapped `SYNTH-REQ-01`=`Sufficient`; uploaded `v2` left unscanned `PendingScan` | `POST /api/v1/evidence/documents`, `POST /api/v1/evidence/documents/{docId}/versions`, `POST /api/v1/evidence/mappings`, `POST /api/v1/evidence/mappings/{id}/evaluate` | `evidence_versions` `v1` (`id = 0c7e28af-7b88-4b39-809f-3011e87cfbf2`, `Passed`, `Active`, `zu-clamav-daemon`, `sha256 = 8e8b0ce131c8a0adadc3f6b2a87602785398d88a7deb48450bfd9d224def3b6d`); `v2` (`id = 5694a4e7-8086-42fd-a8ba-52146ef61007`, `PendingScan`, `Active`, `scanner_identity = NULL`, `sha256 = 7a640611a977c832dfdf752ba6f0aff19871798a2bf775423ce3d5c6129e356f`); `evidence_security_scan_events` | Verified both `v1 Passed` & `v2 PendingScan` in Evidence Workspace modal |
| **Audit Finding & 5-Event CAP Ledger** | Logged `MinorNonConformance` with `response_due_date = 2026-12-20`; submitted events `#1..#5` in CAP drawer | `POST /api/v1/audits/{id}/findings` (`201`), `POST /api/v1/cap/findings/{findingId}/events` (x5 `200`), `GET /api/v1/cap/findings/{findingId}/projection` & `/history` | `audit_findings` (`id = 04b5311a-dda6-41cf-b61e-d7b63ab22e3c`, `status = 'Closed'`, `response_due_date = 2026-12-20`); `audit_finding_action_projections` (`current_action_state = 'Closed'`, `latest_sequence_number = 5`); `audit_finding_action_events` (`1: ActionAssigned`, `2: ActionPlanSubmitted`, `3: ActionPlanApproved`, `4: VerificationEvidenceSubmitted`, `5: ActionVerifiedAndClosed`) | Verified `#1..#5` history & `Closed` projection in CAP drawer |
| **Versioned Policy & Audit Link** | Created policy `ZU-HC-E2E-POL-048406` (`v1`), revised with new PDF (`v2 Active`, `v1 Superseded`), linked to audit prior to `T-10 Closed` | `POST /api/v1/policies`, `POST /api/v1/policies/{id}/versions`, `POST /api/v1/policies/{id}/audit-links` | `quality_policies` (`policy_code = 'ZU-HC-E2E-POL-048406'`), `quality_policy_versions` (`v1 = Superseded`, `v2 = Active`), `quality_policy_audit_links` (linked to `bc22aaf0...`) | Verified `ZU-HC-E2E-POL-048406` `v2 Active` in Policies tab |
| **Finalized Official Report & Exports** | Previewed 10-section report during `ReadyForClosure`, finalized (`SHA-256` sealed), downloaded real PDF & DOCX before `T-10 Closed` | `GET /api/v1/reports/audit/{id}`, `POST /api/v1/reports/audit/{id}/finalize` (`200`), `GET /export/pdf`, `GET /export/docx` | `official_audit_reports` (`report_number = 'ZU-ISO-RPT-20261114-BC22AA'`, `report_status = 'Finalized'`, `compliance_level_en = 'Excellent (Compliant)'`, `content_sha256 = '323696f11e9a96cd6e044dc204f604a8b9f650888b95491a1aea134f9186a5b8'`) | Verified `Finalized SHA-256:`, PDF export (`%PDF-`), and disabled Finalize button post-restart |
| **Central QO Governance (`FAC_IT`)** | QM removed `43108` and executed Handover Wizard appointing `45632` (Omar Mahmoud) | `POST /api/v1/quality-officers/remove`, `POST /api/v1/quality-officers/appoint`, `GET /api/v1/quality-officers/history` | `quality_officer_appointments` (`43108 = 'Terminated'`, `45632 = 'Active'`) | Verified `FAC_IT` card renders Omar Mahmoud (`45632`) post-restart |

---

## 2. Database Server Identity Check Summary

```text
version          : PostgreSQL 18.6 on x86_64-windows, compiled by msvc-19.44.35229, 64-bit
inet_server_addr : 127.0.0.1
inet_server_port : 55434
current_database : zu_iso_test_db
```

