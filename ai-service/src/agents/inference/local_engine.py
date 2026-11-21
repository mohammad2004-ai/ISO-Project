import json
import re
import time
from typing import Any, Dict, List, Optional
from urllib.parse import urlparse
import httpx
from pydantic import BaseModel, Field

from config.logging_config import logger
from config.settings import is_loopback_host, settings
from src.core.cancellation import AnalysisCancelledError


class AirGapViolationError(Exception):
    """Raised when an external or cloud endpoint is supplied to the local inference engine."""
    pass


class EngineUnavailableError(Exception):
    """Raised when the local inference engine (e.g. Ollama daemon) is not reachable or model missing."""
    pass


class EngineHealth(BaseModel):
    """Diagnostic health status of the local inference engine."""
    is_connected: bool = False
    host: str
    available_models: List[str] = Field(default_factory=list)
    active_model: str
    is_model_ready: bool = False
    latency_ms: Optional[float] = None
    error_message: Optional[str] = None


class EngineResponse(BaseModel):
    """Response returned from a local inference execution."""
    raw_text: str
    parsed_json: Optional[Dict[str, Any]] = None
    model_name: str
    prompt_tokens: Optional[int] = None
    completion_tokens: Optional[int] = None
    duration_ms: float = 0.0


class LocalInferenceEngine:
    """Manages strictly local, air-gapped language model inference for ZU-AuditIntel agents.
    
    GUARANTEES:
      1. Strictly Air-Gapped: Only loopback addresses (127.0.0.1, localhost, ::1) are permitted.
      2. Honest Status: If the engine or model is offline, check_health() reports it explicitly.
      3. No Fake Hallucination: generate() never returns simulated responses if the model is absent.
    """

    def __init__(
        self,
        host: Optional[str] = None,
        model_name: Optional[str] = None,
        timeout_seconds: Optional[int] = None,
        cancellation: Optional[Any] = None,
        http_client: Optional[httpx.Client] = None,
    ):
        self.host = (host or settings.OLLAMA_HOST).rstrip("/")
        self.model_name = model_name or settings.LOCAL_MODEL_NAME
        self.timeout = timeout_seconds or settings.LOCAL_LLM_TIMEOUT
        self.cancellation = cancellation
        self._http_client = http_client
        self._last_health_check_time: float = 0.0
        self._cached_health: Optional[EngineHealth] = None
        self._cache_ttl_seconds: float = 10.0
        self._enforce_airgap()

    def _enforce_airgap(self) -> None:
        """Ensures the endpoint is strictly local loopback."""
        parsed = urlparse(self.host)
        hostname = (parsed.hostname or "").strip()
        if parsed.scheme not in ("http", "https") or not parsed.netloc or not is_loopback_host(hostname):
            err = (
                f"Air-gap violation: Attempted to configure external or non-loopback LLM host '{self.host}'. "
                "Only local loopback hosts (127.0.0.1, localhost, ::1) are permitted to safeguard Zarqa University data."
            )
            logger.critical(err)
            raise AirGapViolationError(err)

    @staticmethod
    def _extract_json_payload(raw_text: str) -> Optional[Dict[str, Any]]:
        """Extracts a JSON object from model output, tolerating thinking tags and markdown fences."""
        cleaned = (raw_text or "").strip()
        if not cleaned:
            return None

        # Strip reasoning blocks (e.g., <think>...</think>) if emitted by Qwen3 models
        cleaned = re.sub(r"<think>.*?</think>", "", cleaned, flags=re.DOTALL | re.IGNORECASE).strip()

        # Strip markdown code fences if present
        fence_match = re.search(r"```(?:json)?\s*(.*?)\s*```", cleaned, flags=re.DOTALL | re.IGNORECASE)
        candidates = [cleaned]
        if fence_match:
            candidates.insert(0, fence_match.group(1).strip())

        for cand in candidates:
            if not cand:
                continue
            try:
                val = json.loads(cand)
                if isinstance(val, dict):
                    return val
            except json.JSONDecodeError:
                pass

        # Fallback: extract first balanced outermost JSON object substring
        start = cleaned.find("{")
        while start != -1:
            depth = 0
            in_string = False
            escaped = False
            for idx in range(start, len(cleaned)):
                ch = cleaned[idx]
                if in_string:
                    if escaped:
                        escaped = False
                    elif ch == "\\":
                        escaped = True
                    elif ch == '"':
                        in_string = False
                    continue
                if ch == '"':
                    in_string = True
                elif ch == "{":
                    depth += 1
                elif ch == "}":
                    depth -= 1
                    if depth == 0:
                        snippet = cleaned[start : idx + 1]
                        try:
                            val = json.loads(snippet)
                            if isinstance(val, dict):
                                return val
                        except json.JSONDecodeError:
                            break
            start = cleaned.find("{", start + 1)

        return None

    def _request(self, method: str, url: str, *, timeout_seconds: float, **kwargs):
        """Dispatches GET/POST via injected shared client (explicit timeout) or ephemeral client."""
        if self._http_client is not None:
            return getattr(self._http_client, method)(url, timeout=timeout_seconds, **kwargs)
        with httpx.Client(timeout=timeout_seconds) as client:
            return getattr(client, method)(url, **kwargs)

    def check_health(self, force_refresh: bool = False) -> EngineHealth:
        """Probes the local Ollama/compatible daemon and checks model availability."""
        now = time.time()
        if not force_refresh and self._cached_health and (now - self._last_health_check_time) < self._cache_ttl_seconds:
            return self._cached_health

        start_time = time.perf_counter()
        health = EngineHealth(
            is_connected=False,
            host=self.host,
            active_model=self.model_name,
        )

        try:
            resp = self._request("get", f"{self.host}/api/tags", timeout_seconds=1.0)

            latency = (time.perf_counter() - start_time) * 1000.0
            health.latency_ms = round(latency, 2)

            if resp.status_code == 200:
                health.is_connected = True
                data = resp.json()
                models = [m.get("name", "") for m in data.get("models", [])]
                health.available_models = models

                # Exact tag check when tag is explicit; otherwise allow :latest
                if ":" in self.model_name:
                    found = any(m == self.model_name for m in models)
                else:
                    found = any(m == self.model_name or m == f"{self.model_name}:latest" for m in models)
                health.is_model_ready = found
                if not found:
                    health.error_message = (
                        f"Local engine connected, but model '{self.model_name}' is not downloaded. "
                        f"Available local models: {models or 'None'}"
                    )
            else:
                health.error_message = f"Engine returned HTTP status {resp.status_code}: {resp.text[:150]}"

        except httpx.ConnectError:
            health.error_message = (
                f"Cannot connect to local LLM daemon at '{self.host}'. "
                "Ensure Ollama or a local OpenAI-compatible inference server is running on this port."
            )
        except Exception as ex:
            health.error_message = f"Inference engine health check error: {str(ex)}"

        self._cached_health = health
        self._last_health_check_time = time.time()
        return health


    def generate(
        self,
        prompt: str,
        system_prompt: Optional[str] = None,
        format_json: bool = False,
        temperature: float = 0.1,
        num_predict: int = 512,
        cancellation: Optional[Any] = None,
    ) -> EngineResponse:
        """Executes inference on the local model."""
        active_cancel = cancellation if cancellation is not None else self.cancellation
        if active_cancel is not None:
            active_cancel.raise_if_cancelled()

        health = self.check_health()
        if not health.is_connected or not health.is_model_ready:
            raise EngineUnavailableError(
                f"Local LLM is unavailable: {health.error_message or 'Daemon not reachable'}"
            )

        if active_cancel is not None:
            active_cancel.raise_if_cancelled()

        payload: Dict[str, Any] = {
            "model": self.model_name,
            "prompt": prompt,
            "stream": False,
            "think": False,
            "options": {
                "temperature": temperature,
                "num_predict": max(64, int(num_predict)),
                "repeat_penalty": 1.15,
            },
        }
        if system_prompt:
            payload["system"] = system_prompt
        if format_json:
            payload["format"] = "json"

        start_time = time.perf_counter()
        try:
            resp = self._request(
                "post",
                f"{self.host}/api/generate",
                timeout_seconds=float(self.timeout),
                json=payload,
            )
            if active_cancel is not None:
                active_cancel.raise_if_cancelled()
            duration_ms = (time.perf_counter() - start_time) * 1000.0

            if resp.status_code != 200:
                raise EngineUnavailableError(
                    f"Inference error from local engine (HTTP {resp.status_code}): {resp.text[:200]}"
                )

            result_data = resp.json()
            raw_text = result_data.get("response", "").strip()

            parsed_json = None
            if format_json:
                parsed_json = self._extract_json_payload(raw_text)
                if parsed_json is None:
                    logger.warning("Failed to decode expected JSON from local model output.")

            return EngineResponse(
                raw_text=raw_text,
                parsed_json=parsed_json,
                model_name=self.model_name,
                prompt_tokens=result_data.get("prompt_eval_count"),
                completion_tokens=result_data.get("eval_count"),
                duration_ms=round(duration_ms, 2),
            )
        except AnalysisCancelledError:
            raise
        except httpx.TimeoutException:
            raise EngineUnavailableError(f"Inference timed out after {self.timeout}s.")
        except Exception as ex:
            if isinstance(ex, EngineUnavailableError):
                raise
            raise EngineUnavailableError(f"Local inference call failed: {str(ex)}")
