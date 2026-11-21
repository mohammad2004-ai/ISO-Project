# Multi-Agent Runtime Profiling & Optimization Gate Report (Stage 5)

**Verification Date:** 2026-11-21  
**Model & Runtime:** Local Ollama `qwen3:4b-instruct` (`ZU_LLM_TIMEOUT=120`, `ZU_ANALYSIS_TIMEOUT_SECONDS=300`) via FastAPI (`python -m src.api`)  
**Dataset:** Real read-only Health Center DOCX files `TOP-0585` (`AUDIT_EVIDENCE`, 78,970 B) and `TOP-0564` (`AUDIT_REPORT`, 80,316 B), unchanged before and after profiling (`hashes_unchanged=true`).

---

## 1. Optimization Applied Prior to Gate (Stage 2 Defect Fix)

During Phase E execution on real Health Center DOCX tables (`TOP-0585`, `TOP-0564`), profiling immediately identified an actionable non-LLM bug:
- **Root Cause:** `VerificationCriticAgent` (`ai-service/src/agents/critic_agent.py:161-191`) keyed `locator_map` without `(row_index, cell_index)`, and `CandidateRetriever` (`ai-service/src/engine/candidate_retriever.py:107`) deduplicated without `cell_index`.
- **Runtime Penalty Observed:** Valid citations extracted from DOCX table rows triggered false `REJECTED_UNGROUNDED_CITATION` loops (`9` traces instead of `5`), doubling LLM passes and pushing single-criterion live `E2` wall time to **`98.38 s` (`HTTP 504`)** against the 90s limit.
- **After Fix Verification:** `E2` completed cleanly in **`51.07 s` (`HTTP 200`)** with **`0` Critic retries** (`5` traces).

---

## 2. Live Profiling Measurements After Fix

Captured from the live FastAPI worker process tree (`WorkingSet64` across launcher + child Python worker) and returned `AgentTraceEntry` timings:

| Metric | `1_item` Batch (`PROF-10.2`) | `3_items` Batch (`PROF-10.2`, `PROF-9.2`, `PROF-7.1.5**`) |
|---|---|---|
| **HTTP Wall Time (`wall_ms`)** | **`42,348.88 ms`** (`42.35 s`) | **`62,272.02 ms`** (`62.27 s`) |
| **`execution_status`** | `COMPLETED_WITH_LLM` | `COMPLETED_WITH_LLM` |
| **Findings Summary** | `OBSERVATION: 1` | `OBSERVATION: 2`, `REQUIRES_HUMAN_REVIEW: 1` |
| **`traces_count`** | `5` | `13` (`5 + 5 + 3` for conditional `**` skip) |
| **Critic Retries** | `0` | `0` |
| **LLM Inference Time (`COMPLIANCE_GAP`, `qwen3:4b-instruct`)** | **`42,148.31 ms` (`99.53%`)** | **`62,016.56 ms` (`99.59%`)** |
| **All Non-LLM Agents Combined (`non_llm_agent_ms`)** | **`18.32 ms`** (`0.04%`) | **`36.49 ms`** (`0.06%`) |
| — `APPLICABILITY_GOVERNANCE` | `0.05 ms` | `0.04 ms` |
| — `EVIDENCE_ANALYSIS` (RapidFuzz + signal checks) | `18.02 ms` | `35.91 ms` |
| — `VERIFICATION_CRITIC` | `0.15 ms` | `0.27 ms` |
| — `HUMAN_REVIEW_GATE` | `0.00 ms` | `0.04 ms` |
| — `FINALIZATION_PERSISTENCE` (SQLite trace writes) | `0.10 ms` | `0.23 ms` |
| **HTTP / Base64 DOCX Parse / Pydantic / SQLite Commit Overhead** | **`182.25 ms`** (`0.43%`) | **`218.97 ms`** (`0.35%`) |
| **Process Tree RSS (`WorkingSet64`)** | `114.31 MB` idle -> `119.97 MB` after run 1 | `116.00 MB` after run 2 (flat memory footprint) |
| **SQLite DB File Size After Both Runs** | — | `168.0 KB` |

---

## 3. Optimization Gate Verdict

**Decision:** **`NO FURTHER CODE OPTIMIZATION REQUIRED — LOCAL LLM INFERENCE BOUND`**

**Justification from Evidence:**
1. Across single-item and multi-item live runs using real Health Center DOCX dossiers, **`99.53%–99.59%`** of end-to-end latency is spent inside local Ollama CPU token generation (`qwen3:4b-instruct`).
2. Total Python multi-agent orchestration, RapidFuzz retrieval, DOCX ZIP/XML preflight parsing, Critic anti-hallucination checks, and SQLite WAL persistence combined consume only **`200–255 ms`** per request (~`0.41%–0.47%`).
3. Memory stays stable at **`114–120 MB`** across back-to-back multi-document requests, with zero leaked SQLite/HTTP handles.
4. Attempting to artificially shrink `num_predict` or skip Critic/grounding passes would jeopardize Arabic compliance quality and safety invariants for negligible non-LLM savings (`< 0.5%`). Instead, **configuration alignment** (`ZU_LLM_TIMEOUT >= 120`, `ZU_ANALYSIS_TIMEOUT_SECONDS >= 240`, `.NET AiServiceSettings:TimeoutSeconds >= 240`) is the correct operational control for CPU-hosted Ollama inference.
