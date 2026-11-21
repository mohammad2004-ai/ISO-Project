> [!IMPORTANT]
> **2026-11-21 Post-Remediation 06 Verification Reconciliation:** This historical report (2026-11-13) predates Remediation 06 and the Native JSON Storage migration. Current `main` baseline reflects: (1) AI service code lives in `ai-service/` (not `C:\Users\moham\Desktop\رر\`), (2) Native JSON Storage replaces PostgreSQL runtime, (3) `CandidateRetriever` defaults to `settings.CANDIDATE_SIMILARITY_THRESHOLD = 0.65` (`0.45` only when explicitly passed in agent matrix tests), (4) Post-R06 runtime verification fixed DOCX table multi-cell coordinate collisions (`critic_agent.py`, `candidate_retriever.py`), Arabic `normalized_text` persistence (`audit_graph.py`), and `/ready` SQLite `closing()` (`server.py`), and (5) Quality Manager AI UI (`AiReviewPanelModal.tsx`) is now implemented and live-verified. Authoritative current report: [`00_EXECUTIVE_SUMMARY_AND_VERDICT.md`](../multi-agent-runtime-verification/00_EXECUTIVE_SUMMARY_AND_VERDICT.md).

# AGENT IMPLEMENTATION AUDIT — ZU-ISO-System Multi-Agent System

**Date:** 2026-11-13  
**Scope:** Multi-Agent System (`C:\Users\moham\Desktop\رر`) & .NET API Integration Boundary (`C:\Users\moham\Desktop\ISO Frontend\backend\ZU.IsoSystem.Api`)  
**V1 Governance Guardrails:** `ROLE_QUALITY_MANAGER` (sole V1 operational role) | `HEALTH_CENTER` (`ORG-HEALTH-01`, sole V1 pilot unit) | Advisory-Only AI (`advisory_only=True`, `PROPOSED_BY_SYSTEM`)

---

## 1. Executive Summary

The five-agent advisory pipeline in `C:\Users\moham\Desktop\رر\src\agents\` plus `LocalInferenceEngine` was audited end-to-end against real LangGraph workflow execution, FastAPI endpoints, `.NET` `AiAnalysisService.cs`, and live local Ollama inference (`qwen3:4b-instruct`).  
Nine targeted reliability, signal-classification, error-isolation, and cross-service status-attribution defects were identified during the audit and remediated cleanly.

---

## 2. Per-Agent Implementation Inventory & Status

| # | Agent Class & Role | File | LLM Usage | Implementation Status | Notes & Boundaries |
|---|---|---|---|---|---|
| 1 | `ApplicabilityGovernanceAgent` (`APPLICABILITY_GOVERNANCE`) | `src\agents\applicability_agent.py` | Deterministic (no LLM) | **Complete — Hardened** | Evaluates `ApplicabilityRule` registry rules, conditional `**` markers, `governance_status`, empty-criterion `ERROR` guard, and unjustified `EXEMPT_DOCUMENTED` downgrade to `UNRESOLVED_APPLICABILITY`. |
| 2 | `EvidenceAnalysisCitationAgent` (`EVIDENCE_ANALYSIS`) | `src\agents\evidence_agent.py` | Hybrid: Deterministic RapidFuzz retrieval (`min_similarity=0.45`) + bounded LLM quote extraction when `len(verbatim) > 350` (max 2 calls/item) | **Complete — Hardened** | Enforces strict exact-substring + SHA-256 verification, deduplicates citations by locator coordinate + quote, tags `OCR_REQUIRED` scanned PDFs, annotates signals via `evidence_signals.py`, and traps null/invalid inputs as `AgentStatus.ERROR`. |
| 3 | `ComplianceGapAnalysisAgent` (`COMPLIANCE_GAP`) | `src\agents\compliance_agent.py` | Hybrid: Local Ollama JSON reasoning (`num_predict=350`, `think=False`) + Deterministic Rule Guards | **Complete — Hardened** | Blocks auto-`CONFORMING` over drafts, blank templates, proposed plans, assertion-only prose, negative findings, non-operational roles, and topically relevant conflicting evidence (`>= 0.60` token-set similarity). Enforces safety guards over unsafe LLM JSON categories and applies Critic remediation cleanly. |
| 4 | `VerificationCriticAgent` (`VERIFICATION_CRITIC`) | `src\agents\critic_agent.py` | Deterministic (no LLM) | **Complete — Hardened** | Enforces anti-hallucination (quote existence, non-blank verbatim, SHA-256 locator match), `REJECTED_SIMILARITY_CONFLATION`, `REJECTED_HISTORICAL_REPORT_CONFUSION`, `REJECTED_WEBSITE_ONLY_CONFUSION`, `REJECTED_CONDITIONAL_MARKER`, `REJECTED_OCR_PENDING_CONFUSION`, and `REJECTED_LOGICAL_GAP`. |
| 5 | `LeadOrchestratorAgent` (`LEAD_ORCHESTRATOR` + `AuditGraphBuilder` + `FINALIZATION_PERSISTENCE`) | `src\agents\orchestrator.py`, `src\agents\audit_graph.py` | Coordinates via LangGraph `StateGraph` + SQLite Checkpointer | **Complete — Hardened** | Loads default applicability rules automatically, uses unique timestamped `thread_id` per execution to avoid cross-run trace leakage, honors `persist_traces=False`, isolates item exceptions in `execute_audit`, and bounds Critic retry loops (`max_retries=2`). |
| — | `LocalInferenceEngine` & Shared Signals | `src\agents\inference\local_engine.py`, `src\agents\evidence_signals.py`, `src\agents\base_agent.py` | Loopback Ollama HTTP client (`127.0.0.1` / `localhost` only) | **Complete — Hardened** | Strictly enforces scheme + loopback air-gap rules, handles `<think>...</think>` blocks and fenced/balanced JSON extraction, supports optional `num_predict` with safe fallback for test doubles, and centralizes Arabic/English document signal classification. |

---

## 3. Concrete Defects Found & Remediated

1. **Peripheral Document Conflict False Positives (`ComplianceGapAnalysisAgent`, `VerificationCriticAgent`, `evidence_signals.py`):**  
   `CandidateRetriever` retrieves candidates down to `min_similarity_threshold=0.45`, which occasionally includes topically unrelated documents from the same dossier. Unscoped pairwise comparisons flagged unrelated documents as conflicting evidence. **Fix:** Created `src\agents\evidence_signals.py` and scoped conflict and non-proof signal checks on direct evidence (`AUDIT_EVIDENCE`, `INSTRUCTION_MANUAL`) to citations with RapidFuzz `token_set_ratio >= 0.60` against the normalized criterion text.

2. **Missing Applicability Rule Loading in Graph/Orchestrator (`audit_graph.py`, `orchestrator.py`):**  
   Direct callers constructing `AuditGraphBuilder` or `LeadOrchestratorAgent` without passing explicit rules defaulted to `applicability_rules=[]`. **Fix:** Wired `DeclarativeRegistry().get_applicability_rules()` as the default rule source when `applicability_rules is None` and updated `ApplicabilityGovernanceAgent` to enforce `governance_status` (`PENDING_INSTITUTIONAL_APPROVAL` vs `ACTIVE`) and empty-verbatim errors.

3. **Unbounded LLM Quote Calls & CPU Timeout Risk (`evidence_agent.py`, `compliance_agent.py`, `base_agent.py`, `local_engine.py`):**  
   `EvidenceAnalysisCitationAgent` invoked the local LLM on short paragraphs (`> 100` chars), and `ComplianceGapAnalysisAgent` requested unconstrained Arabic JSON generation with `<think>` enabled by default, risking timeouts against `qwen3:4b-instruct` (~7.9 tokens/sec on local CPU). **Fix:** Raised evidence LLM quote threshold to `> 350` chars (capped at 2 calls/item), added `think=False` and `num_predict` support in `LocalInferenceEngine.generate()` and `BaseAgent._call_local_llm()` (with `try/except TypeError` preserving mock engine compatibility), and bounded compliance generation to `num_predict=350`.

4. **Cross-Run Checkpoint Leakage & `persist_traces` Boundary (`orchestrator.py`, `audit_graph.py`):**  
   Reusing deterministic thread IDs caused LangGraph checkpoint state collisions across independent runs, and repository writes needed strict `self.persist_traces and self.repository` gating. **Fix:** Added timestamped unique default `thread_id` per invocation and strict persistence guards, plus `AgentStatus.ERROR` propagation into final traces when errors occur.

5. **Per-Item Exception Isolation in FastAPI Batch Analysis (`server.py`):**  
   An unexpected item-level failure inside `analyze-audit` could fail the entire batch instead of surfacing `AGENT_ERROR` alongside remaining items. **Fix:** Added per-item `try/except` isolation in `server.py` producing an `AgentTraceEntry(status=AgentStatus.ERROR, model_name="AGENT_ERROR_GUARD")` and a `REQUIRES_HUMAN_REVIEW` error finding while reporting `execution_status="AGENT_ERROR"`.

6. **False `DEGRADED_NO_LLM` / `degraded_mode=True` Under Live LLM Execution (`server.py`, `.NET` `AiAnalysisService.cs`):**  
   Both Python `server.py:_summarize_traces` and `.NET` `AiAnalysisService.EvaluateTruthfulExecution` treated deterministic `VERIFICATION_CRITIC` and short-text `EVIDENCE_ANALYSIS` traces (`model_name="RULE_GUARD_NO_LLM"`, `status="SUCCESS"`) as failed LLM fallbacks (`has_llm_fallback=True` / `anyLlmRoleDegraded=true`). Consequently, every live `qwen3:4b-instruct` run was mislabeled `DEGRADED_NO_LLM`. **Fix:** Updated both Python `_summarize_traces` and `.NET` `EvaluateTruthfulExecution` so deterministic `VERIFICATION_CRITIC` / short-text `EVIDENCE_ANALYSIS` steps in `SUCCESS` state do not count as degraded fallbacks, while real `DEGRADED_NO_LLM` / `ERROR` traces and deterministic `COMPLIANCE_GAP` fallbacks continue to force `DEGRADED_NO_LLM` / `AGENT_ERROR`. Also removed an invalid `AgentStatus.SKIPPED` attribute check in `server.py` caught during live `.NET`-subprocess integration testing.

7. **Critic Feedback Remediation & OCR Gaps (`compliance_agent.py`, `critic_agent.py`):**  
   `VerificationCriticAgent` previously ignored `ocr_pending_docs` passed from graph state. **Fix:** Passed `ocr_pending_docs` from `audit_graph.py` into `critic_agent.evaluate_proposal`, enforced `REJECTED_OCR_PENDING_CONFUSION` when scanned PDFs exist without an OCR uncertainty notice, and implemented remediation in `_apply_critic_feedback_remediation`.

---

## 4. Explicit Separation of Capabilities (Honesty Matrix)

| Capability | Mechanism Used | Authoritative Decision? |
|---|---|---|
| Applicability & Conditional `**` Gating | Deterministic YAML rules (`ApplicabilityRule`) & marker detection | No — advisory gate escalating conditionals to `REQUIRES_HUMAN_REVIEW`. |
| Evidence Indexing & Verbatim Verification | Deterministic RapidFuzz `token_set_ratio`, exact substring match, SHA-256 locator match; optional bounded LLM quote selection (`> 350` chars) | No — zero unverified or hallucinated text allowed. |
| Compliance Classification & Gap Drafting | Local Ollama `qwen3:4b-instruct` JSON synthesis + deterministic safety overrides over drafts/blank templates/conflicts | No — always `advisory_only=True`, `PROPOSED_BY_SYSTEM`. |
| Verification Critic | 100% deterministic anti-hallucination and governance rules | Blocks unsafe AI proposals (`RETRY_REQUESTED` / escalation). |
| Final Audit Finding Acceptance / Closure | `.NET 10` `AiAdvisoryService` explicit promotion endpoints + `ROLE_QUALITY_MANAGER` | **Yes — exclusively Quality Manager in `.NET`.** |

