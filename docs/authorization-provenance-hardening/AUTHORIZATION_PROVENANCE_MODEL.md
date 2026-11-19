# DEV-09 — Institutional Authorization Provenance Model

---

## 1. Separation of Concerns

DEV-09 enforces a strict separation between three distinct questions before any Health Center audit may be finalized or closed:

1. **Syntactic Reference Validity:** Does `programme_reference_code` pass placeholder checks (`TOP-0365`, `PENDING`, `TBD`, `TEST`, etc.) and structural entropy rules (`>= 6` alphanumeric chars, `>= 2` letters, `>= 2` digits)?
2. **Recorded Institutional Document Metadata:** Does the gate carry `issuing_authority` (`>= 3` chars), `document_title` (`>= 5` chars), non-future `issue_date` (`>= 2025-01-01`), `source_document_id` (`>= 3` chars, non-placeholder), optional 64-char lowercase hex `source_document_sha256`, and matching `applicable_unit_code` (`HEALTH_CENTER`)?
3. **Explicit Quality Manager Attestation:** Has `ROLE_QUALITY_MANAGER` confirmed `QmAttestationConfirmed = true` with `AttestationStatement` (`>= 10` chars), recording `attested_by_user_id` and `attested_at_utc` server-side?

## 2. Provenance State Model

Stored in `audit_authorization_gates.provenance_status` (`chk_audit_auth_gate_provenance_enum`):

| `ProvenanceStatus` | Paired `AuthorizationStatus` | Can Finalize Official Report / Close Audit? | Description |
|---|---|---|---|
| `Unverified` | `PendingCurrentAuthorization` | **No** | Default initial state; no reference or decree metadata. |
| `ReferenceEnteredPendingEvidence` | `PendingCurrentAuthorization` | **No** | Syntactically valid reference entered, but full document metadata is missing. |
| `SupportingDocumentRecordedPendingAttestation` | `PendingCurrentAuthorization` | **No** | Document metadata (`IssuingAuthority`, `DocumentTitle`, `IssueDate`, `SourceDocumentId`) saved, awaiting explicit QM attestation. |
| `DiagnosticPreAuditOnly` | `DiagnosticPreAuditOnly` | **No (Permanent)** | Pre-audit diagnostic readiness only; cannot be attested or promoted. |
| `QmAttestedWithSupportingDocument` | `AuthorizedByReference` | **Yes** | Full provenance + active cycle `2026/2027` + matching `HEALTH_CENTER` unit + explicit QM attestation recorded. |
| `ExternallyVerified` | Reserved enum value | Reserved (Not reached in V1) | Schema/policy-compatible value for future integration with an authoritative university decree registry. |

## 3. UI, Report & Export Alignment

- **`AuditChecklistModal.tsx`:** Renders provenance badge, separate fields for Programme Reference, Active Cycle (`2026/2027`), Applicable Unit (`HEALTH_CENTER`), Issuing Authority, Document Title, Issue Date, Source Document ID, optional SHA-256, explicit QM Attestation checkbox & statement (`>= 10` chars), immutable gate history panel, and external-verification notice banner.
- **`AuditReportModal.tsx` & `AuditReportService.cs`:** Display `AuthorizationProvenanceStatus`, `AuthorizationIssuingAuthority`, `AuthorizationDocumentTitle`, `AuthorizationIssueDate`, `AuthorizationSourceDocumentId`, `AuthorizationSourceDocumentSha256`, `AuthorizationCycleLabel`, `ExternalVerificationSupported = false`, and bilingual verification disclosure across Section 1 (General Info), Section 10 / Checklist Appendix, PDF (`OfficialAuditReportPdfExporter`), and DOCX (`OfficialAuditReportDocxExporter`).
- **Explicit Governance Honesty Notice (`ExternalVerificationSupported = false`):**  
  > *"Governance Notice: Authorization relies on recorded Quality Manager attestation and supporting document metadata; automated external university registry verification is not available."*

