# Multi-Agent Runtime Acceptance Review (Area A)

- **Review Mode:** Direct code inspection and local runtime verification following Remediation 08 fix
- **Reviewed Files:**
  - [`ai-service/src/agents/applicability_agent.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/agents/applicability_agent.py)
  - [`ai-service/src/agents/evidence_agent.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/agents/evidence_agent.py)
  - [`ai-service/src/agents/compliance_agent.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/agents/compliance_agent.py)
  - [`ai-service/src/agents/critic_agent.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/agents/critic_agent.py)
  - [`ai-service/src/agents/orchestrator.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/agents/orchestrator.py)
  - [`ai-service/src/agents/audit_graph.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/agents/audit_graph.py)
  - [`ai-service/src/agents/inference/local_engine.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/agents/inference/local_engine.py)
  - [`ai-service/src/api/server.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/api/server.py)

---

## 1. Agent Role Separation & Invariants

| Component | Verified Responsibilities & Guardrails | Acceptance Result |
|---|---|---|
| **`ApplicabilityGovernanceAgent`** | Evaluates applicability rules (`freeze_applicability_rules` frozen at FastAPI lifespan startup). Conditional `( ** )` markers stay `UNRESOLVED_APPLICABILITY` unless backed by an `OFFICIALLY_APPROVED` rule and explicit status; exemptions without justification revert to `UNRESOLVED_APPLICABILITY`. Empty `criteria_text_verbatim` traps into `AgentStatus.ERROR` trace. | **Accepted** |
| **`EvidenceAnalysisCitationAgent`** | Filters out `CHECKLIST` and `REFERENCE_STANDARD` documents from direct operational proof; retrieves candidates via `CandidateRetriever` (`RapidFuzz` `token_set_ratio`); caps per-item LLM narrowing calls (`llm_quote_calls < 2` for quotes >350 chars) and rejects rewritten non-verbatim LLM outputs (`candidate_quote in verbatim`); preserves `(row_index, cell_index)` in `dedup_key` for DOCX tables. | **Accepted** |
| **`ComplianceGapAnalysisAgent`** | Enforces similarity decoupling (`RULE_GUARD_NO_LLM` / `DETERMINISTIC_ABSENCE_RULE` never treat lexical similarity alone as compliance proof), blocks `CONFORMING` on conflicting citations or non-proof drafts/templates/negative statements, validates JSON output from local Ollama `qwen3:4b-instruct`, escalates unrecognized categories or exceptions (`AGENT_ERROR_GUARD`), and applies `_apply_critic_feedback_remediation` on Critic retry passes. | **Accepted** |
| **`VerificationCriticAgent`** | Adversarially verifies: (1) conditional `(**)` resolution guard, (2) character-for-character substring containment (`cit.verbatim_quote in loc.verbatim_text`) and `file_hash_sha256` match across exact coordinates (`document_id`, `page_number`, `paragraph_index`, `table_index`, `row_index`, `cell_index`), (3) non-proof role exclusions (`CHECKLIST`, `REFERENCE_STANDARD`, `AUDIT_REPORT`), (4) `OCR_REQUIRED` awareness, and (5) logical consistency and repeated-rejection loop escalation. | **Accepted** |
| **`LeadOrchestratorAgent` & `AuditGraphBuilder`** | Compiles the 6-node LangGraph `StateGraph` (`applicability_governance`, `evidence_retrieval_citation`, `compliance_analysis`, `critic_verification`, `human_review_gate`, `finalization_persistence`). Conditional edges route unresolved `( ** )` or execution errors to `human_review_gate`, documented exemptions to `finalization_persistence`, bounded Critic retries (`retry_count <= max_retries`, default 2) back to the target agent while escalating repeated identical rejections, and force `advisory_only=True` and `review_state=PROPOSED_BY_SYSTEM`. | **Accepted** |
| **`LocalInferenceEngine`** | Enforces air-gap loopback restriction (`127.0.0.1`, `localhost`, `::1`; raises `AirGapViolationError` on non-loopback hosts), exact model tag verification in `check_health()`, `<think>...</think>` stripping for Qwen3 JSON extraction, cancellation polling, and fail-honest `EngineUnavailableError` (zero fake LLM fabrication). | **Accepted** |
| **FastAPI Lifecycle & Admission (`server.py`)** | `_HttpClientLeaseManager.begin_shutdown()` closes `/health` and `/ready` HTTP lease admission at the start of lifespan teardown before draining `_AnalysisAdmissionController`; `CancellationContext` propagates HTTP client disconnects and timeouts; `RequestBodyLimitMiddleware` bounds incoming JSON payloads. | **Accepted** |

---

## 2. Verified Test Evidence (Area A)

- **Multi-agent runtime regression suite (`tests/test_multi_agent_runtime_verification.py`):** **`11 passed`** (`4.91s`).
- **Python offline suite (`pytest -v` in `ai-service/`):** **`206 passed, 3 skipped, 9 failed`** (`99.75s`). All 9 failures require the external/gitignored `ai-service/LAST DRAFTقوائم الفحص` folder; all 3 offline skips are the two live-Ollama tests (executed separately with Ollama active) and the external scanned-PDF test.
- **Python live Ollama (`qwen3:4b-instruct`) contract tests (`run_live_ollama_pytest.py`):** **`2 passed, 13 deselected`** (`98.68s`) — both `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` and `test_langgraph_real_ollama_integration_contract` passed against live `qwen3:4b-instruct`.
