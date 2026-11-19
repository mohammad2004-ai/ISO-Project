# DEV-09.1 Forensic Review — Final Provenance Boundary Verification

**System:** ZU-ISO-System  
**Phase:** DEV-09.1 — Final Provenance Boundary Verification (Post-DEV-09)  
**Target Pilot Unit:** `HEALTH_CENTER`  
**Sole Operational Human Role:** `ROLE_QUALITY_MANAGER` (`41082`)  
**Disposable Verification Cluster:** PostgreSQL 18.6 on `127.0.0.1:55440`, database `zu_iso_test_db` (initialized fresh, verified, and torn down cleanly; host port `5432` and `zu_iso_db` untouched).

---

## 1. Executive Summary

This forensic review verified three residual provenance trust boundaries identified after DEV-09 without redesigning the authorization model or introducing external services, extra human roles, or AI capabilities:

1. **`ExternalVerificationSupported = false` vs `'ExternallyVerified'` (Remediated & Verified):**  
   Prior to DEV-09.1, both PostgreSQL constraints/triggers in [DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql) and `AuditAuthorizationGatePolicy` accepted `'ExternallyVerified'` as an active authorizing value even though `ExternalVerificationSupported = false`. DEV-09.1 removes `'ExternallyVerified'` as a permissible value in V1 across API policy, `CHECK` constraints on `audit_authorization_gates`, `official_audit_reports`, and `audit_authorization_gate_events`, and BEFORE `INSERT OR UPDATE` triggers (`SQLSTATE 23514`, `DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED`), preserving `QmAttestedWithSupportingDocument` as the sole V1 authorizing provenance.

2. **Supporting Document Identity & Integrity (`SourceDocumentId`, `SourceDocumentSha256`) (Documented & Explicitly Relabeled):**  
   Forensic inspection confirms `SourceDocumentId` (`VARCHAR(150)`) is a manual external archive/registry reference identifier—not a foreign key to `evidence_documents` / `evidence_versions`, not a retrievable internal binary, and not resolved against any external university decree store. `SourceDocumentSha256` (`VARCHAR(64)`) is optional and format-validated (64 lowercase/uppercase hex characters) rather than computed from stored file bytes. DEV-09.1 updates UI modals, DTO disclosures, PDF exports, and DOCX exports to label this accurately as a **`QM-attested document reference`** (`مرجع وثيقة مُقرّ من مدير الجودة`).

3. **PostgreSQL Append-Only Event Log (`audit_authorization_gate_events`) (Hardened for TRUNCATE/Grants & DBA Boundary Empirically Documented):**  
   Ordinary application role (`zu_iso_test_user`) attempts to `UPDATE`, `DELETE`, `TRUNCATE`, or `ALTER TABLE ... DISABLE TRIGGER ALL` fail with `SQLSTATE 42501` (`permission denied` / `must be owner`), as does `SET session_replication_role = 'replica'` (`42501`). Normal owner/superuser `UPDATE`, `DELETE`, and `TRUNCATE` fail with `SQLSTATE 23514` (`DEV09_GATE_EVENT_IMMUTABLE`). Privileged DBA/superuser bypass capability (`ALTER TABLE ... DISABLE TRIGGER ALL` / `SET LOCAL session_replication_role = 'replica'`) is empirically confirmed (via rolled-back proof transactions) and documented alongside the absence of an external tamper-evident log sink in V1.

---

## 2. Four-Layer Separation of What V1 Actually Enforces

| Layer | Enforced in V1? | Mechanism & Scope |
|---|---|---|
| **1. Software Enforcement** | **Yes** | `AuditAuthorizationGatePolicy`, `InstitutionalChecklistService`, `AuditReportService`, PostgreSQL `CHECK` constraints, and PostgreSQL triggers enforce active cycle `2026/2027`, unit matching, anti-`TOP-0365` / anti-placeholder rules, `QmAttestedWithSupportingDocument` provenance (blocking `'ExternallyVerified'`), post-finalization freeze, and snapshot parity across report finalization and audit closure. |
| **2. Quality Manager Attestation** | **Yes** | Sole operational role `ROLE_QUALITY_MANAGER` must explicitly confirm `QmAttestationConfirmed = true` with an `AttestationStatement` (>= 10 chars), bound to `AttestedByUserId` and `AttestedAtUtc`, producing immutable pre-finalization revision events in `audit_authorization_gate_events`. |
| **3. Actual Uploaded Document Existence & Byte-Hash Proof** | **No** | `SourceDocumentId` does not reference `evidence_documents` / `evidence_versions`, and `SourceDocumentSha256` is optional user-supplied metadata not compared against stored bytes of any decree PDF/image. |
| **4. External Institutional Verification** | **No** | `ExternalVerificationSupported = false` across V1. There is no integration with any Zarqa University presidential decree database, HR/registry API, PKI signature service, or external tamper-evident log sink. |

---

## 3. Hardening Changes Implemented in DEV-09.1

- [DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql) & [DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql)
- [AuditAuthorizationGatePolicy.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Compliance/AuditAuthorizationGatePolicy.cs)
- [AuditReportDtos.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditReportDtos.cs) & [InstitutionalChecklistDtos.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/InstitutionalChecklistDtos.cs)
- [OfficialAuditReportPdfExporter.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Reporting/OfficialAuditReportPdfExporter.cs) & [OfficialAuditReportDocxExporter.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Reporting/OfficialAuditReportDocxExporter.cs)
- [AuditChecklistModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditChecklistModal.tsx) & [AuditReportModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditReportModal.tsx)
- Regression tests in [Dev09AuthorizationProvenanceTests.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/Dev09AuthorizationProvenanceTests.cs), [Dev09PostgreSqlProvenanceIntegrationTests.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/Dev09PostgreSqlProvenanceIntegrationTests.cs), and [AuditChecklistModal.test.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditChecklistModal.test.tsx).

