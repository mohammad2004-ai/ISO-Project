import abc
import time
from typing import Any, Dict, List, Optional
from config.logging_config import logger
from src.agents.inference.local_engine import EngineUnavailableError, LocalInferenceEngine
from src.agents.protocols import AgentRole, AgentStatus, AgentTraceEntry


class BaseAgent(abc.ABC):
    """Abstract base class for all autonomous agents in ZU-AuditIntel.
    
    Mandatory Agent Invariants:
      1. Explicit Role & Responsibilities.
      2. Typed inputs and outputs via Pydantic schemas.
      3. Scoped permissions and allowed tools.
      4. Auditable execution trace recording.
      5. Graceful handling of local LLM offline status.
    """

    def __init__(
        self,
        role: AgentRole,
        inference_engine: Optional[LocalInferenceEngine] = None,
        allowed_tools: Optional[List[str]] = None,
    ):
        self.role = role
        self.engine = inference_engine or LocalInferenceEngine()
        self.allowed_tools = allowed_tools or []

    def _call_local_llm(
        self,
        prompt: str,
        system_prompt: Optional[str] = None,
        format_json: bool = False,
        num_predict: Optional[int] = None,
    ):
        """Invokes the local LLM if available; raises EngineUnavailableError if offline."""
        if num_predict is not None:
            try:
                return self.engine.generate(
                    prompt=prompt,
                    system_prompt=system_prompt,
                    format_json=format_json,
                    num_predict=num_predict,
                )
            except TypeError:
                pass
        return self.engine.generate(
            prompt=prompt,
            system_prompt=system_prompt,
            format_json=format_json,
        )

    def is_llm_available(self) -> bool:
        """Returns True if the local language model daemon is running and model is loaded."""
        health = self.engine.check_health()
        return health.is_connected and health.is_model_ready

    def create_trace(
        self,
        session_id: str,
        criterion_id: str,
        status: AgentStatus,
        input_summary: str,
        output_summary: str,
        duration_ms: float,
        critic_verdict: Optional[Any] = None,
        critic_notes: Optional[str] = None,
        used_llm: bool = False,
        model_name_override: Optional[str] = None,
    ) -> AgentTraceEntry:
        """Constructs an auditable trace entry with truthful model attribution."""
        if model_name_override:
            model_name = model_name_override
        elif used_llm:
            model_name = self.engine.model_name
        else:
            model_name = "RULE_GUARD_NO_LLM"
        return AgentTraceEntry(
            session_id=session_id,
            criterion_id=criterion_id,
            agent_role=self.role,
            status=status,
            model_name=model_name,
            execution_time_ms=round(duration_ms, 2),
            input_summary=input_summary[:300],
            output_summary=output_summary[:500],
            critic_verdict=critic_verdict,
            critic_notes=critic_notes,
        )
