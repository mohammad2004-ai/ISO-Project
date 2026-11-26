using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/v1/audits")]
    public class AuditsController : ControllerBase
    {
        private readonly IAuditService _auditService;
        private readonly IAuthService _authService;

        public AuditsController(IAuditService auditService, IAuthService authService)
        {
            _auditService = auditService;
            _authService = authService;
        }

        [HttpGet]
        public async Task<ActionResult<List<AuditItemDto>>> GetAudits([FromQuery] AuditFilterDto? filter)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var userId))
            {
                return Unauthorized();
            }

            if (!User.IsInRole("ROLE_QUALITY_MANAGER"))
            {
                return Forbid();
            }

            filter ??= new AuditFilterDto();

            var audits = await _auditService.GetAuditsAsync(filter);
            return Ok(audits);
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<AuditDetailDto>> GetAuditById(Guid id)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var userId))
            {
                return Unauthorized();
            }

            if (!User.IsInRole("ROLE_QUALITY_MANAGER"))
            {
                return Forbid();
            }

            var audit = await _auditService.GetAuditByIdAsync(id);
            if (audit == null)
            {
                return NotFound(new { message = "عملية التدقيق المحددة غير موجودة" });
            }

            return Ok(audit);
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost]
        public async Task<ActionResult<AuditItemDto>> CreateAudit([FromBody] CreateAuditRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var callerUserId))
            {
                return Unauthorized();
            }

            // Verify that the user is still active in the database
            var isActive = await _authService.IsUserActiveAsync(callerUserId);
            if (!isActive)
            {
                return Forbid();
            }

            // Check if Idempotency-Key header is present and request body didn't specify one
            if (string.IsNullOrWhiteSpace(request.IdempotencyKey) && Request.Headers.TryGetValue("Idempotency-Key", out var headerKey))
            {
                request.IdempotencyKey = headerKey.ToString().Trim();
            }

            try
            {
                var audit = await _auditService.CreateAuditAsync(request, callerUserId);
                if (audit is IdempotentAuditItemDto { IsReplay: true })
                {
                    Response.Headers.Append("Idempotency-Replayed", "true");
                    return Ok(audit);
                }
                return CreatedAtAction(nameof(GetAuditById), new { id = audit.Id }, audit);
            }
            catch (IdempotencyConflictException ex)
            {
                return Conflict(new { message = ex.Message });
            }
            catch (TransitionValidationException ex)
            {
                return Conflict(new ErrorResponseDto
                {
                    ErrorCode = ex.ErrorCode,
                    Message = ex.Message
                });
            }
            catch (AuditScopeException ex)
            {
                return StatusCode(403, new ErrorResponseDto
                {
                    ErrorCode = ex.ErrorCode,
                    Message = ex.Message
                });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto
                {
                    ErrorCode = ex.ErrorCode,
                    Message = ex.Message
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost("{id:guid}/transitions")]
        public async Task<ActionResult<AuditDetailDto>> TransitionAudit(Guid id, [FromBody] TransitionAuditRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var callerUserId))
            {
                return Unauthorized();
            }

            var isActive = await _authService.IsUserActiveAsync(callerUserId);
            if (!isActive)
            {
                return Forbid();
            }

            if (string.IsNullOrWhiteSpace(request.ToStatus))
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = AuditTransitionErrorCodes.UnsupportedTargetStatus,
                    Message = "يجب تحديد حالة التدقيق المستهدفة."
                });
            }

            // TECH-DEC-09: Idempotency Key Extraction, Normalization & Conflict Resolution
            string? headerKey = null;
            if (Request.Headers.TryGetValue("Idempotency-Key", out var headerVal))
            {
                var trimmedHeader = headerVal.ToString().Trim();
                if (!string.IsNullOrEmpty(trimmedHeader))
                {
                    headerKey = trimmedHeader;
                }
            }

            string? bodyKey = null;
            if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
            {
                var trimmedBody = request.IdempotencyKey.Trim();
                if (!string.IsNullOrEmpty(trimmedBody))
                {
                    bodyKey = trimmedBody;
                }
            }

            // 1. Conflict Check: If both header and body provide keys and their normalized values differ -> HTTP 400
            if (headerKey != null && bodyKey != null && !string.Equals(headerKey, bodyKey, StringComparison.Ordinal))
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
                    Message = "تعارض في مفتاح عدم التكرار بين ترويسة الطلب (Header) وجسم الطلب (Body)."
                });
            }

            // 2. Fallback Resolution: Use bodyKey if present; otherwise fallback to headerKey
            var effectiveKey = bodyKey ?? headerKey;

            // 3. Absence Check: If neither is present -> HTTP 400
            if (string.IsNullOrWhiteSpace(effectiveKey))
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
                    Message = "مفتاح الأصالة (Idempotency Key) إلزامي في جسم الطلب أو ترويسة Idempotency-Key."
                });
            }

            // 4. Length Validation: Ensure key does not exceed 100 characters
            if (effectiveKey.Length > 100)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = AuditTransitionErrorCodes.InvalidIdempotencyKey,
                    Message = "مفتاح الأصالة (Idempotency Key) يجب ألا يتجاوز 100 حرف."
                });
            }

            request.IdempotencyKey = effectiveKey;

            try
            {
                var result = await _auditService.TransitionAuditAsync(id, request, callerUserId);
                if (result.IsReplay)
                {
                    Response.Headers.Append("Idempotency-Replayed", "true");
                }
                return Ok(result.Audit);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto
                {
                    ErrorCode = AuditTransitionErrorCodes.AuditNotFound,
                    Message = ex.Message
                });
            }
            catch (TransitionValidationException ex)
            {
                if (ex.ErrorCode == AuditTransitionErrorCodes.ScopeViolation)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = ex.ErrorCode,
                        Message = ex.Message
                    });
                }

                if (ex.ErrorCode == AuditTransitionErrorCodes.AuditAuthorizationRequired)
                {
                    return Conflict(new ErrorResponseDto
                    {
                        ErrorCode = ex.ErrorCode,
                        Message = ex.Message
                    });
                }

                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = ex.ErrorCode,
                    Message = ex.Message
                });
            }
            catch (TransitionDisabledException ex)
            {
                return Conflict(new ErrorResponseDto
                {
                    ErrorCode = ex.ErrorCode,
                    Message = ex.Message
                });
            }
            catch (TransitionIdempotencyException ex)
            {
                return Conflict(new ErrorResponseDto
                {
                    ErrorCode = ex.ErrorCode,
                    Message = ex.Message
                });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto
                {
                    ErrorCode = ex.ErrorCode,
                    Message = ex.Message
                });
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPatch("{id:guid}/lead-auditor")]
        public async Task<ActionResult<AuditDetailDto>> AssignLeadAuditor(Guid id, [FromBody] AssignLeadAuditorRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var updated = await _auditService.AssignLeadAuditorAsync(id, request, callerUserId);
                return Ok(updated);
            }
            catch (Exception ex) when (MapAuditActionException(ex, out var actionResult))
            {
                return actionResult!;
            }
        }

        [HttpGet("{id:guid}/transitions")]
        public async Task<ActionResult<List<AuditTransitionHistoryDto>>> GetAuditTransitions(Guid id)
        {
            var authCheck = await AuthorizeAuditReadAsync(id);
            if (authCheck != null) return authCheck;

            try
            {
                var transitions = await _auditService.GetAuditTransitionsAsync(id);
                return Ok(transitions);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
        }

        [HttpGet("{id:guid}/scope")]
        public async Task<ActionResult<AuditScopeDto>> GetAuditScope(Guid id)
        {
            var authCheck = await AuthorizeAuditReadAsync(id);
            if (authCheck != null) return authCheck;

            try
            {
                var scope = await _auditService.GetAuditScopeAsync(id);
                return Ok(scope);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPut("{id:guid}/scope/classifications")]
        public async Task<ActionResult<AuditScopeDto>> UpsertAuditScope(Guid id, [FromBody] UpsertAuditScopeRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var updated = await _auditService.UpsertAuditScopeClassificationsAsync(id, request, callerUserId);
                return Ok(updated);
            }
            catch (Exception ex) when (MapAuditActionException(ex, out var actionResult))
            {
                return actionResult!;
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost("{id:guid}/scope/exemption")]
        public async Task<ActionResult<AuditScopeExemptionDto>> AuthorizeScopeExemption(Guid id, [FromBody] AuthorizeScopeExemptionRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var result = await _auditService.AuthorizeScopeExemptionAsync(id, request, callerUserId);
                return Ok(result);
            }
            catch (Exception ex) when (MapAuditActionException(ex, out var actionResult))
            {
                return actionResult!;
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost("{id:guid}/scope/ratify")]
        public async Task<ActionResult<AuditScopeSnapshotDto>> RatifyAuditScope(Guid id, [FromBody] RatifyAuditScopeRequest? request = null)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var snapshot = await _auditService.RatifyAuditScopeAsync(id, request, callerUserId);
                return Ok(snapshot);
            }
            catch (Exception ex) when (MapAuditActionException(ex, out var actionResult))
            {
                return actionResult!;
            }
        }

        [HttpGet("{id:guid}/findings")]
        public async Task<ActionResult<List<AuditFindingItemDto>>> GetAuditFindings(Guid id)
        {
            var authCheck = await AuthorizeAuditReadAsync(id);
            if (authCheck != null) return authCheck;

            try
            {
                var findings = await _auditService.GetAuditFindingsAsync(id);
                return Ok(findings);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost("{id:guid}/findings")]
        public async Task<ActionResult<AuditFindingItemDto>> LogAuditFinding(Guid id, [FromBody] LogAuditFindingRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var created = await _auditService.LogAuditFindingAsync(id, request, callerUserId);
                return Ok(created);
            }
            catch (Exception ex) when (MapAuditActionException(ex, out var actionResult))
            {
                return actionResult!;
            }
        }

        private bool TryGetCallerUserId(out Guid callerUserId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(userIdStr, out callerUserId);
        }

        private async Task<ActionResult?> AuthorizeAuditReadAsync(Guid auditId)
        {
            if (!TryGetCallerUserId(out var userId))
            {
                return Unauthorized();
            }

            // V1 operating model: official audits are strictly restricted to the Quality Manager
            var isQualityManager = User.IsInRole("ROLE_QUALITY_MANAGER");
            if (!isQualityManager)
            {
                return Forbid();
            }

            return null;
        }

        private bool MapAuditActionException(Exception ex, out ActionResult? result)
        {
            result = ex switch
            {
                AuditNotFoundException e => NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = e.Message }),
                QualityManagerAuthorizationException e => StatusCode(403, new ErrorResponseDto { ErrorCode = e.ErrorCode, Message = e.Message }),
                AuditScopeException e => StatusCode(403, new ErrorResponseDto { ErrorCode = e.ErrorCode, Message = e.Message }),
                TransitionValidationException e when e.ErrorCode == AuditTransitionErrorCodes.ScopeViolation => StatusCode(403, new ErrorResponseDto { ErrorCode = e.ErrorCode, Message = e.Message }),
                TransitionValidationException e => BadRequest(new ErrorResponseDto { ErrorCode = e.ErrorCode, Message = e.Message }),
                TransitionDisabledException e => Conflict(new ErrorResponseDto { ErrorCode = e.ErrorCode, Message = e.Message }),
                ArgumentException e => BadRequest(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.InvalidFindingRelationship, Message = e.Message }),
                _ => null
            };
            return result != null;
        }
    }
}
