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
    }
}
