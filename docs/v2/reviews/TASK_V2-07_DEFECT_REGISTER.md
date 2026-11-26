# TASK V2-07 — Defect Register

| Defect ID | Category | Severity | Description & Reproduction | Resolution / Disposition | Status |
| :--- | :--- | :-: | :--- | :--- | :--- |
| **DEF-V207-001** | Local Model Tag & Hardware Constraint | **Medium (Env/Config)** | Default `ZU_LOCAL_MODEL=qwen2.5:3b` is not installed locally; Ollama `0.40.5` skips `NVIDIA GeForce MX330` (`cc=610`) and runs on CPU+RAM. `qwen2.5:0.5b` passed `09-1` & `09-3` (`2/3`) but returned `usedLlmInference=false` on DOCX `09-2`. | Configured single primary model `ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_LLM_TIMEOUT=90`, `ZU_ANALYSIS_TIMEOUT_SECONDS=180` -> `09-ai-multi-agent-e2e.spec.ts` passed **`3/3`** (`3.4m`, `task-28828`). | **Resolved (Runtime Config)** |
| **DEF-V207-002** | Optional External Reference Assets | **Info (Optional)** | `Optional REFERENCE_DIR does not exist at runtime` (`LAST DRAFTقوائم الفحص`), causing `2` deselected tests in `ai-service` `pytest`. | Documented as optional external reference corpus; all `220/220` selected Python AI tests pass without it. | **Documented / Non-Blocking** |
| **DEF-V207-003** | Unused Fallback Setting & Doc Mismatch | **Medium (V2-07.1)** | `settings.py` defined `FALLBACK_MODEL_NAME` (`ZU_FALLBACK_MODEL`) with zero call sites in `ai-service/src/`, while docs referenced `ZU_FALLBACK_MODEL`. | Option B (`V2-07.1`): Removed `FALLBACK_MODEL_NAME` from `settings.py`, removed `ZU_FALLBACK_MODEL` from `.env.example` & `README.md`, added single-model regression test (`220/220` pass). | **Closed (V2-07.1)** |

Zero **Critical** or **High** AI runtime, grounding, or governance defects remain.
