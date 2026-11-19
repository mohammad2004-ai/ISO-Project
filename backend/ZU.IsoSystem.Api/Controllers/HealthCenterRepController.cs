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
    [Route("api/v1/health-center-rep")]
    [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
    public class HealthCenterRepController : ControllerBase
    {
        private readonly IHealthCenterRepService _service;

        public HealthCenterRepController(IHealthCenterRepService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        [HttpGet]
        public async Task<ActionResult<HealthCenterRepCurrentDto>> GetCurrent(CancellationToken cancellationToken)
        {
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                return Ok(await _service.GetCurrentAsync(callerUserId, cancellationToken));
            }
            catch (HealthCenterRepException ex)
            {
                return MapException(ex);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpGet("candidates")]
        public async Task<ActionResult<List<HealthCenterRepCandidateDto>>> GetCandidates(CancellationToken cancellationToken)
        {
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                return Ok(await _service.GetCandidatesAsync(callerUserId, cancellationToken));
            }
            catch (HealthCenterRepException ex)
            {
                return MapException(ex);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpGet("history")]
        public async Task<ActionResult<List<HealthCenterRepHistoryItemDto>>> GetHistory(CancellationToken cancellationToken)
        {
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                return Ok(await _service.GetHistoryAsync(callerUserId, cancellationToken));
            }
            catch (HealthCenterRepException ex)
            {
                return MapException(ex);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("assign")]
        public async Task<ActionResult<HealthCenterRepHistoryItemDto>> Assign(
            [FromBody] AssignHealthCenterRepRequest request,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var created = await _service.AssignAsync(request, callerUserId, cancellationToken);
                return CreatedAtAction(nameof(GetCurrent), null, created);
            }
            catch (HealthCenterRepException ex)
            {
                return MapException(ex);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("revoke")]
        public async Task<ActionResult<HealthCenterRepHistoryItemDto>> Revoke(
            [FromBody] RevokeHealthCenterRepRequest request,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                return Ok(await _service.RevokeAsync(request, callerUserId, cancellationToken));
            }
            catch (HealthCenterRepException ex)
            {
                return MapException(ex);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("replace")]
        public async Task<ActionResult<HealthCenterRepHistoryItemDto>> Replace(
            [FromBody] ReplaceHealthCenterRepRequest request,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!User.TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                return Ok(await _service.ReplaceAsync(request, callerUserId, cancellationToken));
            }
            catch (HealthCenterRepException ex)
            {
                return MapException(ex);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        private ActionResult MapException(HealthCenterRepException ex)
        {
            return StatusCode(ex.StatusCode, new ErrorResponseDto
            {
                ErrorCode = ex.ErrorCode,
                Message = ex.Message
            });
        }
    }
}

