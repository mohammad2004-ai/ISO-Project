> [!IMPORTANT]
> **2026-11-21 Post-Remediation 06 Verification Reconciliation:** This historical report (2026-11-13) predates R06 and the Native JSON Storage migration. On current `main`: (1) the Python suite stands at `204 passed` offline + `2 passed` live Ollama, (2) `.NET` full suite passes `610 / 610` against Native JSON + in-memory test harnesses (PostgreSQL runtime retired), (3) live real Health Center DOCX table testing caught and fixed a `VerificationCriticAgent` / `CandidateRetriever` multi-cell coordinate collision bug, and (4) full 4-tier React -> .NET -> FastAPI -> Ollama E2E (`09-ai-multi-agent-e2e.spec.ts`) is now implemented and passing. Authoritative current reports: [`01_AGENT_AND_LANGGRAPH_RUNTIME_VERIFICATION.md`](../multi-agent-runtime-verification/01_AGENT_AND_LANGGRAPH_RUNTIME_VERIFICATION.md) & [`04_FULL_STACK_INTEGRATION_AND_E2E_REPORT.md`](../multi-agent-runtime-verification/04_FULL_STACK_INTEGRATION_AND_E2E_REPORT.md).

# MULTI-AGENT INTEGRATION TEST REPORT (LEVEL 2 & .NET BOUNDARY)

**Date:** 2026-11-13  
**Python Integration Suites:** `tests\test_multi_agent_integration_matrix.py`, `tests\test_langgraph_multi_agent.py`, `tests\test_critic_feedback_and_reliability.py`, `tests\test_fastapi_service.py`  
**Cross-Service .NET Integration Suite:** `backend\ZU.IsoSystem.Api.Tests\Dev06AiMasIntegrationTests.cs`

---

## 1. Level 2 Multi-Agent Workflow Results

Verified inside the targeted run (`10/10 passed`, `79.64s`) and full `pytest` run (`87 passed, 9 expected REFERENCE_DIR-absent failures`):

| Test Function | End-to-End Integration Path Verified | Outcome |
|---|---|---|
| `test_level2_health_center_multi_agent_workflow_order_and_provenance` | Executes 5 Health Center criteria through `LeadOrchestratorAgent` -> `AuditGraphBuilder` (`StateGraph` + SQLite checkpoint):<br>1. `HC-INF-01` operational SOP -> `CONFORMING`, `PROPOSED_BY_SYSTEM`, `advisory_only=True`, SHA-256 locator preserved.<br>2. `HC-COMP-02` unapproved draft -> blocked from `CONFORMING` -> `REQUIRES_HUMAN_REVIEW`.<br>3. `HC-TRN-03` conflicting approved SOP vs missing training record -> `REQUIRES_HUMAN_REVIEW` with conflict surfaced.<br>4. `HC-CAL-04` conditional `**` item -> bypassed Evidence/Compliance cleanly -> `REQUIRES_HUMAN_REVIEW`.<br>5. `HC-FIN-05` missing evidence + scanned PDF -> `EVIDENCE_NOT_PROVIDED` + OCR uncertainty.<br>Also asserts exact trace ordering: `APPLICABILITY_GOVERNANCE -> EVIDENCE_ANALYSIS -> COMPLIANCE_GAP -> VERIFICATION_CRITIC -> FINALIZATION_PERSISTENCE`. | **PASSED** |
| `test_level2_critic_ocr_confusion_triggers_retry_and_remediation` | Forces first `ComplianceGapAnalysisAgent` pass to omit OCR warning over a scanned PDF dossier. Confirms `VerificationCriticAgent` emits `REJECTED_OCR_PENDING_CONFUSION` (`target_agent=COMPLIANCE_GAP`), LangGraph loops back cleanly, `ComplianceGapAnalysisAgent` remediates the proposal OCR notice, and second Critic pass emits `APPROVED`. | **PASSED** |
| `test_level2_fastapi_distinguishes_agent_error_from_domain_finding` | Calls `POST /api/v1/analyze-audit` with Ollama offline -> returns `200`, `execution_status="DEGRADED_NO_LLM"`, `agent_errors_count == 0`. Then injects `RuntimeError` into `LeadOrchestratorAgent.orchestrate_item` -> isolates fault into HTTP `200`, `execution_status="AGENT_ERROR"`, `agent_errors_count >= 1`, leaving no silent fake compliance conclusion. | **PASSED** |

Additional existing multi-agent & API integration suites verified PASSING in the final full `pytest` run:
- `tests\test_critic_feedback_and_reliability.py`: All **9 / 9** tests passed (routing Critic rejections back to Evidence or Compliance nodes, bounded retry escalation on repeated rejection, malformed Critic feedback error trapping, epistemic separation, advisory-only invariants).
- `tests\test_fastapi_service.py`: All tests passed (`GET /health`, `GET /ready`, `POST /api/v1/analyze-item`, `POST /api/v1/analyze-audit`, Base64 PDF/DOCX ingestion, SHA-256 mismatch 422 rejection, scanned PDF OCR flagging, `X-Correlation-ID` propagation).
- `tests\test_langgraph_multi_agent.py`: All **10** non-reference tests passed (structure/compilation, conditional & exempt routing, bounded Critic retry loop, SQLite checkpoint resumption, deterministic vs LLM separation, live Ollama contract). (*1 test `test_langgraph_end_to_end_audit_with_reference_dossier` failed only due to absent external `LAST DRAFTقوائم الفحص` folder.*)

---

## 2. .NET <-> Python FastAPI <-> MAS Integration Verification (`DEV-06`)

Command executed after final fixes to both `src\api\server.py` and `Services\AiAnalysisService.cs`:
```powershell
dotnet test "C:\Users\moham\Desktop\ISO Frontend\backend\ZU.IsoSystem.Api.Tests\ZU.IsoSystem.Api.Tests.csproj" --filter "FullyQualifiedName~Dev06AiMasIntegrationTests" --verbosity normal
```
**Observed Outcome:** **7 / 7 PASSED** (0 Failed, 0 Skipped, 0 Warnings, 0 Errors; test execution `18.18s`, total MSBuild + test `20.67s`):
1. `CircuitBreaker_ClosedOpenHalfOpenClosed_And_LoopbackValidation` — **PASSED**
2. `ControlledLoopback_ReadyQwen3B_And_TruthfulRuleGuardClassification` — **PASSED** (verifies spoofed `"RULE_GUARD_NO_LLM"` / `degraded_mode=true` never promoted to `COMPLETED_WITH_LLM`)
3. `HttpPipeline_JwtRoles_AllEndpoints_CorrelationHeader_And_503FailurePersistence` — **PASSED** (enforces `ROLE_QUALITY_MANAGER` authorization and correlation ID propagation)
4. `HumanInTheLoop_GovernanceDecisions_PreserveAiOriginal_AppendHistory_ExplicitPromotion_AndGuards` — **PASSED** (verifies AI drafts stay isolated until explicit Quality Manager decision)
5. `LivePythonSubprocess_HealthReadiness_And_AnalyzeAudit_DegradedNoInference_PersistsStructuredHistory` — **PASSED** (spawns real Python uvicorn subprocess via `.venv`, hits `/health`, `/ready`, `POST /api/v1/analyze-audit`, persists structured history in EF Core InMemory store)
6. `Resilience_RetryOn503_Timeout_MalformedAndUnsafeAdvisoryFalse_And_UnavailablePersistHistory` — **PASSED**
7. `StaticSqlVerification_Dev06MigrationsPreserveInvariants_And_V14_1_PostflightRemainsUntouched` — **PASSED**

---

## 3. Cross-Service Defect Caught & Fixed During Integration

During live `LivePythonSubprocess_...` + Level 3 testing:
1. Adding an unintended `AgentStatus.SKIPPED` check in `server.py` initially caused an HTTP 500 `AttributeError` in Python subprocess calls because `AgentStatus` defines only `SUCCESS`, `RETRY_REQUESTED`, `REJECTED`, `ERROR`, `DEGRADED_NO_LLM`. Removing that check restored clean 7/7 passing `.NET` subprocess tests.
2. Both `server.py:_summarize_traces` and `AiAnalysisService.cs:EvaluateTruthfulExecution` previously categorized deterministic `VERIFICATION_CRITIC` and short-text `EVIDENCE_ANALYSIS` traces (`RULE_GUARD_NO_LLM`, `status="SUCCESS"`) as degraded fallbacks (`has_llm_fallback=True` / `anyLlmRoleDegraded=true`). Both services were aligned so genuine `COMPLIANCE_GAP` LLM executions report `COMPLETED_WITH_LLM` (`degraded_mode=False`) while degraded/failed runs still force `DEGRADED_NO_LLM` / `AGENT_ERROR`.

