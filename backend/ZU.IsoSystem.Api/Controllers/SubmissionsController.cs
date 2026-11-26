using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Route("api/v1/submissions")]
    [Authorize]
    public class SubmissionsController : ControllerBase
    {
        private readonly ISubmissionService _submissionService;

        public SubmissionsController(ISubmissionService submissionService)
        {
            _submissionService = submissionService;
        }

        [HttpGet("eligible-audits")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<List<SubmissionRequestEligibleAuditDto>>> GetEligibleAudits(
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var items = await _submissionService.GetEligibleAuditsAsync(callerUserId, cancellationToken);
                return Ok(items);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpGet("summary")]
        public async Task<ActionResult<DashboardSubmissionSummaryDto>> GetSummary(
            [FromQuery] Guid? unitId = null,
            CancellationToken cancellationToken = default)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var summary = await _submissionService.GetDashboardSubmissionSummaryAsync(
                    callerUserId,
                    unitId,
                    cancellationToken);
                return Ok(summary);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpGet]
        public async Task<ActionResult<List<SubmissionRequestSummaryDto>>> GetSubmissions(
            [FromQuery] Guid? auditId = null,
            [FromQuery] string? status = null,
            [FromQuery] Guid? unitId = null,
            CancellationToken cancellationToken = default)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var items = await _submissionService.GetSubmissionsAsync(callerUserId, auditId, status, unitId, cancellationToken);
                return Ok(items);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpGet("{requestId:guid}")]
        public async Task<ActionResult<SubmissionRequestDetailDto>> GetSubmissionDetail(
            Guid requestId,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var detail = await _submissionService.GetSubmissionDetailAsync(requestId, callerUserId, cancellationToken);
                return Ok(detail);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPost]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<SubmissionRequestDetailDto>> CreateRequest(
            [FromBody] CreateSubmissionRequestDto dto,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            if (!ModelState.IsValid) return BadRequest(ModelState);

            try
            {
                var created = await _submissionService.CreateRequestAsync(dto, callerUserId, cancellationToken);
                return Ok(created);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPut("{requestId:guid}/draft")]
        [Authorize(Roles = CallerAccessContext.HealthCenterRepRole + "," + CallerAccessContext.UnitRepRole)]
        public async Task<ActionResult<SubmissionRequestDetailDto>> SaveDraft(
            Guid requestId,
            [FromBody] SaveSubmissionDraftDto dto,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var updated = await _submissionService.SaveDraftAsync(
                    requestId, dto ?? new SaveSubmissionDraftDto(), callerUserId, cancellationToken);
                return Ok(updated);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPost("{requestId:guid}/attachments")]
        [Authorize(Roles = CallerAccessContext.HealthCenterRepRole + "," + CallerAccessContext.UnitRepRole)]
        [RequestSizeLimit(20 * 1024 * 1024)]
        public async Task<ActionResult<SubmissionAttachmentDto>> UploadAttachment(
            Guid requestId,
            [FromForm] IFormFile file,
            [FromForm] string? description = null,
            CancellationToken cancellationToken = default)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            if (file == null)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = SubmissionErrorCodes.ValidationFailed,
                    Message = "الملف المرفق مطلوب."
                });
            }

            try
            {
                var uploaded = await _submissionService.UploadAttachmentAsync(
                    requestId, file, description, callerUserId, cancellationToken);
                return Ok(uploaded);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpDelete("{requestId:guid}/attachments/{attachmentId:guid}")]
        [Authorize(Roles = CallerAccessContext.HealthCenterRepRole + "," + CallerAccessContext.UnitRepRole)]
        public async Task<ActionResult<SubmissionRequestDetailDto>> RemoveAttachment(
            Guid requestId,
            Guid attachmentId,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var detail = await _submissionService.RemoveAttachmentAsync(
                    requestId, attachmentId, callerUserId, cancellationToken);
                return Ok(detail);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPost("{requestId:guid}/submit")]
        [Authorize(Roles = CallerAccessContext.HealthCenterRepRole + "," + CallerAccessContext.UnitRepRole)]
        public async Task<ActionResult<SubmissionRequestDetailDto>> SubmitPackage(
            Guid requestId,
            [FromBody] SubmitSubmissionPackageDto? dto,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var detail = await _submissionService.SubmitPackageAsync(
                    requestId, dto ?? new SubmitSubmissionPackageDto(), callerUserId, cancellationToken);
                return Ok(detail);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPost("{requestId:guid}/start-review")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<SubmissionRequestDetailDto>> StartReview(
            Guid requestId,
            [FromBody] StartSubmissionReviewDto? dto,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var detail = await _submissionService.StartReviewAsync(
                    requestId, dto, callerUserId, cancellationToken);
                return Ok(detail);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPost("{requestId:guid}/return")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<SubmissionRequestDetailDto>> ReturnForCorrection(
            Guid requestId,
            [FromBody] ReturnSubmissionDto dto,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            if (!ModelState.IsValid) return BadRequest(ModelState);

            try
            {
                var detail = await _submissionService.ReturnForCorrectionAsync(
                    requestId, dto, callerUserId, cancellationToken);
                return Ok(detail);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPost("{requestId:guid}/accept")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<SubmissionRequestDetailDto>> AcceptForAuditReview(
            Guid requestId,
            [FromBody] AcceptSubmissionDto? dto,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var detail = await _submissionService.AcceptForAuditReviewAsync(
                    requestId, dto, callerUserId, cancellationToken);
                return Ok(detail);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpPost("attachments/{attachmentId:guid}/security-scan")]
        [Authorize(Roles = "ROLE_SECURITY_SCANNER_SERVICE")]
        public async Task<ActionResult<SubmissionAttachmentDto>> RecordAttachmentSecurityScan(
            Guid attachmentId,
            [FromBody] RecordSecurityScanResultRequest request,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var scannerIdentity = User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(ClaimTypes.Name)
                ?? User.FindFirstValue("scanner_identity")
                ?? string.Empty;

            var authType = User?.Identity?.AuthenticationType;
            var isScannerScheme = string.Equals(
                authType,
                UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme,
                StringComparison.Ordinal);

            var isScannerService = (User?.Identity?.IsAuthenticated ?? false)
                && isScannerScheme
                && (User?.IsInRole("ROLE_SECURITY_SCANNER_SERVICE") ?? false);

            try
            {
                var updated = await _submissionService.RecordAuthoritativeAttachmentScanAsync(
                    attachmentId, request, scannerIdentity, isScannerService, cancellationToken);
                return Ok(updated);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
            catch (EvidenceException ex)
            {
                return ex switch
                {
                    EvidenceNotFoundException => NotFound(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message }),
                    EvidenceAccessDeniedException => StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message }),
                    EvidenceConflictException => Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message }),
                    _ => BadRequest(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message })
                };
            }
        }

        [HttpPost("{requestId:guid}/attachments/{attachmentId:guid}/promote-evidence")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<EvidenceVersionDto>> PromoteAttachmentToEvidence(
            Guid requestId,
            Guid attachmentId,
            [FromBody] PromoteSubmissionAttachmentDto? dto,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var version = await _submissionService.PromoteAttachmentToEvidenceAsync(
                    requestId, attachmentId, dto ?? new PromoteSubmissionAttachmentDto(), callerUserId, cancellationToken);
                return Ok(version);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        [HttpGet("{requestId:guid}/attachments/{attachmentId:guid}/download")]
        public async Task<IActionResult> DownloadAttachment(
            Guid requestId,
            Guid attachmentId,
            CancellationToken cancellationToken)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();

            try
            {
                var result = await _submissionService.DownloadAttachmentAsync(
                    requestId, attachmentId, callerUserId, cancellationToken);
                return File(result.FileBytes, result.MimeType, result.FileName);
            }
            catch (SubmissionException ex)
            {
                return MapException(ex);
            }
        }

        private bool TryGetCallerUserId(out Guid callerUserId)
        {
            var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(raw, out callerUserId) && callerUserId != Guid.Empty;
        }

        private ActionResult MapException(SubmissionException ex) => ex switch
        {
            SubmissionNotFoundException => NotFound(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message }),
            SubmissionForbiddenException => StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message }),
            SubmissionConflictException => Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message }),
            _ => BadRequest(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message })
        };
    }
}
