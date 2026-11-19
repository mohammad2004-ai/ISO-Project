# DEV-09.1 Final Provenance Boundary Verdict

**Project:** ZU-ISO-System  
**Phase:** DEV-09.1 — Final Provenance Boundary Verification  
**Pilot Scope Preserved:** `ROLE_QUALITY_MANAGER` sole V1 human role · `HEALTH_CENTER` sole V1 operational audit unit  

---

## Final Verdict

**`CONDITIONALLY APPROVED — DOCUMENTED TRUST LIMITATIONS`**

*(Why this exact verdict rather than unconditional approval or rejection:)*  
1. **No `'ExternallyVerified'` or V1 authorization bypass remains** across the API, React UI, ordinary application PostgreSQL role (`zu_iso_test_user`), or direct SQL `INSERT` / `UPDATE` paths (all rejected with `SQLSTATE 23514` / `DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED`).  
2. **All regression suites pass cleanly** on a fresh disposable PostgreSQL 18.6 cluster (`127.0.0.1:55440`), totaling `489 / 489` unique `.NET` tests (`331` offline + `3` V14.1 PG + `155` main PG), `63 / 63` Vitest frontend tests (`0` oxlint errors, clean production bundle), and `13 / 13` Playwright Chromium E2E tests (including backend restart persistence).  
3. **Two architectural V1 trust boundaries are non-cryptographic/organizational by design and must remain explicitly disclosed** (which DEV-09.1 now enforces in DTOs, UI banners, and PDF/DOCX reports):
   - **`SourceDocumentId` & `SourceDocumentSha256` are QM-attested external archive metadata:** `SourceDocumentId` does not reference an internal stored binary in `evidence_documents`/`evidence_versions` and is not resolved against an external university registry; `SourceDocumentSha256` is optional format-validated hex metadata rather than a computed file digest check. Both are now explicitly labeled **`QM-attested document reference`** (`مرجع وثيقة مُقرّ من مدير الجودة`).
   - **`audit_authorization_gate_events` append-only protections depend on PostgreSQL role separation and host controls:** Ordinary app roles are blocked at ACL level (`42501`), and normal owner sessions are blocked by row/statement triggers (`23514`), **but** privileged table owners / cluster superusers retain the built-in PostgreSQL ability to bypass triggers (`ALTER TABLE ... DISABLE TRIGGER ALL`, `SET session_replication_role = 'replica'`), and **no external WORM / off-host syslog audit sink exists in V1**.

---

## Verification Summary Snapshot

| Verification Stream | Result | Environment |
|---|---|---|
| `.NET` Offline Suite (`dev091_offline.trx`) | **331 / 331 passed** (`0` failed, `0` skipped) | InMemory / Offline |
| `.NET` V14.1 PostgreSQL Suite (`dev091_pg_v14.trx`) | **3 / 3 passed** (`0` failed, `0` skipped) | PG 18.6 (`127.0.0.1:55440` / `zu_iso_test_db`) |
| `.NET` Main PostgreSQL Suite (`dev091_pg_main.trx`) | **155 / 155 passed** (`0` failed, `0` skipped) | PG 18.6 (`127.0.0.1:55440` / `zu_iso_test_db`) |
| `.NET` Total Reconciled vs `--list-tests` | **489 / 489** unique tests executed & passed | Exact 1:1 match (`0` duplicates, `0` omissions) |
| Frontend (`Vitest` / `oxlint` / `tsc+vite build`) | **63 / 63 passed**, `0` lint errors, build clean | Node / Vite 8 / Vitest 5 |
| Playwright Chromium E2E (`01`–`04`, `06` + `05` restart) | **13 / 13 passed** (`12 + 1`) | Vite `5174` -> .NET API `5299` -> PG 18.6 `55440` |
| Direct Adversarial `psql` Boundary Checks | **100% expected SQLSTATE enforcement** | `23514` (`ExternallyVerified`, normal owner mutations), `42501` (app role) + rolled-back DBA bypass proof |
| Migration Lifecycle (`DEV09_1` + Rollback) | **4 / 4 passes clean** (`ON_ERROR_STOP=1`) | PG 18.6 (`127.0.0.1:55440` / `zu_iso_test_db`) |
| Disposable Cluster Teardown | **Verified clean** (`PORTS_LISTENING=0`, `PG18_EXISTS=False`, `E2E_STORE_EXISTS=False`) | Host PG `5432` & `secrete/` untouched |

