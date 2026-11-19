# DEV-10.1 — Application / Database Compatibility Matrix & Proven `DEV-09.1` Rollback Verification

**Verification Environment:** Isolated PostgreSQL `18.6` (`127.0.0.1:55442`, `zu_iso_db` from clean `database/production/` chain)

---

## 1. Compatibility Matrix (`DEV-09` vs `DEV-09.1` Schema/Binary Coupling)

| Schema Revision | `chk_audit_auth_gate_provenance_enum` | V1 Gate Hardening Triggers (`DEV-09.1`) | Compatible Backend Binary | Incompatible Pairing / Risk |
|---|---|---|---|---|
| **DEV-09** (`DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql`) | Permits `'None'`, `'QmAttestedWithSupportingDocument'`, `'ExternallyVerified'` | `DEV-09` triggers active; `DEV-09.1` `trg_dev091_*` & `chk_audit_auth_gate_events_no_external_v1` absent | DEV-09 binary | **DEV-09.1 backend binary MUST NOT run against a DEV-09 (or rolled-back DEV-09) database**, because DEV-09.1 runtime assumes `DEV-09.1` SQLSTATEs (`ExternallyVerified` direct SQL rejection, event truncate protection, and `SourceDocumentSha256` attestation safeguards) are enforced at DB level. |
| **DEV-09.1** (`DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql`) | Excludes `'ExternallyVerified'` (`'None'`, `'QmAttestedWithSupportingDocument'` only) | `4` hardening triggers armed (`trg_dev091_*` family) + event-table `no_external_v1` constraint | **DEV-10 / DEV-10.1 RC binary** | Matches full trust-boundary contract tested in `Dev09PostgreSqlProvenanceIntegrationTests` & `Dev09AuthorizationProvenanceTests`. |

---

## 2. Live PostgreSQL 18.6 Rollback & Re-Application Proof (`zu_iso_db` on `127.0.0.1:55442`)

Executed directly after the verified 15-step clean production bootstrap on isolated `zu_iso_db`:

1. **Pre-Rollback Inspection:** Verified `chk_audit_auth_gate_provenance_enum` excluded `'ExternallyVerified'` under `DEV-09.1`.
2. **Rollback Execution:** Applied `database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql` cleanly (`psql ON_ERROR_STOP=1`, exit `0`).
3. **Observed Post-Rollback State:** Verified `chk_audit_auth_gate_provenance_enum` reverted to the `DEV-09` value set (including `'ExternallyVerified'`), proving rollback takes effect cleanly without locking errors or orphaned objects.
4. **Recovery & Idempotency Check:** Re-applied `database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` **twice sequentially** with `ON_ERROR_STOP=1`:
   - First re-application exited `0` cleanly and restored all `4` `DEV-09.1` triggers + strict V1 constraints.
   - Second consecutive re-application exited `0` cleanly, proving full idempotency (`notice` only for replaced triggers/constraints).

---

## 3. Mandatory Cutover & Rollback Operating Procedure

1. **Maintenance Window Requirement:** Schema upgrade (`DEV-09` -> `DEV-09.1`) and rollback (`DEV-09.1` -> `DEV-09`) MUST execute inside a coordinated maintenance window with active API application instances stopped or drained (`0` active writers).
2. **Paired Rollback Rule:** If `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql` is ever executed in production, operators **must concurrently roll back the deployed API application binary to the matching DEV-09 release** before restoring traffic; never run the `DEV-10.1` binary against a rolled-back `DEV-09` database.
3. **`V14.1` Rollback Pair:** Use `database/production/V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK_PRODUCTION.sql` strictly on `zu_iso_db` if rolling back `V14.1` prior to go-live; append-only scan ledger rows created after production go-live require full backup restore rather than destructive rollback.

