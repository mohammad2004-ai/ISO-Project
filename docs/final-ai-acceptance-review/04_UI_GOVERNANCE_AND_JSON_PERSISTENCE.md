# UI Governance & Native JSON Persistence Acceptance Review (Areas C & D)

- **Reviewed UI Component:** [`frontend/src/components/audits/AiReviewPanelModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AiReviewPanelModal.tsx)
- **Reviewed Backend Service & Entities:** [`backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs), [`backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs)
- **Reviewed Storage Integrity & Schema Map:** [`JsonCollectionNames.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonCollectionNames.cs), [`JsonIntegrityValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs), [`JsonIsoDbContext.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIsoDbContext.cs)

---

## 1. React UI & Human Decision Workflow (Area C)

Inspected in `AiReviewPanelModal.tsx` and verified against `V1WorkflowAndAi.test.tsx` (81 Vitest tests) and Vite production build (`2060 modules`):

| UI Invariant | Verified Implementation Details | Status |
|---|---|---|
| **Service Readiness & Offline Resilience** | `fetchAiStatus` + `fetchAiDrafts` display live `State: READY` / `DEGRADED_NO_INFERENCE` / `SERVICE_UNAVAILABLE` and offline banner while keeping manual audit review available (`runBtn` disabled when offline). | **Verified** |
| **Strict Advisory Boundary** | Prominent Arabic/English banner states AI outputs are strictly advisory (`advisory_only`), analyze `Passed` security-scanned evidence and `Active` policies only, and never auto-change formal audit state or close an audit. | **Verified** |
| **Multi-Agent Trace Timeline & Extraction Warnings** | Collapsible `Agent Traces` panel renders `sequenceNumber`, `agentRole`, `agentStatus`, `modelName`, `executionTimeMs`, and `criticVerdict`. `extractionWarnings` and `agentErrors` render explicitly above drafts. | **Verified** |
| **Mandatory Rejection Reason & Override Justification** | Reject and Override confirmation buttons remain disabled until `overrideReason.trim()` is non-empty, backed by matching server-side validation in `AiAdvisoryService.RecordQmDecisionAsync`. | **Verified** |
| **`EditAndAccept` Immutability** | Renders `draft.summaryAr` in a read-only container ("صياغة الذكاء الاصطناعي الأصلية (محفوظة غير قابلة للتعديل)") alongside a separate card for `draft.qmEditedSummaryAr` when edited wording is saved. | **Verified** |
| **Per-Draft Formal Finding Promotion Isolation** | `recordFormalByDraftId` tracks the promotion checkbox independently per `draft.draftId`, defaulting to unchecked and always passing `recordFormalFinding: false` for `Reject`. | **Verified** |
| **`Closed` Audit Read-Only Guard** | `isClosedAudit = (auditStatus ?? audit.currentStatus) === 'Closed'` locks the notice banner, supplemental textarea, analysis trigger button, promotion checkboxes, and all QM decision buttons (Accept, EditAndAccept, Override, Reject), matching backend `AuditTransitionErrorCodes.AuditNotEditable`. | **Verified** |

---

## 2. Native JSON Persistence & Append-Only Invariants (Area D)

Inspected in [`JsonCollectionNames.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonCollectionNames.cs#L41-L45), [`JsonIntegrityValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs#L1577-L1680), and [`JsonTransactionManager.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonTransactionManager.cs):

1. **`ai_analysis_runs` (`AiAnalysisRun`):** Stores `RunNumber`, `SessionId`, `CorrelationId`, `RequestedByUserId`, `ExecutionStatus`, `AdvisoryOnly`, `DegradedMode`, `UsedLlmInference`, `UsedModelNamesJson`, `ExtractionWarningsJson`, `AgentErrorsJson`, `FindingsCount`, and `TracesCount`. Deletion is forbidden (`AI_RUN_DELETE_FORBIDDEN`).
2. **`ai_analysis_run_evidence_versions` (`AiAnalysisRunEvidenceVersion`):** Strictly append-only (`AI_RUN_EVIDENCE_APPEND_ONLY_IMMUTABLE`), recording `EvidenceVersionId`, `OriginalFileName`, `Sha256Hash`, `TransmissionMode` (`Base64File`, `MetadataOnly`, or `Skipped`), and `ExtractionNote`.
3. **`ai_finding_drafts` (`AiFindingDraft`):** Deletion forbidden (`AI_DRAFT_DELETE_FORBIDDEN`). `ValidateAiHistoryTransitionsAndImmutability` verifies field-by-field that all AI-generated columns (`AiConclusionCategory`, `AiSummaryAr`, `AiRationaleAr`, `CriticVerdict`, `CitedLocatorsJson`, `EpistemicBreakdownJson`, `AdvisoryOnly`, `CreatedAtUtc`) remain immutable (`AI_DRAFT_ORIGIN_IMMUTABLE`), while allowing `ReviewState`, `QmFinalCategory`, `QmEditedSummaryAr`, `QmDecisionReason`, `QmDecidedByUserId`, `QmDecidedAtUtc`, and `PromotedFindingId` updates from QM decisions.
4. **`ai_agent_traces` (`AiAgentTrace`):** Strictly append-only (`AI_TRACE_APPEND_ONLY_IMMUTABLE`) preserving ordered agent telemetry (`SequenceNumber`, `TraceId`, `AgentRole`, `AgentStatus`, `ModelName`, `ExecutionTimeMs`, `CriticVerdict`).
5. **`ai_draft_review_decisions` (`AiDraftReviewDecision`):** Strictly append-only (`AI_DECISION_APPEND_ONLY_IMMUTABLE`), logging sequential `Accept`, `EditAndAccept`, `Override`, `Reject`, and `PromoteToFormalFinding` events with `SequenceNumber`, `PreviousReviewState`, `NewReviewState`, `AiOriginalCategory`, `QmSelectedCategory`, `EditedSummaryAr`, `DecisionReason`, `PromotedFindingId`, `CorrelationId`, and `DecidedByUserId`.

**Atomic Persistence Guarantee:** `JsonIsoDbContext.SaveChangesAsync` drains pending mutations through `JsonTransactionManager`, which enforces integrity validation before atomically replacing collection files via `JsonEntitySerializer.WriteAtomicAsync`. All 621 `.NET` tests and 81 Vitest + production build + `oxlint` checks passed.
