# TASK V2-07 — Defect Register

| Defect ID | Category | Severity | Description & Reproduction | Resolution / Disposition | Status |
| :--- | :--- | :-: | :--- | :--- | :--- |
| **DEF-V207-001** | Local Model Tag & Hardware Constraint | **Medium (Env/Config)** | Default `ZU_LOCAL_MODEL=qwen2.5:3b` is not installed locally; Ollama `0.40.5` skips `NVIDIA GeForce MX330` (`cc=610`) and runs on CPU+RAM. `qwen2.5:0.5b` passed `09-1` & `09-3` (`2/3`) but returned `usedLlmInference=false` on DOCX `09-2`. | Configured runtime env `ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_FALLBACK_MODEL=qwen2.5:0.5b`, `ZU_LLM_TIMEOUT=90`, `ZU_ANALYSIS_TIMEOUT_SECONDS=180` -> `09-ai-multi-agent-e2e.spec.ts` passed **`3/3`** (`3.3m`). | **Resolved (Runtime Config)** |
| **DEF-V207-002** | Optional External Reference Assets | **Info (Optional)** | `Optional REFERENCE_DIR does not exist at runtime` (`LAST DRAFTقوائم الفحص`), causing `2` deselected tests in `ai-service` `pytest`. | Documented as optional external reference corpus; all `219/219` selected Python AI tests pass without it. | **Documented / Non-Blocking** |

Zero **Critical** or **High** AI runtime, grounding, or governance defects remain.
