# JSON Transaction Management, Concurrency & Crash Recovery — ZU-ISO-System

## 1. Write-Ahead Journal (WAL) Commit Protocol

Every persistent mutation executed through `JsonTransactionManager` follows an ACID write-ahead protocol:

1. **Lock Acquisition & Freshness Check (`BeginTransactionAsync`):**
   - Acquires the reentrant process writer lock (`IJsonConcurrencyManager.AcquireWriterLockAsync`).
   - Checks `IJsonStore.ReloadExternalChangesIfNeededAsync` inside `_externalReloadSemaphore` (guarded by `_commitInProgressCount`) so any authorized out-of-process updates are loaded safely before mutation.
   - Note: `JsonIsoDbContext` tracks scoped transaction ownership via `_ownedSession` (`IsOwningActiveTransaction`), ensuring concurrent implicit `SaveChangesAsync()` callers never attach to another concurrent request's explicit transaction and instead queue cleanly on `_writerSemaphore`.

2. **BEFORE-Trigger & Structural Integrity Validation (`JsonIntegrityValidator.ValidateCommit`):**
   - Phase A — `ValidateStateTransitionsAndImmutability(previousState, proposedState)`: validates append-only ledgers, submitted/finalized immutability, closure authorization gates (`DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE`), initial `PendingScan` lifecycle rules (`EVIDENCE_INVALID_INITIAL_LIFECYCLE`), and direct scan status tampering (`42501`).
   - Phase B — `ValidateStructuralAndReferential(proposedState)`: validates primary keys, foreign keys (`23503`), unique and partial-unique constraints (`23505`), check rules (`23514`), and XOR attribution rules.

3. **WAL Preparation (`journal/tx-<guid>/`):**
   - Identifies modified collections by comparing SHA-256 hashes of serialized envelopes against `CommittedState`.
   - Writes pre-images (`journal/tx-<guid>/pre/<table>.json`) and post-images (`journal/tx-<guid>/post/<table>.json`).
   - Atomically records `meta.json` with `"status": "Prepared"`.

4. **Atomic Collection Swap (`FileSystemJsonStore.CommitPreparedChangesAsync`):**
   - Writes each modified collection via `JsonEntitySerializer.WriteAtomicAsync` (write UTF-8 bytes to `<target>.<token>.tmp`, flush to disk, atomically move/replace destination).
   - Updates `CommittedState`, secondary indexes under `indexes/`, and `manifest.json`.

5. **Finalization or Rollback:**
   - On success: updates journal metadata to `"Committed"` and moves archive metadata to `transactions/`.
   - On validation, IO, or cancellation failure: restores `WorkingState` from `CommittedBytes`, restores any partially written target files from pre-images, records `"RolledBack"` metadata, and rethrows safely.

---

## 2. Startup Crash Recovery (`JsonRecoveryService.RecoverAndVerifyOnStartupAsync`)

On process startup (`Program.cs` before serving HTTP requests):
1. Cleans up any abandoned `*.tmp` files across root, `state/`, `journal/`, `indexes/`, `transactions/`, and `backups/`.
2. Scans `journal/tx-*` for any directory whose `meta.json` remained in `Active` or `Prepared` status (for example, after an unexpected crash between WAL preparation and commit completion).
3. Atomically restores every collection file in that journal's `pre/` directory back into `state/`, marks the journal `RolledBackOnRecovery`, and archives it into `transactions/tx-*.rolledback.json`.
4. Validates `manifest.json` `formatVersion` (`ZU-ISO-JSON-V1`) and `schemaVersion` (`1.0.0`), throwing `JsonSchemaVersionMismatchException` on version drift.
5. Parses and verifies all `52` collection envelopes in `state/` and produces `JsonIntegrityReport`.

---

## 3. Verified Resilience & Benchmark Results (`JsonStorageEngineAndMigrationTests`)

Executed in Release build (`557/557` passing backend tests):
- **Orphan `.tmp` Cleanup:** Cleaned stray `.tmp` files and verified all `52` JSON collection files + `manifest.json`.
- **WAL Crash Recovery (`SimulateCrashBeforeCommitCompletion = true`):** Interrupted commit preserved uncommitted pre-image state across fresh startup recovery (`RolledBackTransactionsCount = 1`).
- **Disk Write Failure (`SimulateDiskWriteFailure = true`):** Failed atomically with `IOException`, preserving `CommittedState` and `WorkingState` consistency.
- **Corrupted JSON Fail-Closed Detection:** Truncated `state/audits.json` threw `JsonStorageCorruptionException` and marked `CheckReadinessAsync().Healthy == false`.
- **Single-Instance Guarantee:** `AllowMultiInstance = true` failed startup validation; second `EnsureProcessInstanceLock` threw `JsonConcurrencyException` (`JSON_CONCURRENCY_CONFLICT`).
- **Measured JSON Runtime Benchmarks (`100` PK reads / `50` catalog queries / `10` atomic writes / `10` concurrent RW):**
  - `100` indexed PK reads: `2,715 ms` (`27.15 ms` avg)
  - `50` catalog queries: `1,539 ms` (`30.78 ms` avg)
  - `10` sequential atomic writes: `1,963 ms` (`196.30 ms` avg)
  - `10` concurrent read/write requests: `1,570 ms` total

