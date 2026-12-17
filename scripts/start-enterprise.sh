#!/usr/bin/env bash
set -euo pipefail

# Unified Linux/macOS launcher for ZU-ISO-System
# Starts: (optional) Ollama -> FastAPI LangGraph AI Service -> .NET 10 Backend -> React Frontend

ENVIRONMENT="${1:-Development}"
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
STORAGE_ROOT="${ZU_JSON_STORAGE_ROOT:-$HOME/.local/share/zu-iso-system/json-storage}"
LOCAL_MODEL="${ZU_LOCAL_MODEL:-qwen2.5:3b}"
LOGS_DIR="$REPO_ROOT/logs/enterprise"
PIDS_FILE="$REPO_ROOT/scripts/.enterprise.pids"

mkdir -p "$LOGS_DIR" "$STORAGE_ROOT"
: > "$PIDS_FILE"

if [[ -z "${ZU_AI_SERVICE_TOKEN:-}" ]]; then
  if [[ "$ENVIRONMENT" == "Production" ]]; then
    echo "FATAL: ZU_AI_SERVICE_TOKEN must be set explicitly in Production." >&2
    exit 1
  fi
  ZU_AI_SERVICE_TOKEN="$(openssl rand -base64 24 2>/dev/null || python3 -c 'import secrets; print(secrets.token_urlsafe(24))')"
fi

if [[ -z "${JWT_SECRET_KEY:-}" ]]; then
  if [[ "$ENVIRONMENT" == "Production" ]]; then
    echo "FATAL: JWT_SECRET_KEY (min 32 bytes) must be set explicitly in Production." >&2
    exit 1
  fi
  JWT_SECRET_KEY="$(openssl rand -base64 32 2>/dev/null || python3 -c 'import secrets; print(secrets.token_urlsafe(32))')"
fi

wait_http_ok() {
  local url="$1"
  local timeout="${2:-30}"
  local header="${3:-}"
  local deadline=$((SECONDS + timeout))
  while (( SECONDS < deadline )); do
    if [[ -n "$header" ]]; then
      if curl -fsS -H "$header" "$url" >/dev/null 2>&1; then return 0; fi
    else
      if curl -fsS "$url" >/dev/null 2>&1; then return 0; fi
    fi
    sleep 1
  done
  return 1
}

# 1. Optional Ollama
OLLAMA_BIN="$(command -v ollama || true)"
if [[ -z "$OLLAMA_BIN" && -x "$HOME/.local/bin/ollama" ]]; then
  OLLAMA_BIN="$HOME/.local/bin/ollama"
fi

if [[ -n "$OLLAMA_BIN" ]]; then
  if ! curl -fsS "http://127.0.0.1:11434/api/tags" >/dev/null 2>&1; then
    echo "[1/4] Starting Ollama on 127.0.0.1:11434..."
    OLLAMA_HOST="127.0.0.1:11434" nohup "$OLLAMA_BIN" serve >"$LOGS_DIR/ollama.out.log" 2>"$LOGS_DIR/ollama.err.log" &
    echo "ollama:$!" >> "$PIDS_FILE"
    wait_http_ok "http://127.0.0.1:11434/api/tags" 15 || echo "Warning: Ollama not ready; AI service will run in degraded deterministic mode."
  fi
  if curl -fsS "http://127.0.0.1:11434/api/tags" >/dev/null 2>&1; then
    if ! OLLAMA_HOST="127.0.0.1:11434" "$OLLAMA_BIN" list 2>/dev/null | grep -qF "$LOCAL_MODEL"; then
      echo "    Pulling Ollama model '$LOCAL_MODEL'..."
      OLLAMA_HOST="127.0.0.1:11434" "$OLLAMA_BIN" pull "$LOCAL_MODEL" || true
    fi
  fi
fi

# 2. FastAPI LangGraph AI Service
AI_PYTHON="$REPO_ROOT/ai-service/.venv/bin/python"
if [[ ! -x "$AI_PYTHON" ]]; then
  AI_PYTHON="$(command -v python3 || true)"
fi

AI_ENABLED="false"
if [[ -n "$AI_PYTHON" ]]; then
  echo "[2/4] Starting ZU-AuditIntel AI Service on 127.0.0.1:8001 (model: $LOCAL_MODEL)..."
  (
    cd "$REPO_ROOT/ai-service"
    ZU_API_HOST="127.0.0.1" \
    ZU_API_PORT="8001" \
    ZU_OLLAMA_HOST="http://127.0.0.1:11434" \
    ZU_LOCAL_MODEL="$LOCAL_MODEL" \
    ZU_LLM_TIMEOUT="90" \
    ZU_ANALYSIS_TIMEOUT_SECONDS="240" \
    ZU_ENABLE_CLOUD_API="false" \
    ZU_MULTI_AGENT_ENABLED="true" \
    ZU_AI_SERVICE_TOKEN="$ZU_AI_SERVICE_TOKEN" \
    nohup "$AI_PYTHON" -m src.api --host 127.0.0.1 --port 8001 >"$LOGS_DIR/ai-service.out.log" 2>"$LOGS_DIR/ai-service.err.log" &
    echo "ai-service:$!" >> "$PIDS_FILE"
  )
  if wait_http_ok "http://127.0.0.1:8001/health" 30 "X-ZU-AI-Service-Token: $ZU_AI_SERVICE_TOKEN"; then
    AI_ENABLED="true"
    echo "    AI Service healthy on http://127.0.0.1:8001"
  else
    echo "Warning: AI Service did not respond on /health; continuing with AI advisory disabled."
  fi
fi

# 3. .NET 10 Backend API
echo "[3/4] Starting ZU.IsoSystem.Api on http://127.0.0.1:5299..."
(
  cd "$REPO_ROOT/backend"
  ASPNETCORE_ENVIRONMENT="$ENVIRONMENT" \
  ASPNETCORE_URLS="http://127.0.0.1:5299" \
  ZU_JSON_STORAGE_ROOT="$STORAGE_ROOT" \
  JWT_SECRET_KEY="$JWT_SECRET_KEY" \
  AiServiceSettings__Enabled="$AI_ENABLED" \
  AiServiceSettings__BaseUrl="$([[ "$AI_ENABLED" == "true" ]] && echo 'http://127.0.0.1:8001' || echo '')" \
  AiServiceSettings__ServiceToken="$ZU_AI_SERVICE_TOKEN" \
  ZU_ALLOW_DEV_USER_SEED="$([[ "$ENVIRONMENT" == "Development" ]] && echo 'true' || echo 'false')" \
  nohup dotnet run --project ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj --no-launch-profile >"$LOGS_DIR/backend.out.log" 2>"$LOGS_DIR/backend.err.log" &
  echo "backend:$!" >> "$PIDS_FILE"
)

if ! wait_http_ok "http://127.0.0.1:5299/api/v1/health" 60; then
  echo "ERROR: Backend failed /api/v1/health. Check $LOGS_DIR/backend.err.log" >&2
  exit 1
fi
echo "    Backend API healthy on http://127.0.0.1:5299"

# 4. React Frontend
echo "[4/4] Starting Frontend on http://127.0.0.1:5173..."
(
  cd "$REPO_ROOT/frontend"
  VITE_API_PROXY_TARGET="http://127.0.0.1:5299" \
  nohup npx vite --host 127.0.0.1 --port 5173 --strictPort >"$LOGS_DIR/frontend.out.log" 2>"$LOGS_DIR/frontend.err.log" &
  echo "frontend:$!" >> "$PIDS_FILE"
)

wait_http_ok "http://127.0.0.1:5173" 30
echo ""
echo "ZU-ISO-System Stack READY:"
echo "  Frontend : http://127.0.0.1:5173"
echo "  Backend  : http://127.0.0.1:5299/api/v1/health"
echo "  AI API   : $([[ "$AI_ENABLED" == "true" ]] && echo 'http://127.0.0.1:8001/health' || echo 'Disabled')"
echo "  Storage  : $STORAGE_ROOT"
echo "  Stop cmd : ./scripts/stop-enterprise.sh"
