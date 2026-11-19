using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Route("api/v1/cap")]
    [Authorize]
    public class CapController : ControllerBase
    {
        private readonly ICapService _capService;
        private readonly IResourceAuthorizationService _authz;

        public CapController(ICapService capService, IResourceAuthorizationService authz)
        {
            _capService = capService;
            _authz = authz;
        }

        [HttpPost("events")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<IActionResult> SubmitEvent(
            [FromBody] SubmitCapEventRequest request,
            CancellationToken cancellationToken)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            if (!Guid.TryParse(userIdStr, out var callerUserId) || callerUserId == Guid.Empty)
            {
                return Unauthorized(new { errorCode = CapErrorCodes.InvalidActorIdentity, message = "هوية المستخدم غير موثقة." });
            }

            var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();

            try
            {
                var result = await _capService.SubmitEventAsync(request, callerUserId, roles, cancellationToken);
                if (result.IsIdempotentReplay)
                {
                    Response.Headers["Idempotency-Replayed"] = "true";
                }
                return Ok(result);
            }
            catch (CapDomainException ex)
            {
                return StatusCode(ex.HttpStatusCode, new { errorCode = ex.ErrorCode, message = ex.Message });
            }
        }

        [HttpPost("findings/{findingId:guid}/rebuild-projection")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<IActionResult> RebuildProjection(
            Guid findingId,
            [FromQuery] Guid auditId,
            CancellationToken cancellationToken)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            if (!Guid.TryParse(userIdStr, out var callerUserId) || callerUserId == Guid.Empty)
            {
                return Unauthorized(new { errorCode = CapErrorCodes.InvalidActorIdentity, message = "هوية المستخدم غير موثقة." });
            }

            var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();

            try
            {
                var projection = await _capService.RebuildProjectionAsync(findingId, auditId, callerUserId, roles, cancellationToken);
                return Ok(projection);
            }
            catch (CapDomainException ex)
            {
                return StatusCode(ex.HttpStatusCode, new { errorCode = ex.ErrorCode, message = ex.Message });
            }
        }

        [HttpGet("findings/{findingId:guid}/projection")]
        public async Task<IActionResult> GetProjection(
            Guid findingId,
            [FromQuery] Guid auditId,
            CancellationToken cancellationToken)
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized(new { errorCode = CapErrorCodes.InvalidActorIdentity, message = "هوية المستخدم غير موثقة." });
            }

            var authCheck = await _authz.AuthorizeAuditReadAsync(callerUserId, auditId, cancellationToken);
            if (!authCheck.Caller.IsQualityManager && !authCheck.IsAllowed)
            {
                return Forbid();
            }
            if (!authCheck.AuditExists)
            {
                return NotFound(new { errorCode = CapErrorCodes.FindingNotFound, message = "مسقط الإجراءات التصحيحية غير موجود." });
            }
            if (!authCheck.IsAllowed)
            {
                return Forbid();
            }

            var projection = await _capService.GetProjectionAsync(findingId, auditId, cancellationToken);
            if (projection == null)
            {
                return NotFound(new { errorCode = CapErrorCodes.FindingNotFound, message = "مسقط الإجراءات التصحيحية غير موجود." });
            }

            return Ok(projection);
        }

        [HttpGet("findings/{findingId:guid}/events")]
        public async Task<IActionResult> GetEvents(
            Guid findingId,
            [FromQuery] Guid auditId,
            CancellationToken cancellationToken)
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized(new { errorCode = CapErrorCodes.InvalidActorIdentity, message = "هوية المستخدم غير موثقة." });
            }

            var authCheck = await _authz.AuthorizeAuditReadAsync(callerUserId, auditId, cancellationToken);
            if (!authCheck.Caller.IsQualityManager && !authCheck.IsAllowed)
            {
                return Forbid();
            }
            if (!authCheck.AuditExists)
            {
                return NotFound(new { errorCode = CapErrorCodes.FindingNotFound, message = "سجل الإجراءات التصحيحية غير موجود." });
            }
            if (!authCheck.IsAllowed)
            {
                return Forbid();
            }

            try
            {
                var events = await _capService.GetEventsAsync(findingId, auditId, cancellationToken);
                return Ok(events);
            }
            catch (CapDomainException ex)
            {
                return StatusCode(ex.HttpStatusCode, new { errorCode = ex.ErrorCode, message = ex.Message });
            }
        }
    }
}

