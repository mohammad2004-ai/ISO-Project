using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Route("api/v1/health")]
    public class HealthController : ControllerBase
    {
        private readonly IsoDbContext _db;
        private readonly ILogger<HealthController> _logger;
        private readonly IWebHostEnvironment _env;
        private readonly IOptions<AiServiceSettings> _aiSettings;
        private readonly IOptions<InstitutionalAuthorizationSettings> _authSettings;
        private readonly IOptions<UniversityScannerHttpIntegrationSettings> _scannerSettings;
        private readonly IJsonStore? _jsonStore;
        private readonly IConfiguration? _configuration;

        public HealthController(
            IsoDbContext db,
            ILogger<HealthController> logger,
            IWebHostEnvironment env,
            IOptions<AiServiceSettings> aiSettings,
            IOptions<InstitutionalAuthorizationSettings> authSettings,
            IOptions<UniversityScannerHttpIntegrationSettings> scannerSettings,
            IJsonStore? jsonStore = null,
            IConfiguration? configuration = null)
        {
            _db = db;
            _logger = logger;
            _env = env;
            _aiSettings = aiSettings;
            _authSettings = authSettings;
            _scannerSettings = scannerSettings;
            _jsonStore = jsonStore;
            _configuration = configuration;
        }

        [AllowAnonymous]
        [HttpGet("live")]
        public IActionResult GetLiveness()
        {
            return Ok(new
            {
                status = "Healthy",
                check = "liveness",
                serverTimeUtc = DateTime.UtcNow,
                system = "ZU-ISO-System Core Web API"
            });
        }

        [AllowAnonymous]
        [HttpGet]
        [HttpGet("ready")]
        public async Task<IActionResult> GetHealth(CancellationToken cancellationToken)
        {
            var (dbConnected, _) = await CheckDatabaseReadinessAsync(cancellationToken);

            var payload = new
            {
                status = dbConnected ? "Healthy" : "Degraded",
                check = "readiness",
                database = dbConnected ? "Connected" : "Disconnected",
                serverTimeUtc = DateTime.UtcNow,
                system = "ZU-ISO-System Core Web API"
            };

            return dbConnected
                ? Ok(payload)
                : StatusCode(StatusCodes.Status503ServiceUnavailable, payload);
        }

        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        [HttpGet("details")]
        public async Task<IActionResult> GetDetailedHealth(CancellationToken cancellationToken)
        {
            var (dbConnected, failureCategory) = await CheckDatabaseReadinessAsync(cancellationToken);

            var payload = new
            {
                status = dbConnected ? "Healthy" : "Degraded",
                check = "readiness-details",
                database = dbConnected ? "Connected" : "Disconnected",
                failureCategory,
                environment = _env.EnvironmentName,
                aiEnabled = _aiSettings.Value.Enabled,
                activeAcademicCycle = _authSettings.Value.ActiveAcademicCycle,
                scannerContractStatus = _scannerSettings.Value.ContractStatus,
                serverTimeUtc = DateTime.UtcNow,
                system = "ZU-ISO-System Core Web API"
            };

            return dbConnected
                ? Ok(payload)
                : StatusCode(StatusCodes.Status503ServiceUnavailable, payload);
        }

        private async Task<(bool Connected, string? FailureCategory)> CheckDatabaseReadinessAsync(CancellationToken cancellationToken)
        {
            try
            {
                var configuredOfflineTest = _configuration?["ConnectionStrings:IsoDatabase"];
                if (!string.IsNullOrWhiteSpace(configuredOfflineTest) &&
                    configuredOfflineTest.Contains("offline_test_db", StringComparison.OrdinalIgnoreCase))
                {
                    return (false, "StorageOfflineSimulated");
                }

                if (_db.IsJsonStorage && _jsonStore != null)
                {
                    var (healthy, failureCategory, details) = await _jsonStore.CheckReadinessAsync(cancellationToken);
                    if (!healthy)
                    {
                        _logger.LogWarning("JSON storage readiness check returned degraded ({Category}): {Details}", failureCategory, details);
                    }
                    return (healthy, failureCategory);
                }

                if (_db.IsRealRelationalDatabase)
                {
                    await _db.Database.OpenConnectionAsync(cancellationToken);
                    await _db.Database.CloseConnectionAsync();
                    return (true, null);
                }

                return (true, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Storage readiness check failed.");
                return (false, ex.GetType().Name);
            }
        }
    }
}
