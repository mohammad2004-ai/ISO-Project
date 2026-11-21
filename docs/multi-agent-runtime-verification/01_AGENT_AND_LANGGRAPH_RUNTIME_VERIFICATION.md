# Multi-Agent & LangGraph Runtime Verification (Phases B & C)

**Verification Date:** 2026-11-21  
**Repository Baseline:** `main` (`55c9444ac7e7bc13f029e90783d0fba42dd08338` + local verification fixes)  
**Target Scope:** Individual multi-agent components (`ai-service/src/agents/`), retrieval/normalization/ingestion helpers (`ai-service/src/engine/`, `ai-service/src/core/`, `ai-service/src/ingestion/`), LangGraph `StateGraph` orchestration (`AuditGraphBuilder`, `LeadOrchestratorAgent`), and FastAPI service boundaries (`ai-service/src/api/server.py`).

---

## 1. Phase B — Individual Agent & Runtime Component Verification

| Component | Module | Verified Runtime Responsibilities & Safeguards |
|---|---|---|
| `ApplicabilityGovernanceAgent` | `ai-service/src/agents/applicability_agent.py` | Evaluates `ApplicabilityRule` registry rules (`assess_item`, `evaluate_item_with_trace`, `resolve_criteria`); forces `**` conditional criteria without `OFFICIALLY_APPROVED` rules to `UNRESOLVED_APPLICABILITY`; downgrades `EXEMPT_DOCUMENTED` lacking justification to `UNRESOLVED_APPLICABILITY`; traps empty `criteria_text_verbatim` as `AgentStatus.ERROR`. |
| `EvidenceAnalysisCitationAgent` | `ai-service/src/agents/evidence_agent.py` | Delegates lexical retrieval to `CandidateRetriever` (`settings.CANDIDATE_SIMILARITY_THRESHOLD = 0.65` default, `max_candidates_per_criterion = 5`), excludes `CHECKLIST` and `REFERENCE_STANDARD` docs, flags `OCR_REQUIRED` scanned PDFs, filters substantive text (`> 10` chars), caps LLM quote narrowing (`len > 350` chars, max `2` calls/item) with strict exact-substring fallback if the LLM rewrites prose, and classifies document signals via `assess_citation_signals` (`ai-service/src/agents/evidence_signals.py`). |
| `ComplianceGapAnalysisAgent` | `ai-service/src/agents/compliance_agent.py` | Uses local `LocalInferenceEngine` (`qwen3:4b-instruct`, `think=False`, `num_predict=350`) with post-LLM governance guards blocking auto-`CONFORMING` over drafts/blanks/negatives/conflicts, `DETERMINISTIC_ABSENCE_RULE` when `0` citations exist, `_apply_critic_feedback_remediation` / `_build_critic_prompt_block`, and `AGENT_ERROR_GUARD` + `DEGRADED_NO_LLM` exception trapping. |
| `VerificationCriticAgent` | `ai-service/src/agents/critic_agent.py` | Deterministic anti-hallucination and integrity validator (`APPROVED`, `REJECTED_UNGROUNDED_CITATION`, `REJECTED_SIMILARITY_CONFLATION`, `REJECTED_CONDITIONAL_UNRESOLVED`, `REJECTED_OCR_PENDING_CONFUSION`, `REJECTED_HISTORICAL_REPORT_CONFUSION`, `REJECTED_LOGICAL_GAP`, `REJECTED_AGENT_ERROR`). |
| `LeadOrchestratorAgent` | `ai-service/src/agents/orchestrator.py` | Coordinates `AuditGraphBuilder`, manages `MemorySaver` or `SqliteSaver` checkpointer lifecycle (`close()`), enforces `persist_traces=False` isolation, isolates sibling item exceptions in `execute_audit()` to `REQUIRES_HUMAN_REVIEW`, and enforces `PROPOSED_BY_SYSTEM` + `advisory_only=True`. |
| `LocalInferenceEngine` | `ai-service/src/agents/inference/local_engine.py` | Enforces strict loopback air-gap validation (`127.0.0.1`, `localhost`, `::1`), shared lifespan `httpx.Client` lease safety alongside `1.0s` ephemeral health check timeout, `<think>...</think>` stripping, and balanced JSON extraction. |
| Ingestion Parsers | `ai-service/src/ingestion/` | `parse_docx_file` (`docx_parser.py`), `parse_pdf_file` (`pdf_parser.py`), and `ocr_classifier.py` enforce R06-04 ZIP/stream/size limits and classify non-searchable image-only PDFs as `OCR_REQUIRED`. |

---

## 2. Phase C — LangGraph `StateGraph` & API Boundary Verification

`AuditGraphBuilder` (`ai-service/src/agents/audit_graph.py`) compiles a 6-node LangGraph `StateGraph` (`langgraph 1.0.10`) over `AuditGraphState`:

1. **`applicability_governance` -> `route_after_applicability`:**
   - `EXEMPT_DOCUMENTED` short-circuits directly to `finalization_persistence` (producing `NOT_APPLICABLE`, `advisory_only=True`, `PROPOSED_BY_SYSTEM`).
   - `UNRESOLVED_APPLICABILITY`, conditional `**` items, or execution errors route directly to `human_review_gate`.
   - `APPLICABLE` items proceed to `evidence_retrieval_citation`.
2. **`evidence_retrieval_citation` -> `compliance_analysis` -> `critic_verification`:**
   - `route_after_critic` approves grounded proposals -> `finalization_persistence`, routes targeted rejections back to `evidence_retrieval_citation` or `compliance_analysis` up to `max_retries=2` (`retry_count <= max_retries`), breaks immediately to `human_review_gate` on repeated identical `(verdict, target_agent)` rejections (`critic_feedback_history`), and escalates errors / malformed `CriticFeedback` to `human_review_gate`.
3. **Checkpoint vs. Domain Database Isolation & SQLite Hygiene:**
   - `create_sqlite_checkpointer` stores LangGraph resumption state separately (`PRAGMA journal_mode=WAL`, `PRAGMA busy_timeout=10000`, `PRAGMA synchronous=NORMAL`) from `DatabaseManager` domain findings/traces.
   - `analyze-item` / `analyze-audit` honor `persist_session=false`, cooperate with `CancellationContext`, and clean up cancelled checkpoints.

---

## 3. Concrete Defects Found & Remediated During Verification

Six code/test defects were uncovered across Phases B, C, and E and fixed in place:

1. **`readiness_check` SQLite Connection Leak Hygiene (`ai-service/src/api/server.py:13, 2189`):**
   - Wrapped `repo.db.get_connection()` inside `with closing(repo.db.get_connection()) as conn:` so every `GET /ready` probe explicitly closes its SQLite handle.
2. **Persisted `SourceLocator.normalized_text` Not Normalized (`ai-service/src/agents/audit_graph.py:45, 551`):**
   - `finalization_persistence_node` previously stored raw `verbatim_quote` in `normalized_text`. Updated line 551 to compute `normalize_arabic_for_search(c.verbatim_quote)`.
3. **Real Health Center DOCX Multi-Cell Table Coordinate Collision (`ai-service/src/agents/critic_agent.py:161-205`):**
   - Discovered during Phase E on Health Center DOCX tables (`TOP-0564`, `TOP-0585`): `VerificationCriticAgent` previously keyed `locator_map` by `(document_id, page_number, paragraph_index, table_index)` without `row_index` and `cell_index`, overwriting all cells in a table with the last cell and triggering false `REJECTED_UNGROUNDED_CITATION` retries (pushing `E2` to `98.38s` / `HTTP 504`). Added `loc.row_index`, `getattr(loc, "cell_index", None)`, and a `matching_on_page` fallback (`critic_agent.py:197-205`), eliminating false retries (`0` retries, `51.07s` HTTP `200`).
4. **`CandidateRetriever` Same-Row Table Cell Deduplication Collision (`ai-service/src/engine/candidate_retriever.py:107-115`):**
   - Added `getattr(loc, "cell_index", None)` to the deduplication key so distinct columns in the same DOCX table row are preserved instead of deduplicated together.
5. **Deterministic Grounded Citation Test & Attribute Typo (`ai-service/tests/test_langgraph_multi_agent.py:217-302, 431`):**
   - Updated `test_langgraph_critic_approval_grounded_citation` to inject a mocked `EngineResponse` (`CONFORMING`) so Critic approval and Arabic `normalized_text` persistence are verified deterministically offline; fixed `health.model_name` -> `health.active_model` at line 431.
6. **Evidence Quote-Narrowing Fixture Length (`ai-service/tests/test_agents_individual_matrix.py:153-159`):**
   - Expanded `long_text` past `350` characters so `EvidenceAnalysisCitationAgent`'s bounded LLM quote-narrowing path is genuinely exercised.

Additionally, added a dedicated 9-test verification module [`test_multi_agent_runtime_verification.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/tests/test_multi_agent_runtime_verification.py) covering isolated agent governance, same-row DOCX table cells, table coordinate grounding in Critic, hallucinated LLM quote fallback, unrecognized LLM categories, `EXEMPT_DOCUMENTED` routing, Critic crash injection, sibling crash isolation with Arabic normalization in `execute_audit()`, and `/ready` SQLite connection closing.

---

## 4. Authoritative Pytest Execution Results

1. **Full Offline AI Service Suite (`pytest -v` in `ai-service/`):**
   - **Observed Result:** **`204 passed, 9 failed, 3 skipped, 7 warnings in 104.20s (0:01:44)`** (including **`9/9 passed`** in `tests/test_multi_agent_runtime_verification.py`).
   - **Verified Breakdown of the 9 Failures:** Every single failure is confined to pre-existing tests requiring the external optional folder `ai-service/LAST DRAFTقوائم الفحص` not stored in this repository (`test_end_to_end_audit_pipeline`, `test_procurement_checklist_docx`, `test_it_college_populated_checklist_docx`, `test_dossier_scan_reference_directory`, `test_langgraph_end_to_end_audit_with_reference_dossier`, `test_multi_agent_end_to_end_audit_execution`, `test_searchable_pdf_classification`, `test_searchable_pdf_parsing`, `test_internal_manual_pdf_parsing`). Zero failures occurred in any code/offline runtime, concurrency, cancellation, SQLite WAL, R06 lifecycle, or agent test.
   - **Verified Breakdown of the 3 Skips:** Live Ollama / external scanned-reference tests cleanly skipped in offline mode without fabricating AI outputs (`test_langgraph_real_ollama_integration_contract`, `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e`, `test_scanned_pdf_graceful_handling`).
2. **Live Local Ollama Suite (`ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_LLM_TIMEOUT=120`, `ZU_ANALYSIS_TIMEOUT_SECONDS=240`):**
   - **Command:** `pytest -v tests/test_multi_agent_integration_matrix.py tests/test_langgraph_multi_agent.py -k "test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e or test_langgraph_real_ollama_integration_contract"`
   - **Observed Result:** **`2 passed, 13 deselected, 6 warnings in 108.14s (0:01:48)`**.
