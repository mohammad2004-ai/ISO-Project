using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
    [Route("api/v1/audits/{auditId:guid}")]
    public class AiAdvisoryController : ControllerBase
    {
        private readonly IAiAdvisoryService _aiAdvisoryService;

        public AiAdvisoryController(IAiAdvisoryService aiAdvisoryService)
        {
            _aiAdvisoryService = aiAdvisoryService;
        }

        [HttpGet("ai-status")]
        public async Task<ActionResult<AiServiceStatusDto>> GetAiStatus(Guid auditId, CancellationToken cancellationToken)
        {
            var status = await _aiAdvisoryService.GetServiceStatusAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(status.CorrelationId))
            {
                Response.Headers["X-Correlation-ID"] = status.CorrelationId;
            }
            return Ok(status);
        }

        [HttpGet("ai-runs")]
        public async Task<ActionResult<List<AiAnalysisRunSummaryDto>>> GetAiRuns(Guid auditId)
        {
            var runs = await _aiAdvisoryService.GetAnalysisRunsAsync(auditId);
            return Ok(runs);
        }

        [HttpGet("ai-runs/{runId:guid}")]
        public async Task<ActionResult<AiAuditDraftBundleDto>> GetAiRunBundle(Guid auditId, Guid runId)
        {
            try
            {
                var bundle = await _aiAdvisoryService.GetDraftBundleAsync(auditId, runId);
                return Ok(bundle);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = "AI_RUN_NOT_FOUND", Message = ex.Message });
            }
        }

        [HttpGet("ai-drafts")]
        public async Task<ActionResult<AiAuditDraftBundleDto>> GetAiDrafts(Guid auditId, [FromQuery] Guid? runId = null)
        {
            try
            {
                var bundle = await _aiAdvisoryService.GetDraftBundleAsync(auditId, runId);
                return Ok(bundle);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = "AI_RUN_NOT_FOUND", Message = ex.Message });
            }
        }

        [HttpGet("ai-drafts/{draftId}/decisions")]
        public async Task<ActionResult<List<AiDraftReviewDecisionDto>>> GetDraftDecisions(Guid auditId, string draftId)
        {
            var history = await _aiAdvisoryService.GetDraftDecisionHistoryAsync(auditId, draftId);
            return Ok(history);
        }

        [HttpPost("ai-analyze")]
        public async Task<ActionResult<AiAuditDraftBundleDto>> TriggerAiAnalysis(
            Guid auditId,
            [FromBody] TriggerAiAnalysisRequest? request,
            CancellationToken cancellationToken)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var bundle = await _aiAdvisoryService.RunAdvisoryAnalysisAsync(
                    auditId,
                    request ?? new TriggerAiAnalysisRequest(),
                    callerUserId,
                    cancellationToken);
                if (!string.IsNullOrWhiteSpace(bundle.CorrelationId))
                {
                    Response.Headers["X-Correlation-ID"] = bundle.CorrelationId;
                }
                return Ok(bundle);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
            catch (TransitionValidationException ex) when (ex.ErrorCode == AuditTransitionErrorCodes.ScopeViolation)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (TransitionValidationException ex) when (ex.ErrorCode == AuditTransitionErrorCodes.AuditNotEditable)
            {
                return Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (AiServiceUnavailableException ex)
            {
                if (!string.IsNullOrWhiteSpace(ex.CorrelationId))
                {
                    Response.Headers["X-Correlation-ID"] = ex.CorrelationId;
                }
                return StatusCode(503, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return StatusCode(503, new ErrorResponseDto { ErrorCode = "AI_SERVICE_UNAVAILABLE", Message = ex.Message });
            }
        }

        [HttpPost("ai-drafts/{draftId}/decision")]
        public async Task<ActionResult<AiFindingDraftDto>> RecordQmDecision(
            Guid auditId,
            string draftId,
            [FromBody] QmDraftDecisionRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var updated = await _aiAdvisoryService.RecordQmDecisionAsync(auditId, draftId, request, callerUserId);
                return Ok(updated);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
            catch (TransitionValidationException ex) when (ex.ErrorCode == AuditTransitionErrorCodes.ScopeViolation)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (TransitionValidationException ex) when (ex.ErrorCode == AuditTransitionErrorCodes.AuditNotEditable)
            {
                return Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = "AI_DRAFT_NOT_FOUND", Message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto { ErrorCode = "INVALID_QM_DECISION", Message = ex.Message });
            }
        }
    }
}

