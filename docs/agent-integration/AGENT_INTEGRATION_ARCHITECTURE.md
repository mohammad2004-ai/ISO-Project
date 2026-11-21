> [!IMPORTANT]
> **2026-11-21 Post-Remediation 06 Verification Reconciliation:** This historical architecture note (2026-11-13) predates Remediation 06, Native JSON Storage, and Quality Manager UI completion. On current `main`: (1) FastAPI resides under `ai-service/src/api/server.py` (using bounded ingestion limits, per-lifespan `httpx.Client` lease management, and `AnalysisAdmissionController`), (2) primary `.NET` persistence uses **Native JSON Storage** (`ZU-ISO-JSON-V1`, `FileSystemJsonStore`, single-writer `storage.lock`), (3) `AuditGraphBuilder` compiles a 6-node `StateGraph` (`applicability_governance`, `evidence_retrieval_citation`, `compliance_analysis`, `critic_verification`, `human_review_gate`, `finalization_persistence`) where `CandidateRetriever` defaults to `0.65`, and (4) the React Quality Manager AI UI (`AiReviewPanelModal.tsx`) is implemented and live-verified across all 4 tiers. Authoritative current docs: [`00_EXECUTIVE_SUMMARY_AND_VERDICT.md`](../multi-agent-runtime-verification/00_EXECUTIVE_SUMMARY_AND_VERDICT.md) & [`03_AI_AND_RETRIEVAL_TECHNOLOGY_INVENTORY.md`](../multi-agent-runtime-verification/03_AI_AND_RETRIEVAL_TECHNOLOGY_INVENTORY.md).

# AGENT INTEGRATION ARCHITECTURE — ZU-ISO-System

**Date:** 2026-11-13  
**Applies To:** Phase V1 (`ROLE_QUALITY_MANAGER`, `HEALTH_CENTER` / `ORG-HEALTH-01`)

---

## 1. End-to-End Integration Topology

```mermaid
flowchart LR
    QM["Quality Manager (.NET V1 Sole User)\nRetains Final Audit Authority"]
    NET["ZU.IsoSystem.Api (.NET 10)\nAiAdvisoryController + AiAnalysisService"]
    FASTAPI["ZU-AuditIntel FastAPI Service\n127.0.0.1:8001 (/health, /ready, /api/v1/analyze-audit)"]
    ORCH["LeadOrchestratorAgent\nLangGraph StateGraph + SQLite Checkpointer"]
    AGENTS["5 Internal Agents\nApplicability -> Evidence -> Compliance <-> Critic -> Finalize"]
    OLLAMA["Local Ollama Daemon\nhttp://127.0.0.1:11434 (qwen3:4b-instruct)"]

    QM -->|"Trigger & Review Advisory Drafts"| NET
    NET -->|"Loopback HTTP JSON + X-Correlation-ID"| FASTAPI
    FASTAPI --> ORCH
    ORCH --> AGENTS
    AGENTS -->|"Air-gapped Loopback JSON / No External Egress"| OLLAMA
    AGENTS -->|"AuditFinding (PROPOSED_BY_SYSTEM) + AgentTraceEntry[]"| NET
```

---

## 2. Internal Five-Agent Workflow (`AuditGraphBuilder`)

`src\agents\audit_graph.py` compiles a typed LangGraph `StateGraph` operating over `AuditGraphState` (`src\agents\state.py`):

1. **`applicability_governance_node` (`ApplicabilityGovernanceAgent`)**
   - Reads `criterion`, `entity`, `applicability_rules` (defaulted via `DeclarativeRegistry().get_applicability_rules()`).
   - Routes unconditionally failing inputs (`error_message` present) or non-applicable/conditional items (`UNRESOLVED_APPLICABILITY`, `EXEMPT_DOCUMENTED`, `**`) directly to `human_review_gate` -> `finalization_persistence`, bypassing LLM compliance evaluation.

2. **`evidence_analysis_node` (`EvidenceAnalysisCitationAgent`)**
   - Scans `locators` from `dossier_manifest`, filters non-substantive / empty locators, flags scanned PDFs requiring OCR (`ocr_pending_docs`), ranks candidates by normalized Arabic similarity (`min_similarity_threshold=0.45`), extracts bounded LLM verbatim substrings only when `len(verbatim) > 350`, deduplicates `(document_id, file_hash_sha256, page_number, paragraph_index, table_index, verbatim_quote)`, and classifies draft/template/negative/plan signals via `src\agents\evidence_signals.py`.

3. **`compliance_gap_node` (`ComplianceGapAnalysisAgent`)**
   - Receives `citations`, `max_similarity`, `ocr_pending_docs`, and `critic_feedback`.
   - Zero verified citations -> deterministic `EVIDENCE_NOT_PROVIDED` (`DETERMINISTIC_ABSENCE_RULE`).
   - Historical `AUDIT_REPORT` / `WEBSITE_EVALUATION` without operational evidence -> deterministic `REQUIRES_HUMAN_REVIEW`.
   - Operational evidence -> invokes `LocalInferenceEngine` (`qwen3:4b-instruct`, `format_json=True`, `think=False`, `num_predict=350`) with deterministic post-LLM safety invariants preventing false `CONFORMING` on drafts, templates, negative evidence, or topically relevant conflicting documents (`>= 0.60` similarity).
   - If Ollama is offline or JSON extraction fails -> degrades safely (`AgentStatus.DEGRADED_NO_LLM`) to deterministic rule guards (`RULE_GUARD_*`).

4. **`verification_critic_node` (`VerificationCriticAgent`)**
   - Deterministic verification gate checking locator SHA-256 integrity, exact substring preservation in source locators, `CHECKLIST`/`REFERENCE_STANDARD` conflation, `AUDIT_REPORT`/`WEBSITE_EVALUATION` conflation, conditional `**` guard, `ocr_pending_docs` uncertainty notice (`REJECTED_OCR_PENDING_CONFUSION`), and logical consistency (`REJECTED_LOGICAL_GAP`).
   - Conditional Graph Edge (`_route_after_critic`):
     - `is_approved=True` -> `human_review_gate` -> `finalization_persistence`.
     - Rejected & `retry_count < max_retries` (and non-identical feedback):
       - `target_agent == EVIDENCE_ANALYSIS` -> loops back to `evidence_analysis_node`.
       - `target_agent == COMPLIANCE_GAP` -> loops back to `compliance_gap_node`.
     - Retry budget exhausted (`retry_count >= max_retries`) or repeated identical rejection -> escalates cleanly to `human_review_gate`.

5. **`human_review_gate` & `finalization_persistence`**
   - Enforces `finding.review_state = HumanReviewState.PROPOSED_BY_SYSTEM` and `finding.advisory_only = True`.
   - Builds four-bucket `EpistemicBreakdown` (`verified_facts`, `unsupported_claims`, `uncertainties`, `agent_errors`).
   - Persists findings & traces only when `persist_traces=True` and a repository is attached.

---

## 3. .NET 10 Backend Integration Boundary (`DEV-06`)

Files verified in `C:\Users\moham\Desktop\ISO Frontend\backend\ZU.IsoSystem.Api`:
- `Controllers\AiAdvisoryController.cs`: All endpoints protected by `[Authorize(Roles = RoleNames.QualityManager)]` (`ROLE_QUALITY_MANAGER` only).
- `Services\AiAnalysisService.cs`:
  - `AiAnalysisClient` communicates over loopback URL (`http://127.0.0.1:8001`, validated by `CircuitBreaker` & loopback check), attaches `X-Correlation-ID`, and enforces configurable timeout (`AiServiceSettings.TimeoutSeconds = 90`).
  - `EvaluateTruthfulExecution(FastApiAnalyzeAuditResponse)` cross-checks returned `traces` and `used_model_names` so spoofed `"RULE_GUARD_NO_LLM"` / `"DETERMINISTIC_*"` / `"AGENT_ERROR*"` payloads cannot masquerade as LLM inference (`COMPLETED_WITH_LLM`), while deterministic `VERIFICATION_CRITIC` and short-text `EVIDENCE_ANALYSIS` steps no longer block genuine `COMPLETED_WITH_LLM` attribution when `COMPLIANCE_GAP` succeeds on `qwen3:4b-instruct`.
  - Human-in-the-loop decisions (`Accept`, `Reject`, `Modify`) append decision history rows and require explicit Quality Manager action before promoting an AI advisory draft into audit state; the Quality Manager UI (`frontend/`) was intentionally not modified in this backend/agent phase.

