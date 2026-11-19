# ZU-ISO-System — University Handover & Operations Guide (DEV-10)

**Prepared For:** Zarqa University Quality Management & IT Operations Teams  
**Version:** V1.0 Release Candidate Baseline (`DEV-10`)  
**Languages Supported:** Arabic (RTL, primary) & English (LTR)

---

## 1. Preserved V1 Governance Model

ZU-ISO-System V1 enforces five non-negotiable institutional boundaries in both API code and PostgreSQL constraints:

1. **Sole V1 Human Operational Role (`ROLE_QUALITY_MANAGER`):** All V1 operational writes (appointments/removals, catalog ratification, audit creation & transitions, evidence upload/evaluation, CAP assignment/verification, policies, official checklist & report finalization) are restricted to the Quality Manager. Lead Auditors and unit Quality Officers operate in view-only / restricted boundary mode in V1.
2. **Sole V1 Operational Pilot Unit (`HEALTH_CENTER`):** Operational audit, evidence, CAP, policy, and report writes are locked exclusively to `HEALTH_CENTER`. All other organizational units operate in strict V1 read-only mode.
3. **Exclusive Quality Officer Governance:** Only the Quality Manager may appoint, replace, or remove unit Quality Officers university-wide, with immutable lineage and termination reasons.
4. **Independent Official University Checklist (`13` Domains / `31` Questions / `36` Evidence Items):** The Zarqa University Internal Audit Instruction Book checklist is stored independently from `ISO_9001_2015` / `ISO_21001_2025` normative standards, with `0` fabricated ISO clauses.
5. **Decoupled Optional AI:** AI drafting/analysis remains advisory-only and completely optional (`AiServiceSettings:Enabled`). Core workflows function deterministically without AI.

---

## 2. Daily Operational Workflow for `HEALTH_CENTER`

1. **Sign In:** Quality Manager logs in with assigned Zarqa University employee number and password (password resets must use university-provisioned hashes; test passwords like `ZuIso@2026!` exist solely for non-production test scripts).
2. **Quality Officers Registry:** Appoint/manage unit Quality Officers across university units with full handover lineage.
3. **Standards & Scope:** Review ISO catalog counts honestly (ratify only legitimately populated catalogs; empty catalogs remain non-ratifiable). Freeze `SHA-256` audit scope snapshot.
4. **Authorization Gate (`DEV-08` / `DEV-09` / `DEV-09.1`):**
   - **Diagnostic Mode:** Allowed for internal preparation/testing without formal report finalization or formal audit closure.
   - **Formal Mode (`AuthorizedByReference`):** Requires active academic cycle (`2026/2027` — never historical `2025/2026`), non-placeholder reference (never `TOP-0365` or `PENDING`), externally archived supporting-document metadata (`SourceDocumentId`, issuing authority, title, issue date, and optional pre-computed metadata `SourceDocumentSha256` — **note: V1 has no PDF upload/byte-verification workflow for authorization decrees**), and explicit Quality Manager attestation (`QmAttestedWithSupportingDocument`).
5. **Evidence & Security Scan Gate:** Uploaded evidence defaults to `PendingScan`. Until the university security scanner service marks an evidence version `Passed` via the dedicated `zu_iso_scanner_service` path, the Quality Manager cannot mark it sufficient (`422` fail-closed).
6. **Official Checklist (13/31/36) & CAP Ledger:** Record observations per evidence slot and domain assessment, track CAP events sequentially via append-only ledger (`NotAssigned -> Assigned -> PlanSubmitted -> PlanApproved -> EvidenceSubmitted -> Closed`).
7. **Official 10-Section Report & Export:** Finalize 10-section institutional report and export verified Arabic, English, or Bilingual `PDF` and `DOCX` files.

---

## 3. Provenance Honesty (`QmAttestedWithSupportingDocument` vs `ExternallyVerified`)

- In V1, formal audit authorization relies on **`QmAttestedWithSupportingDocument`** backed by PostgreSQL provenance constraints, trigger-enforced invariants, and immutable `audit_authorization_gate_events` logging. Note that unlike evidence-file uploads (whose bytes and SHA-256 hashes ARE stored and verified by `LocalFileSystemStorageProvider`), authorization `SourceDocumentId` is an externally archived reference string and `SourceDocumentSha256` is optional operator-entered metadata not computed from decree file bytes in V1.
- **`ExternallyVerified` is explicitly disabled and blocked (`ExternalVerificationSupported = false`)** across API and PostgreSQL constraints in V1 until an external university ERP/document-registry integration exists.
- Operational reviewers must verify the referenced physical or external archive decree (`SourceDocumentId`) in Zarqa University's official registry when inspecting finalized Health Center reports.

---

## 4. IT Operations Backup & Monitoring Checklist

| Daily Operational Task | Target | Frequency |
| :--- | :--- | :--- |
| PostgreSQL Automated Backup (`pg_dump -Fc` + WAL archiving) | `zu_iso_db` | Daily + pre-migration |
| File Storage Incremental Backup | `EvidenceRootPath` + `V1WorkspaceSettings:StorageRootPath` | Daily (sync with DB window) |
| Internal Health Check | `GET /api/v1/health` JSON `.status == "Healthy"` & `.database == "Connected"` | Every 1–5 min |
| Reverse Proxy TLS Certificate Renewal & Error Logs | HTTPS Proxy & Kestrel logs | Continuous / automated alerts |

---

## 5. Explicitly Deferred Beyond V1

- Non-pilot university colleges/units executing independent operational audits.
- Multi-role human interactive operational approvals (Lead Auditor / QO write workflows).
- External IdP/SSO/ERP automated authorization verification (`ExternallyVerified`).
- Autonomous AI decision-making or RAG pipelines.

