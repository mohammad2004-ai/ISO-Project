# JSON Storage Architecture — ZU-ISO-System

## 1. Overview

`ZU-ISO-System` operates natively on a transactional, ACID-compliant local JSON Storage Engine implemented under `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/` (`26` C# components). At runtime, there is **zero PostgreSQL connection**, zero `UseNpgsql(...)` EF relational provider registration, and zero `ConnectionStrings:IsoDatabase` configuration in `appsettings.json`.

The storage layer preserves the complete `IsoDbContext` domain surface via `JsonIsoDbContext` (`backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIsoDbContext.cs`), alongside repository and unit-of-work abstractions (`IJsonRepository<T>`, `JsonRepository<T>`, `IJsonUnitOfWork`, `JsonUnitOfWork`) and transactional authoritative scan execution (`JsonAuthoritativeSecurityScanGateway`).

---

## 2. Core Components

| Component | File | Responsibility |
|---|---|---|
| Storage Store | `FileSystemJsonStore.cs` (`IJsonStore`) | Loads/caches `CommittedState` and `WorkingState`, maintains indexes, executes atomic swaps, verifies readiness, reloads external disk writes. |
| Transaction Manager | `JsonTransactionManager.cs` (`IJsonTransactionManager`) | Manages write-ahead journal (`journal/tx-*/`), pre/post image snapshots, commit/rollback, and serialized implicit saves. |
| Concurrency Manager | `JsonConcurrencyManager.cs` (`IJsonConcurrencyManager`) | Enforces single-instance OS file lock (`storage.lock`), async writer serialization, reader/writer locking, keyed locks, and optimistic version checks. |
| Integrity Validator | `JsonIntegrityValidator.cs` (`IJsonIntegrityValidator`) | Enforces primary keys, foreign keys, unique/partial-unique indexes (`23505`), V1 governance triggers (`23514`), XOR finding attribution, DEV-08/09 gates, P2B/P2B-addendum immutability, and authoritative scan guards (`42501`). |
| Crash Recovery | `JsonRecoveryService.cs` (`IJsonRecoveryService`) | Cleans orphaned `.tmp` files, rolls back interrupted `Prepared`/`Active` WAL journals to pre-images, validates `manifest.json` schema/format versions and JSON checksums. |
| Backup Service | `JsonBackupService.cs` (`IJsonBackupService`) | Produces consistent timestamped snapshots under `backups/bkp-*` and supports full state restoration. |
| Migration Service | `PostgreSqlToJsonMigrationService.cs` (`IJsonMigrationService`) | Converts PostgreSQL `.dump`/`.sql` files (`pg_restore -f -` + `COPY` parser) or read-only live PG connections (`REPEATABLE READ READ ONLY`) into validated JSON collections. |
| EF-Compatible Adapter | `JsonIsoDbContext.cs` | Subclasses `IsoDbContext` with all `52` `DbSet<T>` properties, scoped `_ownedSession` transaction tracking, per-context mutation buffering, and `JsonAsyncQueryProvider`. |
| Security Scan Gateway | `JsonAuthoritativeSecurityScanGateway.cs` | Implements `IAuthoritativeSecurityScanGateway` and `ISubmissionAttachmentSecurityScanGateway` natively over `IJsonStore` + `IJsonTransactionManager`. |
| Serializer & Atomic IO | `JsonEntitySerializer.cs` | Deterministic `camelCase` envelope serialization, navigation stripping, SHA-256 computation, and `.tmp`-write + atomic move semantics. |

---

## 3. External Storage Layout

By default in production and development, structured JSON storage resides **outside the Git repository** at `%LOCALAPPDATA%\ZU-ISO-JSON` (overridable via `ZU_JSON_STORAGE_ROOT` or `JsonStorage:StorageRootPath`):

```text
%LOCALAPPDATA%\ZU-ISO-JSON\
  manifest.json                  # Storage format, schema version, collection inventory & hashes
  migration_verification_report.json
  storage.lock                   # Single-instance exclusive OS file lock
  state\                         # 52 versioned collection JSON files (*.json)
  journal\                       # Active/Prepared WAL directories (tx-<guid>\meta.json + pre\ + post\)
  transactions\                  # Archived committed/rolled-back transaction metadata
  indexes\                       # Secondary index files maintained across commits
  backups\                       # Consistent point-in-time snapshots (bkp-yyyyMMddHHmmss-...)
  attachments\                   # Binary evidence, policy, and P2B submission files
```

---

## 4. Configuration & Single-Instance Guarantee

In `backend/ZU.IsoSystem.Api/appsettings.json`:

```json
"JsonStorage": {
  "StorageRootPath": "",
  "AllowMultiInstance": false,
  "SchemaVersion": "1.0.0",
  "FormatVersion": "ZU-ISO-JSON-V1",
  "AutoSeedInstitutionalCatalog": true,
  "AutoSeedTrustedScannerIdentities": true,
  "BootstrapDumpPath": ""
}
```

- **Fail-Closed Startup Validation (`Program.cs`):**
  - Rejects `AllowMultiInstance=true` (`InvalidOperationException`) because local filesystem locking does not support multi-host distributed consensus.
  - Acquires exclusive `storage.lock` (`JsonConcurrencyException` with `JSON_CONCURRENCY_CONFLICT` on a second competing process).
  - Executes `RecoverAndVerifyOnStartupAsync` before serving requests, cleaning abandoned `.tmp` files and rolling back any interrupted WAL transactions.
  - Exposes readiness at `GET /api/v1/health/ready`, checking `IJsonStore.CheckReadinessAsync`.

---

## 5. Governance & Security Guarantees Preserved in JSON Runtime

All REM-05 / V1 governance rules remain enforced identically at both service and persistence layers:
- **Two Active V1 Operational Identities Only:** `ROLE_QUALITY_MANAGER` (university-wide sole audit lifecycle authority) and `ROLE_HEALTH_CENTER_REP` (QM-appointed submission officer for `HEALTH_CENTER` only).
- **Authoritative Scan Integrity:** Direct updates to `EvidenceVersion.FileSecurityScanStatus` or `UnitSubmissionAttachment.FileSecurityScanStatus` without a corresponding new scan event from `JsonAuthoritativeSecurityScanGateway` are blocked with `JsonStorageConstraintException` (`SqlState = "42501"`).
- **Immutable Audit & History Ledgers:** Completed `HealthCenterRepAssignment` (`Replaced`/`Revoked`), submitted `UnitSubmissionRevision`, `OfficialAuditReport` (`Finalized`), `EvidenceSecurityScanEvent`, `UnitSubmissionAttachmentScanEvent`, `UnitSubmissionEvent`, and `AuditAuthorizationGateEvent` records are protected against modification or physical deletion (`SqlState = "23514"`).

