# DEV-09 — Adversarial Review of Authorization Gate & Academic Cycle Enforcement

**Date:** 2026-11-14  
**Scope:** ZU-ISO-System Post-DEV-08 Authorization Gate Hardening  
**Target Pilot Unit:** `HEALTH_CENTER`  
**Active Academic Cycle (Configured):** `2026/2027`

---

## 1. Executive Summary of Adversarial Findings

An adversarial engineering review of the post-DEV-08 authorization gate revealed six exploitable or structurally weak boundaries between **syntax validation**, **institutional provenance**, and **cycle/scope applicability**:

| Finding ID | Category | Pre-DEV-09 Vulnerability / Gap | DEV-09 Remediation |
|---|---|---|---|
| **ADV-01** | Reference vs. Provenance Conflation | Entering any syntactically plausible string (e.g., `ZU26AUDIT01`, `QA2026HC01`, `UNIV26AUTH01`) with `cycleLabel = "2026/2027"` promoted an audit to `AuthorizedByReference` without any supporting decree metadata or Quality Manager attestation. | Split authorization from provenance (`Unverified` -> `ReferenceEnteredPendingEvidence` -> `SupportingDocumentRecordedPendingAttestation` -> `QmAttestedWithSupportingDocument`). Reaching `AuthorizedByReference` now requires full metadata (`IssuingAuthority`, `DocumentTitle`, `IssueDate`, `ApplicableUnitCode`, `SourceDocumentId`, optional 64-hex `SourceDocumentSha256`) plus `QmAttestationConfirmed = true` and `AttestationStatement >= 10` chars. |
| **ADV-02** | Reference Bypass via Noise / Numeric-Only Strings | Punctuation/whitespace variants such as `"top 0365"`, `"2025 2026"`, `"123456"`, or `"ABCDEF"` risked slipping past naive substring/length checks. | `NormalizeAndValidateProgrammeReferenceCode` strips non-alphanumeric characters into `compactAlphaNum` to block `%TOP0365%` and `%20252026%`, rejects `BlockedPlaceholderRefs`, and requires `letterCount + digitCount >= 6`, `letterCount >= 2`, and `digitCount >= 2` (mirrored in SQL triggers). |
| **ADV-03** | Hardcoded / Loosely Coupled Academic Cycle | Cycle checks relied on ad-hoc string checks (`2025/2026`, `2026/2027`) rather than an authoritative active-cycle source across API and PostgreSQL triggers. | Added `institutional_cycle_config` (`ACTIVE_ACADEMIC_CYCLE = '2026/2027'`), `InstitutionalAuthorizationSettings`, fail-closed `ResolveValidatedActiveAcademicCycleAsync`, and `fn_dev09_get_active_academic_cycle()` enforced by database triggers. |
| **ADV-04** | Cross-Unit Authorization Reuse | Gate records lacked an explicit `applicable_unit_code` bound against `audits.organizational_unit_id`. | Added `applicable_unit_code` to gate, history events, and report snapshot; `AuditAuthorizationGatePolicy` and `fn_dev09_enforce_auth_gate_invariants()` reject unit mismatch (`AuditScopeException` / `DEV09_UNIT_MISMATCH`). |
| **ADV-05** | Mutable Gate & Missing Revision Ledger | Updating a gate overwrote previous values in-place without an immutable audit trail; post-finalization mutations only blocked changing `authorization_status` away from `AuthorizedByReference`. | Added append-only `audit_authorization_gate_events` table protected by `trg_dev09_prevent_gate_event_mutation` (`SQLSTATE 23514` + no `UPDATE`/`DELETE` grants for app roles), plus total post-finalization freeze (`DEV09_GATE_FROZEN_AFTER_FINALIZATION`) and audit scope freeze (`DEV09_AUDIT_SCOPE_FROZEN_AFTER_FINALIZATION`). |
| **ADV-06** | Missing Report Snapshot Binding & Overstated Trust | Finalized reports did not freeze a copy of authorization provenance columns on `official_audit_reports`, nor explicitly disclose that no live university registry integration exists. | Added 11 frozen `authorization_*_snapshot` columns on `official_audit_reports` checked by `chk_official_report_finalized_auth_snapshot` and `trg_official_report_require_authorized_gate`, and embedded explicit `ExternalVerificationSupported = false` bilingual disclosures in API DTOs, UI (`AuditChecklistModal`, `AuditReportModal`), PDF, and DOCX exports. |

---

## 2. Adversarial Test Vectors Verified

1. **Syntactically Valid, Unprovenanced References (`ZU26AUDIT01`, `QA2026HC01`, `UNIV26AUTH01`):**
   - Rejected at API with `HTTP 409 Conflict` (`AUDIT_AUTHORIZATION_REQUIRED`).
   - Rejected on direct PostgreSQL `INSERT`/`UPDATE` into `audit_authorization_gates` by `chk_audit_auth_gate_authorized_provenance` / `trg_dev09_enforce_auth_gate_invariants` with `SQLSTATE 23514`.
2. **Noise / Historical / Cycle Variants (`TOP-0365`, `top 0365`, `2025/2026`, `2025-2026`, `2024/2025`, `2027/2028`, `2026-2027`, `2026 / 2027`, `123456`, `ABCDEF`, whitespace/null):**
   - Uniformly rejected across policy, API, and SQL layers.
3. **Cross-Unit Decree Application:**
   - Supplying an authorization document whose `ApplicableUnitCode` does not match `audits.organizational_unit.code` fails in `AuditAuthorizationGatePolicy` (`AuditScopeException`) and PostgreSQL (`DEV09_UNIT_MISMATCH`).
4. **Silent Diagnostic Promotion & Post-Finalization Tampering:**
   - `DiagnosticPreAuditOnly` refuses `QmAttestationConfirmed = true` and cannot transition out (`DEV08_DIAGNOSTIC_PROMOTION_FORBIDDEN`).
   - Once an official report is `Finalized`, updating any field on `audit_authorization_gates` or changing `audits.organizational_unit_id` / `audits.audit_cycle_id` fails closed at both service and SQL trigger layers.

