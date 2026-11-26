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
    [Authorize]
    [Route("api/v1/dashboard")]
    public class DashboardController : ControllerBase
    {
        private readonly IDashboardService _dashboardService;

        public DashboardController(IDashboardService dashboardService)
        {
            _dashboardService = dashboardService;
        }

        [HttpGet("metrics")]
        public async Task<ActionResult<DashboardMetricsDto>> GetMetrics(CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var userId))
            {
                return Unauthorized();
            }

            try
            {
                var metrics = await _dashboardService.GetMetricsAsync(userId, cancellationToken);
                return Ok(metrics);
            }
            catch (QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }

        [HttpGet("v2/overview")]
        public async Task<ActionResult<V2InstitutionalOverviewDto>> GetV2Overview(
            [FromQuery] Guid? unitId = null,
            [FromQuery] string? category = null,
            [FromQuery] string? search = null,
            CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var userId))
            {
                return Unauthorized();
            }

            try
            {
                return Ok(await _dashboardService.GetV2InstitutionalOverviewAsync(userId, unitId, category, search, cancellationToken));
            }
            catch (QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }

        [HttpGet("v2/search")]
        public async Task<ActionResult<V2GlobalSearchResponseDto>> SearchV2(
            [FromQuery] string? q = null,
            [FromQuery] Guid? unitId = null,
            [FromQuery] string? type = null,
            CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var userId))
            {
                return Unauthorized();
            }

            try
            {
                return Ok(await _dashboardService.SearchV2Async(userId, q, unitId, type, cancellationToken));
            }
            catch (QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }

        [HttpGet("v2/findings")]
        public async Task<ActionResult<List<V2CrossEntityFindingDto>>> GetV2Findings(
            [FromQuery] Guid? unitId = null,
            [FromQuery] string? status = null,
            [FromQuery] string? severity = null,
            [FromQuery] bool? overdueOnly = null,
            CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var userId))
            {
                return Unauthorized();
            }

            try
            {
                return Ok(await _dashboardService.GetV2FindingsAsync(userId, unitId, status, severity, overdueOnly, cancellationToken));
            }
            catch (QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }

        [HttpGet("v2/evidence")]
        public async Task<ActionResult<V2CrossEntityEvidenceOverviewDto>> GetV2Evidence(
            [FromQuery] Guid? unitId = null,
            [FromQuery] Guid? auditId = null,
            [FromQuery] string? search = null,
            CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var userId))
            {
                return Unauthorized();
            }

            try
            {
                return Ok(await _dashboardService.GetV2EvidenceOverviewAsync(userId, unitId, auditId, search, cancellationToken));
            }
            catch (QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }

        [HttpGet("v2/reports")]
        public async Task<ActionResult<List<V2CrossEntityReportItemDto>>> GetV2Reports(
            [FromQuery] Guid? unitId = null,
            [FromQuery] DateTime? fromUtc = null,
            [FromQuery] DateTime? toUtc = null,
            CancellationToken cancellationToken = default)
        {
            if (!User.TryGetCallerUserId(out var userId))
            {
                return Unauthorized();
            }

            try
            {
                return Ok(await _dashboardService.GetV2ReportsAsync(userId, unitId, fromUtc, toUtc, cancellationToken));
            }
            catch (QualityManagerAuthorizationException)
            {
                return Forbid();
            }
        }
    }
}
