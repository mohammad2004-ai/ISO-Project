using System;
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
    [Route("api/v1/audits/{auditId:guid}/report")]
    [Authorize]
    public class AuditReportsController : ControllerBase
    {
        private readonly IAuditReportService _reportService;

        public AuditReportsController(IAuditReportService reportService)
        {
            _reportService = reportService;
        }

        [HttpGet]
        [HttpGet("preview")]
        public async Task<ActionResult<OfficialAuditReportDto>> GetOrPreviewReport(Guid auditId)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var report = await _reportService.BuildOfficialReportAsync(auditId, callerUserId);
                return Ok(report);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (TransitionValidationException ex)
            {
                return Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("preview")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<OfficialAuditReportDto>> PreviewOfficialReportWithOverrides(
            Guid auditId,
            [FromBody] FinalizeOfficialReportRequest? request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var report = await _reportService.PreviewOfficialReportAsync(auditId, request, callerUserId);
                return Ok(report);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (TransitionValidationException ex)
            {
                return Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpPost("finalize")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<OfficialAuditReportDto>> FinalizeOfficialReport(Guid auditId, [FromBody] FinalizeOfficialReportRequest? request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var finalized = await _reportService.FinalizeOfficialReportAsync(auditId, request ?? new FinalizeOfficialReportRequest(), callerUserId);
                return Ok(finalized);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (TransitionValidationException ex)
            {
                return Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        [HttpGet("export")]
        public async Task<IActionResult> ExportOfficialReport(Guid auditId, [FromQuery] string format = "pdf", [FromQuery] string lang = "bilingual")
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            if (!TryParseLanguage(lang, out var parsedLang))
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_EXPORT_LANGUAGE",
                    Message = "لغة التصدير غير صالحة؛ القيم المعتمدة: ar أو en أو bilingual."
                });
            }

            try
            {
                var (content, contentType, fileName, sha256) = await _reportService.ExportOfficialReportAsync(auditId, format, parsedLang, callerUserId);
                Response.Headers["X-Content-SHA256"] = sha256;
                return File(content, contentType, fileName);
            }
            catch (AuditNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = ex.Message });
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto { ErrorCode = "INVALID_EXPORT_FORMAT", Message = ex.Message });
            }
            catch (TransitionValidationException ex)
            {
                return Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
        }

        private bool TryGetCallerUserId(out Guid callerUserId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(userIdStr, out callerUserId);
        }

        private static bool TryParseLanguage(string? raw, out ReportExportLanguage lang)
        {
            switch ((raw ?? "bilingual").Trim().ToLowerInvariant())
            {
                case "ar":
                case "arabic":
                    lang = ReportExportLanguage.Ar;
                    return true;
                case "en":
                case "english":
                    lang = ReportExportLanguage.En;
                    return true;
                case "bilingual":
                case "both":
                case "":
                    lang = ReportExportLanguage.Bilingual;
                    return true;
                default:
                    lang = ReportExportLanguage.Bilingual;
                    return false;
            }
        }
    }
}
