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
- `ZU_OLLAMA_HOST`: Must be local loopback `http(s)` URL. Default `http://localhost:11434`.
- `ZU_LOCAL_MODEL`: Primary local Ollama model tag. Default `qwen2.5:3b`.
- `ZU_ENABLE_CLOUD_API`: Must remain `false` (startup fails closed if enabled).

## Health & Readiness Endpoints

- `GET /health`: Reports process health (`status: "healthy"`, `process_healthy: true`), loopback air-gap state, `inference_ready` (`ollama_connected` + `ollama_model_ready`), `available_models`, and `configuration_warnings`.
- `GET /ready`: Verifies configuration invariants and SQLite repository connectivity. Pass `?require_inference=true` to return `503` when the configured local Ollama model is unavailable.

## Test Suites

- Offline/unit + service tests (no external downloads or Ollama daemon required):
  ```powershell
  .venv\Scripts\python.exe -m pytest tests\test_packaging_and_config.py tests\test_critic_feedback_and_reliability.py tests\test_fastapi_service.py tests\test_startup_imports.py
  ```
- Note on reference-asset tests: Some legacy calibration/pipeline tests inspect `ZU_REFERENCE_DIR` (`LAST DRAFTقوائم الفحص`), which is optional at runtime when external checklist files are mounted elsewhere.
