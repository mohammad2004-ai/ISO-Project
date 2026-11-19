# Remaining Blockers & Zarqa University Institutional Dependencies

**Phase:** DEV-08 — Health Center Operational Readiness & Authorization Gate

While the software operational path (official 13/31/36 checklist, fail-closed authorization gate, exclusive finding attribution, CAPA ledger, 10-section report & PDF/DOCX exports, QM-only RBAC, PostgreSQL triggers) is verified end-to-end, **a real 2026/2027 Health Center audit CANNOT be conducted or closed yet** due to the following external institutional and technical dependencies outside application code:

---

## 1. Mandatory External University Blockers

| # | Blocker / Dependency | Current State | Impact on Real Health Center Audit | Required University Action |
| :---: | :--- | :--- | :--- | :--- |
| 1 | **Current-Cycle (2026/2027) Internal Audit Authorization Decree / Annual Programme** | **Absent.** Only historical `TOP-0365` (`2025/2026`) exists in `secrete/` and `institutional_historical_records`. System initializes gates in `PendingCurrentAuthorization`. | System intentionally **blocks** (`409 AUDIT_AUTHORIZATION_REQUIRED` + PG `23514`) finalizing official audit reports and closing any formal Health Center audit without a valid current-cycle reference. | Zarqa University Presidency / Quality Assurance Council must issue the signed 2026/2027 Internal Audit Programme & formal decree assigning the Health Center audit window and authorized reference code. |
| 2 | **University Malware/Security Scanner Integration Contract (`PENDING_UNIVERSITY_INTEGRATION_CONTRACT`)** | **Uncontracted / Fail-Closed.** No live HTTP scanner endpoint, service auth scheme (`UniversityScannerAuth`), or provisioned `zu_iso_scanner_service` worker exists. | Real Health Center file uploads enter `PendingScan` and cannot pass technical sufficiency evaluation or audit closure until an authoritative external scanner records `Passed`. | University IT Security must deliver the signed integration contract, endpoints, mutual auth credentials, quarantine SLA, and registered PostgreSQL scanner worker identity in `trusted_security_scanner_identities`. |
| 3 | **Current-Cycle (2026/2027) Health Center Primary Operational Evidence** | **Absent from repository.** Archived files in `secrete/` belong to historical baseline/governance records and are strictly blocked from serving as current audit evidence. | Quality Manager must collect and upload genuine current 2026/2027 operational Health Center evidence covering the 36 required institutional items (`A01`–`A09`, `H01`–`H04`) before an authentic audit evaluation can begin. | Health Center Director & Quality Manager must gather current records (waste manifests, calibration logs, infection-control inspections, pharmacy/dispensing records, emergency logs, HR/training records). |
| 4 | **Production Environment Provisioning (`zu_iso_db` Deployment & Runtime Secrets)** | **Not part of DEV-08 (disposable PG only).** Production secrets (`JWT_SECRET_KEY`, `ISO_DATABASE_CONNECTION_STRING`, scanner DB role provisioning) are managed outside git. | Production cutover requires executing the canonical PostgreSQL migration chain including `DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql` on target DB under DBA supervision with regular backup/restore verification. | University DBA & SysAdmin team must run pre-cutover backup, apply canonical migrations through `DEV08`, provision distinct app & scanner DB roles, and validate TLS/CORS origins. |

---

## 2. Non-Blocking Optional Catalogue Status

- **`ISO_21001_2025` Catalogue:** Currently remains honestly empty (`0` clauses, `0` ratified requirements). By design of DEV-07 and DEV-08, this **does not block** running the official Zarqa University internal audit checklist (`A01`–`A09` + `H01`–`H04`), though ISO-21001 normative clause audits remain blocked from ISO ratification until licensed/approved standard clauses are imported.

