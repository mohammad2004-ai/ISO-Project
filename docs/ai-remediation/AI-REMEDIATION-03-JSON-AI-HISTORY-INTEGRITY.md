# ZU-ISO-System — Remediation 03: JSON AI Audit History Integrity

**Status:** Completed  
**Baseline Commit:** `b4911e7b80a8cef98fdc7693c70573157012a97b` (`main`)  
**Target:** Native JSON storage engine (`JsonIntegrityValidator.cs`) parity with PostgreSQL `DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql`

---

## 1. Objective

Bring the native JSON storage engine's AI-history integrity enforcement into parity with the PostgreSQL DEV06 migration contract (`database/migrations/DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql`) during `JsonIntegrityValidator.ValidateCommit(...)` so that:

- `ai_analysis_runs` is protected from deletion, enforces uniqueness and `CHECK` constraints, and permits legitimate run updates.
- `ai_analysis_run_evidence_versions` is strictly append-only and enforces uniqueness, foreign keys, and `CHECK` constraints.
- `ai_finding_drafts` is protected from deletion, locks all 21 AI-origin fields as immutable after creation while allowing the 8 Quality Manager (QM) review fields to be updated, and enforces uniqueness, foreign keys (including nullable references), and `CHECK` constraints.
- `ai_agent_traces` is strictly append-only and enforces `(run_id, sequence_number)` uniqueness (without adding a false unique constraint on `trace_id`), foreign keys, and `CHECK` constraints.
- `ai_draft_review_decisions` is strictly append-only and enforces `(draft_id, sequence_number)` uniqueness, foreign keys, and action-specific `CHECK` constraints.

---

## 2. Scope & Modified Files

| File | Change |
| :--- | :--- |
| `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs` | Added `ValidateAiAdvisoryStructure(...)` and `ValidateAiHistoryTransitionsAndImmutability(...)` to enforce DEV06 parity across all 5 AI collections. |
| `backend/ZU.IsoSystem.Api.Tests/JsonAiHistoryIntegrityTests.cs` | Added 28-case test suite (including `[Theory]` over all 21 immutable `AiFindingDraft` fields and real `JsonIsoDbContext` + `JsonTransactionManager` + `AiAdvisoryService.RecordQmDecisionAsync` rollback/persistence verification). |
| `docs/ai-remediation/AI-REMEDIATION-03-JSON-AI-HISTORY-INTEGRITY.md` | This remediation report. |

No changes were made to `DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql`, production data, AI DTOs, or frontend files.

---

## 3. Root Cause

Prior to this remediation, `JsonIntegrityValidator` only performed basic foreign-key existence checks on AI collections inside `ValidateStructuralAndReferential`, leaving the JSON storage engine without:

1. Deletion prevention on `ai_analysis_runs` and `ai_finding_drafts`.
2. Append-only immutability on `ai_analysis_run_evidence_versions`, `ai_agent_traces`, and `ai_draft_review_decisions`.
3. Field-level immutability on the 21 AI-origin fields of `ai_finding_drafts` (while preserving mutability on QM review fields).
4. DEV06 uniqueness constraints (`session_id`, `(audit_id, run_number)`, `(run_id, evidence_version_id)`, `(run_id, criterion_code)`, `(run_id, sequence_number)`, `(draft_id, sequence_number)`).
5. DEV06 `CHECK` constraints (execution statuses, transmission modes, review states, decision actions, `advisory_only = true`, non-negative counts/durations, SHA-256 64-hex format, and conditional QM decision requirements).
6. Full foreign-key validation including nullable references when non-null (`IsoRequirementId`, `QmDecidedByUserId`, `PromotedFindingId`).

---

## 4. Collection-by-Collection Parity Matrix

### 4.1 `ai_analysis_runs`
- **Deletion prevention (`AI_RUN_DELETE_FORBIDDEN`):** Existing run IDs cannot be removed across commits; legitimate updates (e.g., status/counts/duration) are permitted.
- **Uniqueness (`23505`) & `NOT NULL` (`23502`):** `session_id` (`NOT NULL` -> `23502` if null; `UNIQUE` -> `23505` on duplicate, including duplicate empty strings; non-null empty/whitespace strings are not rejected by a non-empty check) and `(audit_id, run_number)` (`23505`).
- **Foreign keys (`23503`):** `audit_id`, `requested_by_user_id`.
- **`CHECK` constraints (`23514`):** `run_number >= 1`, `advisory_only == true`, `execution_status` in `{ RUNNING, COMPLETED_WITH_LLM, DEGRADED_NO_LLM, AGENT_ERROR, SERVICE_UNAVAILABLE, INFERENCE_UNAVAILABLE, TIMEOUT, MALFORMED_RESPONSE, CIRCUIT_OPEN, CANCELLED }`, non-negative `agent_errors_count` / `findings_count` / `traces_count`, `duration_ms >= 0` (when non-null), and `scope_snapshot_sha256` matching `^[0-9a-f]{64}$` (when non-null).

### 4.2 `ai_analysis_run_evidence_versions`
- **Append-only (`AI_RUN_EVIDENCE_APPEND_ONLY_IMMUTABLE`):** Existing records cannot be deleted or modified.
- **Uniqueness (`23505`):** `(run_id, evidence_version_id)`.
- **Foreign keys (`23503`):** `run_id`, `evidence_version_id`, `evidence_document_id`.
- **`CHECK` constraints (`23514`):** `version_number >= 1`, `sha256_hash` matching `^[0-9a-f]{64}$`, `transmission_mode` in `{ Base64File, Utf8Text, MetadataOnly, Skipped }`.

### 4.3 `ai_finding_drafts`
- **Deletion prevention (`AI_DRAFT_DELETE_FORBIDDEN`):** Existing draft IDs cannot be removed.
- **AI-origin immutability (`AI_DRAFT_ORIGIN_IMMUTABLE`):** All 21 AI-origin fields (`Id`, `RunId`, `AuditId`, `IsoRequirementId`, `CriterionCode`, `ItemCode`, `ClauseNumber`, `CriteriaText`, `AdvisoryOnly`, `AiConclusionCategory`, `AiSummaryAr`, `AiRationaleAr`, `AdequacyStatus`, `CandidateSimilarityScore`, `CriticVerdict`, `CriticNotes`, `CitedLocatorsJson`, `AbsenceProvenanceJson`, `EpistemicBreakdownJson`, `UsedModelNamesJson`, `CreatedAtUtc`) are locked against modification after insert.
- **Mutable QM review fields:** The 8 Quality Manager review fields (`ReviewState`, `QmFinalCategory`, `QmEditedSummaryAr`, `QmDecisionReason`, `QmDecidedByUserId`, `QmDecidedAtUtc`, `PromotedFindingId`, `PromotedAtUtc`) remain mutable for legitimate review workflows while original AI-origin fields remain immutable.
- **Uniqueness (`23505`) & `NOT NULL` (`23502`):** `criterion_code` (`NOT NULL` -> `23502` if null) and `(run_id, criterion_code)` (`UNIQUE` -> `23505` on duplicate, including duplicate empty strings; non-null empty/whitespace strings are not rejected by a non-empty check).
- **Foreign keys (`23503`):** `run_id`, `audit_id`, and nullable `iso_requirement_id`, `qm_decided_by_user_id`, `promoted_finding_id` when non-null.
- **`CHECK` constraints (`23514`):** `advisory_only == true`, `review_state` in `{ ProposedByAi, AcceptedByQualityManager, EditedAndAcceptedByQualityManager, OverriddenByQualityManager, RejectedByQualityManager }`.

### 4.4 `ai_agent_traces`
- **Append-only (`AI_TRACE_APPEND_ONLY_IMMUTABLE`):** Existing traces cannot be deleted or modified.
- **Uniqueness (`23505`):** `(run_id, sequence_number)`. Note: `trace_id` is intentionally **not** forced unique, matching DEV06 PostgreSQL schema.
- **Foreign keys (`23503`):** `run_id`, `audit_id`.
- **`CHECK` constraints (`23514`):** `sequence_number >= 1`, `execution_time_ms >= 0`.

### 4.5 `ai_draft_review_decisions`
- **Append-only (`AI_DECISION_APPEND_ONLY_IMMUTABLE`):** Existing decision records cannot be deleted or modified.
- **Uniqueness (`23505`):** `(draft_id, sequence_number)`.
- **Foreign keys (`23503`):** `draft_id`, `run_id`, `audit_id`, `decided_by_user_id`, and nullable `promoted_finding_id` when non-null.
- **`CHECK` constraints (`23514`):** `sequence_number >= 1`, `decision_action` in `{ Accept, EditAndAccept, Override, Reject, PromoteToFormalFinding }`, `decision_reason` non-empty except for `Accept` / `PromoteToFormalFinding`, `qm_selected_category` required for `Override`, `edited_summary_ar` required for `EditAndAccept`.

---

## 5. Verification & Test Results

### 5.1 AI History Integrity Suite (`JsonAiHistoryIntegrityTests`)
Command:
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~JsonAiHistoryIntegrityTests"
```
Result: **Passed! — Failed: 0, Passed: 36, Skipped: 0, Total: 36, Duration: 2 s**

### 5.2 JSON Storage Engine Regression Suite (`JsonStorageEngineAndMigrationTests`)
Command:
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~JsonStorageEngineAndMigrationTests"
```
Result: **Passed! — Failed: 0, Passed: 10, Skipped: 0, Total: 10, Duration: 12 s**

### 5.3 Full Backend Suite (`ZU.IsoSystem.Api.Tests`)
Command:
```powershell
$env:ZU_AI_PYTHON_EXE = "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe"
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj
```
Result: **Passed! — Failed: 0, Passed: 596, Skipped: 0, Total: 596, Duration: 1 m 30 s**

---

## 6. Remediation 03.1 Parity Audit Corrections (Follow-up to `e02e49ea0ec1f9206a8552d9a4324b940f26c932`)

- **Documentation parity:** Corrected `ExecutionStatus`, `TransmissionMode`, `ReviewState`, the 21 immutable `AiFindingDraft` properties, and the 8 mutable Quality Manager review properties against `DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql`, `Entities.cs`, and `JsonIntegrityValidator.cs`.
- **Completed FK test coverage:** Added independent `23503` negative test cases in `AiCollections_EnforceRemainingNonNullableForeignKeys_Independently` for `AiAnalysisRunEvidenceVersion.RunId`, `AiFindingDraft.RunId`, `AiFindingDraft.AuditId`, `AiAgentTrace.RunId`, `AiDraftReviewDecision.DraftId`, `AiDraftReviewDecision.RunId`, and `AiDraftReviewDecision.AuditId`.
- **`NOT NULL` vs `UNIQUE` parity:** Removed the extra non-whitespace restriction on `AiAnalysisRun.SessionId` and `AiFindingDraft.CriterionCode` in `JsonIntegrityValidator.cs` so non-null empty values are permitted once, duplicate empty values fail with `23505`, and `null` values fail with `23502`, verified by `AiRunsAndDrafts_EnforceNotNullAndUniqueWithoutExtraNonEmptyCheck`.
