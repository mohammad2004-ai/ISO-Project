using System;
using System.Collections.Generic;
using System.Linq;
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
    [Route("api/v1/quality-officers")]
    public class QualityOfficersController : ControllerBase
    {
        private readonly IQualityOfficerService _service;
        private readonly IAuthService _authService;
        private readonly IResourceAuthorizationService _authz;

        public QualityOfficersController(
            IQualityOfficerService service,
            IAuthService authService,
            IResourceAuthorizationService authz)
        {
            _service = service;
            _authService = authService;
            _authz = authz;
        }

        [HttpGet]
        public async Task<ActionResult<List<QualityOfficerItemDto>>> GetOfficers()
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser || (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer))
            {
                return Forbid();
            }

            var officers = await _service.GetOfficersOverviewAsync();
            if (!caller.IsQualityManager)
            {
                var allowedUnitIds = await _authz.GetAllowedUnitIdsAsync(caller);
                officers = officers
                    .Where(o => allowedUnitIds.Contains(o.OrganizationalUnitId))
                    .ToList();
            }

            return Ok(officers);
        }

        [HttpGet("history/{unitId:guid}")]
        public async Task<ActionResult<List<AppointmentHistoryDto>>> GetHistory(Guid unitId)
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser || (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer))
            {
                return Forbid();
            }

            // Unit-scoped read access: non-QM roles (QO / Lead Auditor) can only inspect units within their authorized scope
            if (!caller.IsQualityManager)
            {
                var allowedUnitIds = await _authz.GetAllowedUnitIdsAsync(caller);
                if (!allowedUnitIds.Contains(unitId))
                {
                    return Forbid();
                }
            }

            var history = await _service.GetAppointmentHistoryAsync(unitId);
            return Ok(history);
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpGet("candidates")]
        public async Task<ActionResult<List<CandidateUserDto>>> GetCandidates([FromQuery] Guid? unitId)
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsQualityManager)
            {
                return Forbid();
            }

            if (!unitId.HasValue || unitId.Value == Guid.Empty)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_UNIT_ID",
                    Message = "معرف الوحدة التنظيمية مطلوب لاختيار المرشحين"
                });
            }

            try
            {
                var candidates = await _service.GetCandidatesAsync(unitId.Value);
                return Ok(candidates);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_OR_INACTIVE_UNIT",
                    Message = ex.Message
                });
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost("appoint")]
        public async Task<ActionResult<AppointmentHistoryDto>> AppointOfficer([FromBody] AppointOfficerRequest request)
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

            // Verify caller is active in database
            var isActive = await _authService.IsUserActiveAsync(callerUserId);
            if (!isActive)
            {
                return Forbid();
            }

            try
            {
                var historyDto = await _service.AppointOfficerAsync(request, callerUserId);
                return CreatedAtAction(nameof(GetHistory), new { unitId = request.OrganizationalUnitId }, historyDto);
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ErrorResponseDto
                {
                    ErrorCode = "OFFICER_ALREADY_ASSIGNED_TO_UNIT",
                    Message = ex.Message
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_REQUEST",
                    Message = ex.Message
                });
            }
            catch (ZU.IsoSystem.Api.Services.Security.QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost("remove")]
        public async Task<ActionResult<AppointmentHistoryDto>> RemoveOfficer([FromBody] RemoveOfficerRequest request)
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

            var isActive = await _authService.IsUserActiveAsync(callerUserId);
            if (!isActive)
            {
                return Forbid();
            }

            try
            {
                var historyDto = await _service.RemoveOfficerAsync(request, callerUserId);
                return Ok(historyDto);
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ErrorResponseDto
                {
                    ErrorCode = "OFFICER_ALREADY_REMOVED_OR_UNASSIGNED",
                    Message = ex.Message
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_REQUEST",
                    Message = ex.Message
                });
            }
            catch (ZU.IsoSystem.Api.Services.Security.QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }
    }
}
