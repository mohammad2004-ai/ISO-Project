# ZU-AuditIntel — Local Air-Gapped Multi-Agent Advisory Service

Advisory compliance analysis subsystem for ZU-ISO-System using LangGraph, SQLite checkpoints, and local Ollama inference.

> All AI outputs are strictly advisory (`advisory_only=true`, `review_state=PROPOSED_BY_SYSTEM`). Final audit, compliance, evidence-acceptance, and closure authority rests with the Quality Manager.

## Packaging & Local Installation (Offline)

Inside the existing virtual environment (`.venv`):

```powershell
# If setuptools + wheel are present:
.venv\Scripts\pip.exe install --no-index --no-build-isolation --no-deps -e .

# In air-gapped environments where `wheel` is not installed (uses setup.py + pyproject.toml):
.venv\Scripts\python.exe setup.py develop --no-deps
```

## Validated Loopback Startup

Validate configuration without starting HTTP listeners:

```powershell
.venv\Scripts\python.exe -m src.api --check-config
```

Start the FastAPI service strictly on loopback (`http://127.0.0.1:8001` by default):

```powershell
.venv\Scripts\python.exe -m src.api
```

> Note: On Windows hosts whose workspace path contains non-ASCII characters (e.g., Arabic folder names), invoke `.venv\Scripts\python.exe -m src.api` rather than `zu-auditintel-api.exe` (setuptools' legacy `.exe` launcher wrapper cannot decode UTF-8 shebang paths). On ASCII paths, `zu-auditintel-api` also works directly.

Service configuration environment variables (see `.env.example`):

- `ZU_API_HOST`: Must be loopback (`127.0.0.1`, `localhost`, or `::1`). Default `127.0.0.1`.
- `ZU_API_PORT`: Port between `1` and `65535`. Default `8001`.
- `ZU_AI_SERVICE_TOKEN`: **Required** internal service-to-service credential (sent via `X-ZU-AI-Service-Token` by `.NET` `AiServiceSettings__ServiceToken`). Startup fails closed if unset.
- `ZU_OLLAMA_HOST`: Must be local loopback `http(s)` URL. Default `http://localhost:11434`.
- `ZU_LOCAL_MODEL`: Primary local Ollama model tag. Default `qwen2.5:3b` (verified locally in `TASK V2-07` with `qwen3:4b-instruct`, `Q4_K_M`, digest `0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`).
- `ZU_FALLBACK_MODEL`: Secondary local model tag. Default `qwen2.5:1.5b` (verified locally with `qwen2.5:0.5b`, `Q4_K_M`, digest `a8b0c51577010a279d933d14c2a8ab4b268079d44c5c8830c0a93900f1827c67`).
- `ZU_LLM_TIMEOUT`: Per-call Ollama HTTP timeout in seconds (default `45`; recommended `90` for CPU-backed `4B` quantized models).
- `ZU_ENABLE_CLOUD_API`: Must remain `false` (startup fails closed if enabled).

> Official Launch Path: Always start the service via `python -m src.api` (or `zu-auditintel-api` on ASCII paths). Direct `uvicorn src.api.server:app` invocation is intentionally unsupported so external bind overrides cannot bypass loopback and token validation.

## Health & Readiness Endpoints

- `GET /health`: Returns minimal liveness (`status: "healthy"`, `process_healthy: true`, `advisory_only: true`, `air_gapped`) for unauthenticated probes without disclosing model tags, Ollama host, warnings, or errors. Authenticated callers (`X-ZU-AI-Service-Token`) receive full diagnostic details.
- `GET /ready`: Requires `X-ZU-AI-Service-Token` and reports repository/database and inference readiness.
- `GET /ready`: Verifies configuration invariants and SQLite repository connectivity. Pass `?require_inference=true` to return `503` when the configured local Ollama model is unavailable.

## Test Suites

- Offline/unit + service tests (no external downloads or Ollama daemon required):
  ```powershell
  .venv\Scripts\python.exe -m pytest tests\test_packaging_and_config.py tests\test_critic_feedback_and_reliability.py tests\test_fastapi_service.py tests\test_startup_imports.py
  ```
- Note on reference-asset tests: Some legacy calibration/pipeline tests inspect `ZU_REFERENCE_DIR` (`LAST DRAFTقوائم الفحص`), which is optional at runtime when external checklist files are mounted elsewhere.
