# Supporting Document Identity & Integrity Analysis (`SourceDocumentId` & `SourceDocumentSha256`)

**Phase:** DEV-09.1 — Final Provenance Boundary Verification  
**Files Inspected:**  
- [InstitutionalChecklistEntities.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Entities/InstitutionalChecklistEntities.cs)
- [AuditAuthorizationGatePolicy.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Compliance/AuditAuthorizationGatePolicy.cs)
- [AuditReportDtos.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditReportDtos.cs) & [InstitutionalChecklistDtos.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/InstitutionalChecklistDtos.cs)
- [OfficialAuditReportPdfExporter.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Reporting/OfficialAuditReportPdfExporter.cs) & [OfficialAuditReportDocxExporter.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Reporting/OfficialAuditReportDocxExporter.cs)
- [AuditChecklistModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditChecklistModal.tsx) & [AuditReportModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditReportModal.tsx)

---

## 1. Exact Technical Classification of `SourceDocumentId` & `SourceDocumentSha256`

| Attribute | `SourceDocumentId` | `SourceDocumentSha256` |
|---|---|---|
| **DB Column & Type** | `audit_authorization_gates.source_document_id` (`VARCHAR(150)`, nullable until `AuthorizedByReference`) | `audit_authorization_gates.source_document_sha256` (`VARCHAR(64)`, optional / nullable) |
| **FK to `evidence_documents` or `evidence_versions`?** | **No.** There is no foreign key to internal uploaded evidence tables. | **N/A** (no linked binary file exists on the gate row). |
| **Retrievable File Path / Binary Upload?** | **No.** It is a free-text external archive / registry reference identifier entered by the Quality Manager (trimmed, length >= 3, non-placeholder, blocking `TOP-0365`). | **No.** Only 64-hex syntax is checked via `chk_audit_auth_gate_sha256_hex` and regex in `AuditAuthorizationGatePolicy`. |
| **Byte-Hash Comparison Performed?** | **No.** The system never reads bytes of any university decree file to recompute or verify a digest. | **No.** If omitted, authorization still succeeds (`QmAttestedWithSupportingDocument`); if supplied, only 64-hex format is validated. |
| **Post-Finalization Immutability** | **Yes.** `fn_dev09_enforce_auth_gate_invariants` raises `23514 DEV09_GATE_FROZEN_AFTER_FINALIZATION` on any `UPDATE` after a `Finalized` official report exists, and `official_audit_reports` freezes `authorization_source_doc_id_snapshot`. | **Yes.** Frozen as part of `audit_authorization_gates` once a report is `Finalized`. |
| **Pre-Finalization Mutation Traceability** | **Yes.** Any pre-finalization update to `source_document_id`, `programme_reference_code`, or provenance fields appends a sequential revision row (`revision_number`) in `audit_authorization_gate_events`. | **Yes.** Recorded cleanly before report finalization with actor and timestamp. |

---

## 2. Explicit Terminology & Disclosure Alignment (DEV-09.1)

To ensure no UI banner, report field, or API disclosure implies automated decree retrieval, byte-hash verification, or external registry validation, DEV-09.1 standardized wording across all layers:

- **English Label / Disclosure:** **`QM-attested document reference`**  
  `Governance Notice: Authorization relies on a QM-attested document reference (externally archived metadata + Quality Manager attestation); automated file retrieval, byte-hash checking, or external university registry verification is not available in V1.`
- **Arabic Label / Disclosure:** **`مرجع وثيقة مُقرّ من مدير الجودة`**  
  `تنويه حوكمة: الاعتماد يستند إلى مرجع وثيقة مُقرّ من مدير الجودة (بيانات وصفية لأرشيف خارجي وإقرار مدير الجودة)؛ ولا يتوفر في الإصدار الأول استرجاع آلي للملف أو فحص بايتاته أو ربط تحقق خارجي مع سجل قرارات الجامعة.`

Updated across:
1. API DTOs (`AuditAuthorizationGateDto`, `OfficialReportAuthorizationSummaryDto`)
2. `AuditAuthorizationGatePolicy.ExternalVerificationDisclosureEn` / `Ar`
3. PDF & DOCX exporters (`OfficialAuditReportPdfExporter`, `OfficialAuditReportDocxExporter`)
4. Frontend React components (`AuditChecklistModal.tsx`, `AuditReportModal.tsx`)

---

## 3. Documented V1 Boundary Statement

V1 treats institutional audit authorization as an **internally attested metadata record with immutable post-finalization snapshots and mandatory active-cycle/unit checks**. Actual possession, scanning, or cryptographic authenticity of the underlying university presidential decree remains an organizational / governance control owned by `ROLE_QUALITY_MANAGER` until a future version integrates either mandatory internal decree upload/hashing or an authoritative university registry service.

