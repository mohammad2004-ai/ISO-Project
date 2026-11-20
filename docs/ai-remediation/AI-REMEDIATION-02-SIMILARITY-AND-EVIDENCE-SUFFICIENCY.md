# ZU-ISO-System — Remediation 02: Similarity Decoupling & Evidence Sufficiency

**Remediation ID:** `AI-REMEDIATION-02`  
**Target Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `main`  
**Baseline Commit:** `38863af624ba063d42dac30cb1dd3e722896be81`  
**Date:** `2026-11-19`

---

## 1. Executive Summary

Forensic analysis identified two defects in the Python Multi-Agent System (MAS):
1. **Similarity-Driven Deterministic Compliance (`P1-01`)**: When local LLM inference was unavailable, `ComplianceGapAnalysisAgent.formulate_proposal` classified evidence as `CONFORMING` (`SUFFICIENT`) when `max_similarity >= 0.75`, `OBSERVATION` (`PARTIAL`) when `max_similarity >= 0.50`, and `POTENTIAL_NONCONFORMITY` otherwise. Text similarity is a retrieval score only and cannot establish ISO compliance or adequacy.
2. **Ignored Candidate Similarity Threshold (`P1-02`)**: `CandidateRetriever` hardcoded a default `min_similarity_threshold = 0.45` and `EvidenceAnalysisCitationAgent` instantiated `CandidateRetriever()` without passing `settings.CANDIDATE_SIMILARITY_THRESHOLD` (`0.65`, configurable via `ZU_SIMILARITY_THRESHOLD`).

This remediation decouples all deterministic compliance outcomes from retrieval similarity scores (failing closed to `REQUIRES_HUMAN_REVIEW` when content-based signals do not establish a defensible outcome) and wires `CandidateRetriever` to enforce `settings.CANDIDATE_SIMILARITY_THRESHOLD` by default with strict `[0.0, 1.0]` finite numeric validation.

---

## 2. Exact Root Causes & Source Locations

1. **`ai-service/src/agents/compliance_agent.py` (lines `485–517`, pre-remediation)**:
   - `elif has_direct_evidence and max_similarity >= 0.75:` → `CONFORMING` (`SUFFICIENT`, `confidence_score=0.8`)
   - `elif has_direct_evidence and max_similarity >= 0.50:` → `OBSERVATION` (`PARTIAL`, `confidence_score=0.65`)
   - `else:` → `POTENTIAL_NONCONFORMITY` (`INSUFFICIENT`, `confidence_score=0.6`)
2. **`ai-service/src/engine/candidate_retriever.py` (line `18`, pre-remediation)**:
   - `def __init__(self, min_similarity_threshold: float = 0.45, ...)` ignored `settings.CANDIDATE_SIMILARITY_THRESHOLD` (`0.65`).
3. **`ai-service/src/agents/evidence_agent.py` (line `44`) / `evidence_evaluator.py` (line `38`) / `audit_pipeline.py` (line `49`)**:
   - All called `CandidateRetriever()` with no arguments, inheriting the hardcoded `0.45` instead of `settings.CANDIDATE_SIMILARITY_THRESHOLD`.

---

## 3. Before / After Deterministic Decision Flow

### Before (Offline / No-LLM Fallback)
```text
Verified AUDIT_EVIDENCE citation (no negative/draft/conflict signal)
  ├─► max_similarity >= 0.75 ──► CONFORMING (SUFFICIENT, conf=0.80)
  ├─► max_similarity >= 0.50 ──► OBSERVATION (PARTIAL, conf=0.65)
  └─► max_similarity <  0.50 ──► POTENTIAL_NONCONFORMITY (INSUFFICIENT, conf=0.60)
```

### After (Fail-Closed Conservative Fallback)
```text
Content-based guards (preserved):
  ├─► Historical report / Website eval (no direct evidence) ──► REQUIRES_HUMAN_REVIEW (PARTIAL)
  ├─► Conflicting evidence ──► REQUIRES_HUMAN_REVIEW (PARTIAL)
  ├─► Negative/deficiency signal ──► POTENTIAL_NONCONFORMITY (INSUFFICIENT)
  ├─► Draft / Blank template / Proposal / Assertion-only ──► REQUIRES_HUMAN_REVIEW (INSUFFICIENT)
  ├─► Verified AUDIT_EVIDENCE candidate citations (no LLM) ──► REQUIRES_HUMAN_REVIEW (PARTIAL, conf=0.50)
  └─► No sufficient operational evidence ──► REQUIRES_HUMAN_REVIEW (INSUFFICIENT, conf=0.40)
```

Retrieval similarity (`max_similarity`) is retained strictly for diagnostic summary text and trace telemetry. It no longer influences `conclusion_category`, `adequacy_status`, `confidence_score`, or evidence sufficiency.

---

## 4. Configured Candidate-Threshold Behavior

- `CandidateRetriever(min_similarity_threshold: Optional[float] = None, ...)`:
  - When `min_similarity_threshold` is `None`, dynamically reads and validates `settings.CANDIDATE_SIMILARITY_THRESHOLD` (default `0.65`, controlled by `ZU_SIMILARITY_THRESHOLD`).
  - When an explicit `min_similarity_threshold` is supplied by the caller, that value overrides the configured default.
  - `_validate_similarity_threshold` rejects booleans, non-numeric values, `NaN`, `Inf`, and values outside `[0.0, 1.0]` with `ValueError` (never clamping or substituting).
- `EvidenceAnalysisCitationAgent`, `EvidenceEvaluator`, and `AuditPipeline` inherit this configured behavior automatically via `CandidateRetriever()`.

---

## 5. Tests Added & Updated

### Added Regression Tests (`ai-service/tests/test_agents_individual_matrix.py`)
1. `test_deterministic_fallback_never_produces_conforming_or_varies_by_similarity`:
   - Proves `max_similarity = 0.95` in offline mode returns `REQUIRES_HUMAN_REVIEW` (never `CONFORMING`, `OBSERVATION`, or `POTENTIAL_NONCONFORMITY`, and never `SUFFICIENT`).
   - Proves `max_similarity = 0.95` and `max_similarity = 0.20` produce identical `conclusion_category`, `adequacy_status`, `confidence_score`, and `model_name`.
2. `test_content_based_safeguards_preserve_non_proof_and_role_protections`:
   - Proves `CHECKLIST`, `REFERENCE_STANDARD`, `AUDIT_REPORT`, and `WEBSITE_EVALUATION` document roles cannot produce `CONFORMING`.
3. `test_configured_similarity_threshold_is_enforced_across_retriever_and_agent`:
   - Verifies default `CandidateRetriever()` reads `settings.CANDIDATE_SIMILARITY_THRESHOLD == 0.65`, explicit constructor override works, invalid thresholds (`-0.1`, `1.01`, `NaN`, `Inf`, `True`, `"0.65"`) raise `ValueError`, and changing `settings.CANDIDATE_SIMILARITY_THRESHOLD` (`0.90` vs `0.50`) controls retrieval in both `CandidateRetriever` and `EvidenceAnalysisCitationAgent`.

### Updated Existing Expectations
- `ai-service/tests/test_agents_individual_matrix.py`:
  - `test_evidence_agent_filters_non_evidence_deduplicates_bounds_llm_and_traps_errors`: passed explicit `CandidateRetriever(min_similarity_threshold=0.45)` matching its `assert max_sim >= 0.45` fixture setup.
  - `test_orchestrator_persist_traces_false_isolation_and_failure_boundary`: updated offline fallback expectation for `findings[0]` from `CONFORMING` to `REQUIRES_HUMAN_REVIEW`.
- `ai-service/tests/test_multi_agent_integration_matrix.py`:
  - `test_level2_health_center_multi_agent_workflow_order_and_provenance`: updated offline fallback expectation for `HC-INF-01` from `CONFORMING` to `REQUIRES_HUMAN_REVIEW` while preserving SHA-256 locator assertions.
- `ai-service/tests/test_critic_feedback_and_reliability.py`:
  - `test_epistemic_separation_and_advisory_invariants`: updated `_sample_manifest_and_locator` text to clear the `0.65` configured retrieval threshold.

---

## 6. Exact Test Commands & Outcomes

Run from `ai-service/`:
```powershell
& "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe" -m pytest tests/test_evidence_provenance_and_integrity.py tests/test_fastapi_service.py tests/test_critic_feedback_and_reliability.py tests/test_packaging_and_config.py tests/test_startup_imports.py tests/test_agents_individual_matrix.py tests/test_multi_agent_integration_matrix.py tests/test_arabic_normalization.py tests/test_declarative_registry.py tests/test_hasher.py tests/test_ledger_tampering.py tests/test_storage.py tests/test_exporters.py
```
- **Outcome:** **75 passed, 1 skipped** in **40.74s**.
- **Skipped Test:** `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` (local Ollama daemon `127.0.0.1:11434` / `qwen3:4b-instruct` offline during test run).
- **.NET / Frontend / Database:** Zero `.NET`, frontend, DTO contract, schema, or migration files were modified.

---

## 7. Remaining Limitations

- In offline/degraded mode (no local Ollama LLM), valid operational evidence without explicit negative/conflict signals produces a conservative `REQUIRES_HUMAN_REVIEW` (`PARTIAL`) proposal rather than `CONFORMING`, requiring Quality Manager review or live local LLM reasoning.
- Live LLM proposal tests require an active local Ollama instance with the configured model pulled.

---

## 8. Advisory-Only Governance Confirmation

All AI findings remain strictly advisory (`advisory_only=True`, `review_state=PROPOSED_BY_SYSTEM`). Final compliance decisions, nonconformities, evidence acceptance, and audit closure remain exclusively with `ROLE_QUALITY_MANAGER`.

---

## 9. Commit SHA & Push Status

- **Repository:** `https://github.com/mohammad2004-ai/ISO-Project.git`
- **Branch:** `main` (`origin/main`)
- **Commit Message:** `fix(ai-service): decouple compliance outcomes from similarity`
- **Push Status:** Committed and pushed to `origin/main` after full validation.
- **Commit SHA:** `78c80e34b9fc2101086075edba0e7dd5dbc62ba6`

---

## 10. Remediation 02.1 — Legacy Evaluator Path

**Baseline Commit:** `78c80e34b9fc2101086075edba0e7dd5dbc62ba6`

### 10.1 Scope Clarification

Remediation 02 (`78c80e34b9fc2101086075edba0e7dd5dbc62ba6`) decoupled compliance conclusions from similarity in the Multi-Agent path (`ComplianceGapAnalysisAgent`). However, the legacy sequential evaluation path (`EvidenceEvaluator.evaluate_criterion` in `ai-service/src/engine/evidence_evaluator.py`) remained reachable via `AuditPipeline.run_audit` whenever `settings.MULTI_AGENT_ENABLED` is `false` or `use_multi_agent=False` is passed. Remediation 02.1 closes that legacy path.

### 10.2 Former Similarity-Driven Branches Removed

In `ai-service/src/engine/evidence_evaluator.py` (lines `221–241`, pre-remediation):
- `elif has_direct_evidence and max_sim >= 0.75:` → `CONFORMING` (`SUFFICIENT`)
- `elif has_direct_evidence and max_sim >= 0.50:` → `OBSERVATION` (`PARTIAL`)
- `else:` → `POTENTIAL_NONCONFORMITY` (`INSUFFICIENT`)

### 10.3 Corrected Conservative Fallback

`EvidenceEvaluator.evaluate_criterion` now reuses `assess_citation_signals` and `detect_conflicting_citations` from `src/agents/evidence_signals.py` and enforces:
- **Checklist / Reference Standard only:** `REQUIRES_HUMAN_REVIEW` (`INSUFFICIENT`)
- **Historical Audit Report / Website Evaluation only:** `REQUIRES_HUMAN_REVIEW` (`PARTIAL`)
- **Conflicting evidence:** `REQUIRES_HUMAN_REVIEW` (`PARTIAL`)
- **Explicit negative / deficiency signals:** `POTENTIAL_NONCONFORMITY` (`INSUFFICIENT`)
- **Blank templates, unapproved drafts, proposed plans, assertion-only text:** `REQUIRES_HUMAN_REVIEW` (`INSUFFICIENT`)
- **Verified direct operational candidates (no negative/conflict/non-proof signals):** `REQUIRES_HUMAN_REVIEW` (`PARTIAL`)
- **No candidates / trivial-only fragments:** Preserves `EVIDENCE_NOT_PROVIDED` and `AbsenceProvenanceRecord`
- **Diagnostics only:** `max_sim` remains strictly in `candidate_similarity_score`, `max_similarity_observed`, and retrieval telemetry. All findings remain `PROPOSED_BY_SYSTEM`.

### 10.4 Tests Added & Exact Outcomes

Added in `ai-service/tests/test_audit_engine.py`:
- `test_legacy_evaluator_high_similarity_and_similarity_independence` (similarity `0.95` vs `0.20` on identical content)
- `test_legacy_evaluator_preserves_content_based_signals_and_role_guards` (negative signals, blank templates/drafts/plans/assertions, checklist/reference/report/website roles)
- `test_audit_pipeline_legacy_mode_reaches_decoupled_evaluator` (`AuditPipeline.run_audit(..., use_multi_agent=False)`)

Executed commands and observed outcomes (from `ai-service/`):
- `pytest tests/test_audit_engine.py`: **7 passed, 0 failed** in **0.92s**.
- Full Python regression batch (including `tests/test_audit_engine.py`): **82 passed, 1 skipped** in **44.94s** (`test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` skipped because local Ollama was offline).

### 10.5 Files Changed & Follow-Up Commit

- `ai-service/src/engine/evidence_evaluator.py`
- `ai-service/tests/test_audit_engine.py`
- `docs/ai-remediation/AI-REMEDIATION-02-SIMILARITY-AND-EVIDENCE-SUFFICIENCY.md`
- **Commit Message:** `fix(ai-service): decouple legacy evaluator from similarity`
- **Branch:** `main` (`origin/main`)

