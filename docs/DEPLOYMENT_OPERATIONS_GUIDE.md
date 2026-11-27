# ZU-ISO-System Enterprise Deployment & Operations Guide

## 1. Architecture Overview (Unified V1+V2 Institutional Platform)

ZU-ISO-System runs as a unified institutional quality & ISO audit platform covering all **23 operational entities** (16 academic faculties + 7 administrative/service centers, including the Health Center) plus 2 structural hierarchy units:

- **Backend (`backend/ZU.IsoSystem.Api`)**: ASP.NET Core 10 Web API backed exclusively by **Native JSON Storage** (`FileSystemJsonStore` with atomic WAL commits, SHA-256 integrity validation, and optimistic concurrency). Zero PostgreSQL runtime dependency.
- **Frontend (`frontend`)**: React 19 + TypeScript + Vite bilingual (Arabic RTL / English LTR) institutional portal.
- **AI Advisory Service (`ai-service`)**: Air-gapped FastAPI + LangGraph multi-agent pipeline (`Applicability`, `Evidence`, `Compliance`, `Critic`) backed by local **Ollama** (`qwen3:4b-instruct`) and `sqlite-vec` / `RapidFuzz` hybrid retrieval. All AI outputs are strictly advisory.

---

## 2. Quick Enterprise Startup

```powershell
# Start Backend + Frontend + Local AI Service (Ollama + FastAPI)
.\scripts\start-enterprise.ps1

# Stop all services cleanly
.\scripts\stop-enterprise.ps1
```

Optional flags:
- `-Environment Production`: Runs Vite preview and enforces explicit `JWT_SECRET_KEY` and `ZU_AI_SERVICE_TOKEN`.
- `-SkipAi`: Starts Backend + Frontend only (AI advisory disabled gracefully).
- `-StorageRoot "D:\ZU-ISO-Data"`: Overrides `ZU_JSON_STORAGE_ROOT` (must remain outside the Git repository).

---

## 3. Native JSON Storage Backup & Recovery

Create an external ZIP snapshot of `ZU_JSON_STORAGE_ROOT`:

```powershell
.\scripts\backup-json-storage.ps1
```

Backups are written to `%LOCALAPPDATA%\ZU-ISO-System\backups\zu-iso-json-backup-<timestamp>.zip`.

---

## 4. Production Security Checklist

1. Set `ASPNETCORE_ENVIRONMENT=Production`.
2. Provision `JWT_SECRET_KEY` (at least 32 characters) and `ZU_AI_SERVICE_TOKEN` via OS environment / secret manager.
3. Point `ZU_JSON_STORAGE_ROOT` to a dedicated, backed-up directory outside the source tree.
4. Keep `ZU_ALLOW_DEV_USER_SEED` unset (`false`) in Production so synthetic development accounts are never seeded.
5. Keep `ZU_ENABLE_CLOUD_API=false` and `ZU_OLLAMA_HOST=http://127.0.0.1:11434` to preserve strict air-gapped operation.
