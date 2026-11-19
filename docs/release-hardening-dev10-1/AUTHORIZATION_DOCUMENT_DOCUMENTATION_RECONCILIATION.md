# DEV-10.1 — Authorization Decree Workflow Documentation Reconciliation

**Scope Audited:**
- Backend controller & service: `backend/ZU.IsoSystem.Api/Controllers/InstitutionalChecklistController.cs` (L120–165)
- Frontend modal & service: `frontend/src/components/audits/AuditChecklistModal.tsx` (L395–495)
- Previous DEV-10 handover docs under `docs/release-candidate-deployment-readiness/`

---

## 1. Forensically Verified V1 Runtime Behavior

Inspection of `InstitutionalChecklistController.cs` and `AuditChecklistModal.tsx` confirmed the exact V1 implementation of formal audit authorization (`AuthorizedByReference`):

1. **No Binary PDF / File Upload Endpoint for Authorization Decrees:** `InstitutionalChecklistController` exposes only `PUT` (`UpdateAuthorizationGate`) and `GET` (`GetAuthorizationGateHistory`). Neither endpoint accepts `multipart/form-data` or binary document streams, nor does any PDF download/retrieval endpoint exist for decree binaries.
2. **Recorded Provenance Fields in `QmAttestedWithSupportingDocument` Mode:**
   - **External Document Reference (`SourceDocumentId`):** Required string identifier referencing an officially archived institutional decree held outside the V1 file upload store (entered in `authSourceDocumentId` in `AuditChecklistModal.tsx`).
   - **Optional External Integrity Hash (`SourceDocumentSha256`):** Optional 64-hex-character SHA-256 checksum string entered by the operator (`authSourceDocumentSha256`) for institutional audit-trail reference; not computed over or verified against uploaded binary bytes in V1 because no binary decree file is ingested.
   - **Explicit Quality Manager Attestation (`QmAttestationConfirmed`):** Explicit confirmation checkbox attesting institutional decree authenticity under `ROLE_QUALITY_MANAGER` accountability (`provenance_status = 'QmAttestedWithSupportingDocument'`).
3. **Future Authoritative Verification Reserved (`ExternallyVerified`):** Trigger and `CHECK` constraints from `DEV-09` and `DEV-09.1` enforce `ExternalVerificationSupported = false` in V1 so `ExternallyVerified` cannot be forged via API or direct SQL.

---

## 2. Corrections Applied to DEV-10 Documentation

All four passages in `docs/release-candidate-deployment-readiness/` that previously instructed operators to "upload" or "attach" a signed authorization decree PDF in V1 UI were rewritten to match the true `QmAttestedWithSupportingDocument` (`SourceDocumentId` + optional `SourceDocumentSha256` + QM attestation) behavior:

| Document | Remediated Section / Correction Summary |
|---|---|
| `docs/release-candidate-deployment-readiness/UNIVERSITY_HANDOVER_GUIDE.md` | Replaced erroneous "upload the signed decree PDF" step with accurate V1 guidance explaining external decree archival, entry of `SourceDocumentId`, optional `SourceDocumentSha256`, and explicit Quality Manager attestation (`QmAttestedWithSupportingDocument`), while keeping PDF upload distinct for audit evidence items if archived separately as evidence. |
| `docs/release-candidate-deployment-readiness/REMAINING_EXTERNAL_DEPENDENCIES.md` | Aligned dependency description so signed `2026/2027` Health Center decree issuance + external archival reference (`SourceDocumentId`) is documented accurately without implying in-app binary decree upload. |
| `docs/release-candidate-deployment-readiness/FINAL_RELEASE_READINESS_VERDICT.md` | Removed inaccurate "upload supporting PDF" wording from pre-cutover handover wording. |
| `docs/release-candidate-deployment-readiness/PRODUCTION_SECURITY_CONFIGURATION.md` | Aligned security/governance notes to reflect `SourceDocumentId`, optional non-byte-checked `SourceDocumentSha256`, and `QmAttestedWithSupportingDocument`. |

Verification scan (`Select-String` across `docs/release-candidate-deployment-readiness/*.md`) confirmed zero remaining references instructing Quality Managers to upload or attach a signed authorization decree PDF.

