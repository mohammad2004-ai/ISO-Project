# TASK V2-02-IMP-05.1 — JSON Transaction Ownership & Durable Backfill Persistence Remediation Report

## 1. Root Cause & Transaction-Ownership Correction
- **Root Cause:** `LegacyAuditChecklistBackfillService.ExecuteApprovedBackfillAsync` previously called `_transactionManager.BeginTransactionAsync(...)` directly, which bypassed `JsonIsoDbContext.BeginStorageTransactionAsync(...)` and left `JsonIsoDbContext._ownedSession == null`. Because `IsOwningActiveTransaction` was `false`, `GetEffectiveSnapshotForReads()` returned `CommittedState` instead of `WorkingState` during the transaction, `StageOrApplyMutation` queued pending mutations instead of mutating `WorkingState` under the concurrency lock, and `SaveChangesAsync()` did not join the active transaction.
- **Correction (`backend/ZU.IsoSystem.Api/Services/Compliance/LegacyAuditChecklistBackfillService.cs`):**
  - Verifies `_db.IsJsonStorage && _db.SupportsTransactions` and requires non-null `_jsonStore` and `_integrityValidator` (failing closed if unavailable).
  - Acquires the transaction exclusively via `await _db.BeginStorageTransactionAsync(cancellationToken)`, which sets `JsonIsoDbContext._ownedSession = session`.
  - Verifies `dbTx is IJsonTransactionSession tx && _db.HasActiveStorageTransaction` (which ensures `GetEffectiveSnapshotForReads()` selects `WorkingState` for all inventory reads, target audit queries, and mutations, and `SaveChangesAsync` joins the active context-owned transaction).
  - Commits exactly once via `await tx.CommitAsync(cancellationToken)`, and rolls back on stale fingerprint, blocking outcomes, validation errors, cancellation, or any pre-commit exception.

---

## 2. Authorization Revalidation
- After acquiring the context-owned transaction (`WorkingState` read scope), `ExecuteApprovedBackfillAsync` revalidates `await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, request.ApprovingUserId)` before any inventory mutation, preventing a role-revocation or user-deactivation race between initial request validation and transaction acquisition.

---

## 3. Detached Pre-Commit Snapshot Validation
- Replaced the reference alias `preCommitSnapshot = _jsonStore?.CommittedState` with `CloneDetachedSnapshot(_jsonStore.CommittedState)`, which serializes and deserializes `CommittedState` via `JsonEntitySerializer.SerializerOptions` into an independent `JsonIsoStateSnapshot` sharing zero mutable entity instances or collection references with `WorkingState` or `CommittedState`.
- After commit, runs `_integrityValidator.ValidateCommit(detachedPreCommitSnapshot, committedAfter)` (when audits were bound) and `_integrityValidator.InspectIntegrity(committedAfter)`, failing closed on any integrity error and never defaulting `PostCommitIntegrityPassed` to `true` when validation services are missing.

---

## 4. Durable Persistence, WAL Rollback & Idempotency
- **Durable Persistence (`Scenario_26_DurablePersistenceAcrossReopenedStore_PreservesUnrelatedCollectionsAndSnapshots`):**
  - Verified on a disposable `FileSystemJsonStore`: Dry-Run -> approved Backfill -> `state/audits.json` bytes changed while `official_audit_reports.json`, `audit_checklist_assessments.json`, and `institutional_checklists.json` remained byte-identical -> disposed original `ServiceProvider` and `FileSystemJsonStore` -> reopened a fresh `ServiceProvider` and `FileSystemJsonStore` against the same directory -> confirmed `IntegrityVerificationStatus == "Verified"`, all bound audits classified `ALREADY_BOUND`, persisted `InstitutionalChecklistId` matched candidate IDs, unrelated audit fields and finalized report snapshots remained unchanged.
- **Why Scenario 24 Passed Previously:** In `Scenarios_19_To_24`, `_db.SaveChangesAsync()` drained `_pendingMutations` into `PersistPendingChangesAsync(..., joinExistingTransaction: false)` before `tx.CommitAsync()`, which had masked the missing `_ownedSession` ownership. Now all mutations flow through `WorkingState` inside the single context-owned transaction.
- **WAL Rollback & Idempotency:** Retained and re-verified `Scenario_25` (`Prepared` WAL crash recovery with zero partial bindings) and `Scenarios_19_To_24` (Dry-Run zero-write byte proof, approval/fingerprint/blocking guards, and idempotent second execution).

---

## 5. Verification Results
- **Build:**
  - `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
  - Result: **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; 0 new warnings).
- **Stage 5 Tests** (`Stage5LegacyAuditChecklistBackfillTests`): **8 passed, 0 failed, 0 skipped**.
- **Focused Stage 2.2–2.5, Stage 3, Stage 4, Stage 5 Suites:** **73 passed, 0 failed, 0 skipped**.
- **11-Class Backend Regression Suite (`Dev04`, `Dev07`, `Dev08`, `Dev09`, `Stage2_2`–`Stage2_5`, `Stage3`, `Stage4`, `Stage5`):** **105 passed, 0 failed, 0 skipped**.

---

## 6. Operational Safety & Git Confirmation
- **No Production/Pilot Execution:** No backfill was executed against any production, university, or persistent pilot store.
- **Files Changed:**
  1. `backend/ZU.IsoSystem.Api/Services/Compliance/LegacyAuditChecklistBackfillService.cs`
  2. `backend/ZU.IsoSystem.Api.Tests/Stage5LegacyAuditChecklistBackfillTests.cs`
  3. `docs/v2/reviews/TASK_V2-02-IMP-05.1_TRANSACTION_OWNERSHIP_REMEDIATION_REPORT.md`
- **Branch / Parent / Main:** `v2/planning`, parent `1c0b84508559aaa858782344d410c628d866c2e0`, frozen `main` `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
- **Stages 6 & 7:** Not started.
