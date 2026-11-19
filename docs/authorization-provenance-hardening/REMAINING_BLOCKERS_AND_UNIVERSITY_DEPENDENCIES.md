# DEV-09 — Remaining Blockers and Institutional University Dependencies

**Engineering Status:** Zero technical enforcement defects remain in ZU-ISO-System for authorization provenance and active academic cycle enforcement (`2026/2027`).  
**Institutional / Real-Audit Status:** **Pending Official Zarqa University Authorization Decree.**

---

## 1. Mandatory Transparency Statement (`ExternalVerificationSupported = false`)

Consistent with DEV-09 Governance & Honesty Rules:
- ZU-ISO-System **does not** connect to any live Zarqa University administrative decree database, ERP, or external official signatory registry.
- Consequently, `ExternalVerificationSupported` is explicitly `false` on `AuditAuthorizationGateDto`, `OfficialReportGeneralInfoDto`, `OfficialReportChecklistAppendixDto`, UI modals (`AuditChecklistModal`, `AuditReportModal`), and PDF/DOCX exports.
- When `ProvenanceStatus = QmAttestedWithSupportingDocument`, the system guarantees that:
  1. Complete internal decree metadata (`IssuingAuthority`, `DocumentTitle`, `IssueDate`, `SourceDocumentId`, optional `SourceDocumentSha256`, `ApplicableUnitCode = HEALTH_CENTER`, `CycleLabel = 2026/2027`) was recorded;
  2. Authenticated `ROLE_QUALITY_MANAGER` (`attested_by_user_id`) explicitly attested to that document (`QmAttestationConfirmed = true`, `AttestationStatement >= 10` chars);
  3. An immutable revision record was written to `audit_authorization_gate_events`, and the gate & report snapshot are cryptographically/database-frozen upon report finalization.
- The system **does not** fabricate or simulate external cryptographic or registry verification of an unissued university decree.

---

## 2. External University Prerequisites Before Real 2026/2027 Audit Closure

| Dependency | Owner | Required Action Before Real `HEALTH_CENTER` Finalization |
|---|---|---|
| **U-DEP-01** | Zarqa University Presidency / Dean of Academic Development & Quality Assurance | Issue a signed `2026/2027` internal audit programme decree explicitly naming `HEALTH_CENTER`. |
| **U-DEP-02** | Quality Manager (`ROLE_QUALITY_MANAGER`) | Upload/archive the signed decree externally or record its exact archive ID + SHA-256 and execute explicit QM attestation in the Authorization Gate panel before finalizing an operational audit report. |
| **U-DEP-03** | Institutional Future Enhancement (Optional) | If automated decree lookup becomes desired in future versions, bind an authenticated university decree service and promote `ProvenanceStatus` to `ExternallyVerified`. |

---

## 3. Non-Blocking Technical Observations (Pre-Existing / Out of Scope)

1. **`AuditTransitionTests` T-04 Global Table Interaction (`dev09_pg_main`):** `AuditService.cs` line 947 checks `_db.CatalogRatifications.AnyAsync()` globally without scoping to an audit's standard; re-running `AuditTransitionTests` against an un-reset dirty test database after `CatalogRatifications` or duplicate synthetic requirement inserts causes state bleed. Fresh disposable DB resets avoid this completely, and existing `dev09_pg_main` passed `154/154`.
2. **Frontend `oxlint` Warnings:** `oxlint` reports `0` errors and `30` non-blocking React hook/export warnings in pre-existing components (unchanged scope).
3. **Production Deployment Rollout:** `DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql` has been verified on disposable PostgreSQL 18.6 only (`127.0.0.1:55439`); host port `5432` (`zu_iso_db`) was untouched per policy and requires DBA-approved rollout when promoting DEV-09.

