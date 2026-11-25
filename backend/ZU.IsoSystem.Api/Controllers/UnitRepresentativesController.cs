using System;
using System.Collections.Generic;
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
    [Route("api/v1/unit-representatives")]
    [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
    public class UnitRepresentativesController : ControllerBase
    {
        private readonly IUnitRepresentativeService _service;

        public UnitRepresentativesController(IUnitRepresentativeService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        [HttpGet]
        public async Task<ActionResult<UnitRepresentativeOverviewDto>> GetOverview([FromQuery] Guid? unitId = null, CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.GetOverviewAsync(callerUserId, unitId, cancellationToken));
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpGet("history")]
        public async Task<ActionResult<List<UnitRepresentativeAssignmentDto>>> GetHistory([FromQuery] Guid? unitId = null, CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.GetHistoryAsync(callerUserId, unitId, cancellationToken));
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("assign")]
        public async Task<ActionResult<UnitRepresentativeAssignmentDto>> Assign([FromBody] AssignUnitRepresentativeRequest request, CancellationToken cancellationToken = default)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                var created = await _service.AssignAsync(request, callerUserId, cancellationToken);
                return CreatedAtAction(nameof(GetOverview), null, created);
            }
            catch (UnitRepresentativeException ex)
            {
                return StatusCode(ex.StatusCode, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("replace")]
        public async Task<ActionResult<UnitRepresentativeAssignmentDto>> Replace([FromBody] AssignUnitRepresentativeRequest request, CancellationToken cancellationToken = default)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.ReplaceAsync(request, callerUserId, cancellationToken));
            }
            catch (UnitRepresentativeException ex)
            {
                return StatusCode(ex.StatusCode, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("revoke")]
        public async Task<ActionResult<UnitRepresentativeAssignmentDto>> Revoke([FromBody] RevokeUnitRepresentativeRequest request, CancellationToken cancellationToken = default)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.RevokeAsync(request, callerUserId, cancellationToken));
            }
            catch (UnitRepresentativeException ex)
            {
                return StatusCode(ex.StatusCode, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }
    }
}
