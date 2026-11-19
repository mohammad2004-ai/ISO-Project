# PostgreSQL to JSON Migration Guide & Validation Record — ZU-ISO-System

## 1. Migration Scope & Strategy

`ZU-ISO-System` replaced all PostgreSQL runtime dependencies with the native JSON Storage Engine under `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/`.
- **Runtime Dependency Removal:** `UseNpgsql` was removed from `Program.cs`, and `ConnectionStrings:IsoDatabase` was removed from `appsettings.json`.
- **Offline Migration Support Retained Intentionally:** `PostgreSqlToJsonMigrationService` retains read-only migration support for `.dump`/`.sql` exports (`MigrateFromDumpFileAsync` using `pg_restore -f -` + `COPY` parser) and read-only live PostgreSQL inspection (`MigrateFromLivePostgreSqlAsync` running strictly under `ISOLATION LEVEL REPEATABLE READ` + `SET TRANSACTION READ ONLY`).

---

## 2. Production / Default External Store Migration Summary

Migrated `database/backups/zu_iso_db.dump` to external default root `C:\Users\moham\AppData\Local\ZU-ISO-JSON` (`migration_verification_report.json`):
- **Migration ID:** `mig-dump-20261116203343-b163d3b5`
- **Source Tables Populated in Dump:** `14`
- **Target JSON Collections Initialized:** `52`
- **Source Rows Migrated:** `51` (`organizational_units`: 6, `users`: 6, `user_role_assignments`: 5, `quality_officer_appointments`: 21, `iso_standards`: 2, `iso_clauses`: 5, `iso_requirements`: 5, `audit_cycles`: 1)
- **Official Seeded Catalog & Scanner Rows:** `180` (`institutional_checklists`: 1, `institutional_audit_domains`: 13, `institutional_checklist_questions`: 31, `institutional_required_evidence_items`: 36, `institutional_question_required_evidence`: 90, `institutional_historical_records`: 7, `institutional_cycle_config`: 1, `trusted_security_scanner_identities`: 1)
- **Total Initialized Rows:** `231`
- **Primary Key Set Matches & Structural Integrity Errors:** `100% Matched` / `0 Errors`

---

## 3. Data Fidelity Guarantees During Migration

1. **UTC Timestamp Normalization:** All timestamps parsed from PostgreSQL `COPY` streams or `NpgsqlDataReader` are normalized explicitly to `DateTimeKind.Utc`.
2. **Scanner Safety Preserved:** Migrated `evidence_versions` and `unit_submission_attachments` retain their authentic `file_security_scan_status` (`PendingScan` is never forged to `Passed`).
3. **E2E Helpers & Integration Test Parity:**
   - All PostgreSQL integration tests (`Dev07`, `Dev08`, `Dev09`, `Dev101`, `P2AP0`, `P2BAddendum`, `P2BSubmission`, `V14_1_Scanner`) now execute directly against isolated temporary JSON storage directories via `TestWebApplicationFactory`.
   - Playwright browser E2E helpers (`e2e/helpers/db.ts`) read and update JSON envelopes atomically with no PostgreSQL connections.

---

## 4. Operational Runbook: Re-Running Migration or Backup Restore

- **Backup:** Call `IJsonBackupService.CreateBackupAsync(reason)` to snapshot all `52` JSON collection files + `manifest.json` under `backups/bkp-*`.
- **Restore:** Call `IJsonBackupService.RestoreBackupAsync(backupDirPath)` while ensuring single-instance exclusive access.
- **Bootstrap New Environment:** Start `ZU.IsoSystem.Api` with `ZU_JSON_STORAGE_ROOT` pointing to an empty external directory and `--JsonStorage:BootstrapDumpPath=<path-to-dump>`; on non-empty stores, `preserveExistingDataIfNonEmpty: true` ensures existing data is never overwritten.

