using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/v1/evidence")]
    public class EvidenceController : ControllerBase
    {
        private readonly IEvidenceService _evidenceService;
        private readonly ILogger<EvidenceController> _logger;
        private readonly UniversityScannerHttpIntegrationSettings _scannerIntegration;
        private readonly IAuthenticationSchemeProvider? _authenticationSchemeProvider;

        public EvidenceController(
            IEvidenceService evidenceService,
            ILogger<EvidenceController> logger,
            IOptions<UniversityScannerHttpIntegrationSettings>? scannerIntegration = null,
            IHostEnvironment? hostEnvironment = null,
            IAuthenticationSchemeProvider? authenticationSchemeProvider = null)
        {
            _evidenceService = evidenceService;
            _logger = logger;
            _scannerIntegration = scannerIntegration?.Value ?? new UniversityScannerHttpIntegrationSettings();
            _authenticationSchemeProvider = authenticationSchemeProvider;
        }

        private (Guid UserId, bool IsQualityManager, bool IsLeadAuditor, bool IsQualityOfficer) GetCallerInfo()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var userId))
            {
                throw new UnauthorizedAccessException("Missing or invalid user identity.");
            }

            var isQualityManager = User.IsInRole("ROLE_QUALITY_MANAGER");
            var isLeadAuditor = User.IsInRole("ROLE_LEAD_AUDITOR");
            var isQualityOfficer = User.IsInRole("ROLE_QUALITY_OFFICER");

            return (userId, isQualityManager, isLeadAuditor, isQualityOfficer);
        }

        [HttpPost("documents")]
        public async Task<ActionResult<EvidenceDocumentDto>> CreateDocument([FromBody] CreateEvidenceDocumentRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ForbiddenRole,
                        Message = "فقط مدير الجودة يملك صلاحية تعريف وثائق الأدلة في الإصدار الأول."
                    });
                }

                var result = await _evidenceService.CreateDocumentAsync(request, caller.UserId, caller.IsQualityManager);
                return CreatedAtAction(nameof(GetDocumentById), new { id = result.Id }, result);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpGet("documents")]
        public async Task<ActionResult<List<EvidenceDocumentDto>>> GetDocuments([FromQuery] Guid? unitId)
        {
            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer)
                {
                    return Forbid();
                }

                var documents = await _evidenceService.GetDocumentsAsync(unitId, caller.UserId, caller.IsQualityManager, caller.IsLeadAuditor, caller.IsQualityOfficer);
                return Ok(documents);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpGet("documents/{id:guid}")]
        public async Task<ActionResult<EvidenceDocumentDto>> GetDocumentById(Guid id)
        {
            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer)
                {
                    return Forbid();
                }

                var doc = await _evidenceService.GetDocumentByIdAsync(id, caller.UserId, caller.IsQualityManager, caller.IsLeadAuditor, caller.IsQualityOfficer);
                if (doc == null)
                {
                    return NotFound(new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.DocumentNotFound,
                        Message = "وثيقة الدليل غير موجودة."
                    });
                }

                return Ok(doc);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpPost("upload")]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<EvidenceVersionDto>> UploadVersion([FromForm] UploadEvidenceVersionRequest request, IFormFile file)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = EvidenceErrorCodes.FileEmpty,
                    Message = "الملف المرفق فارغ أو غير موجود."
                });
            }

            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ForbiddenRole,
                        Message = "فقط مدير الجودة يملك صلاحية رفع الأدلة في الإصدار الأول."
                    });
                }

                var result = await _evidenceService.UploadVersionAsync(request, file, caller.UserId, caller.IsQualityManager, caller.IsQualityOfficer);
                return Ok(result);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpGet("audits/{auditId:guid}")]
        public async Task<ActionResult<AuditEvidenceSummaryDto>> GetAuditEvidence(Guid auditId)
        {
            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer)
                {
                    return Forbid();
                }

                var summary = await _evidenceService.GetAuditEvidenceAsync(auditId, caller.UserId, caller.IsQualityManager, caller.IsLeadAuditor, caller.IsQualityOfficer);
                return Ok(summary);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpGet("audits/{auditId:guid}/versions")]
        public async Task<ActionResult<List<EvidenceVersionDto>>> GetAuditVersions(Guid auditId)
        {
            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer)
                {
                    return Forbid();
                }

                var versions = await _evidenceService.GetAuditVersionsAsync(auditId, caller.UserId, caller.IsQualityManager, caller.IsLeadAuditor, caller.IsQualityOfficer);
                return Ok(versions);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpGet("documents/{documentId:guid}/versions")]
        public async Task<ActionResult<List<EvidenceVersionDto>>> GetDocumentVersions(Guid documentId)
        {
            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer)
                {
                    return Forbid();
                }

                var versions = await _evidenceService.GetDocumentVersionsAsync(documentId, caller.UserId, caller.IsQualityManager, caller.IsLeadAuditor, caller.IsQualityOfficer);
                return Ok(versions);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpGet("versions/{versionId:guid}/download")]
        public async Task<IActionResult> DownloadVersion(Guid versionId)
        {
            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager && !caller.IsLeadAuditor && !caller.IsQualityOfficer)
                {
                    return Forbid();
                }

                var (fileStream, mimeType, originalFileName) = await _evidenceService.DownloadVersionAsync(
                    versionId, caller.UserId, caller.IsQualityManager, caller.IsLeadAuditor, caller.IsQualityOfficer);

                Response.Headers.Append("X-Content-Type-Options", "nosniff");
                return File(fileStream, mimeType, originalFileName);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpPost("mappings")]
        public async Task<ActionResult<EvidenceRequirementMappingDto>> MapRequirement([FromBody] CreateEvidenceRequirementMappingRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ForbiddenRole,
                        Message = "فقط مدير الجودة يملك صلاحية ربط الأدلة بالمتطلبات في الإصدار الأول."
                    });
                }

                var mapping = await _evidenceService.MapRequirementAsync(request, caller.UserId, caller.IsQualityManager, caller.IsQualityOfficer);
                return Ok(mapping);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpPut("mappings/{mappingId:guid}/evaluation")]
        public async Task<ActionResult<EvidenceRequirementMappingDto>> EvaluateSufficiency(
            Guid mappingId,
            [FromBody] EvaluateEvidenceSufficiencyRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var caller = GetCallerInfo();
                // Mandatory Governance Rule: Quality Manager performs technical evidence sufficiency evaluation in V1
                if (!caller.IsQualityManager)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ForbiddenRole,
                        Message = "فقط مدير الجودة يملك صلاحية تقييم كفاية الأدلة في الإصدار الأول."
                    });
                }

                var updatedMapping = await _evidenceService.EvaluateSufficiencyAsync(
                    mappingId, request, caller.UserId, caller.IsQualityManager);

                return Ok(updatedMapping);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpPost("versions/supersede")]
        public async Task<ActionResult<EvidenceVersionDto>> SupersedeVersion([FromBody] SupersedeEvidenceVersionRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ForbiddenRole,
                        Message = "فقط مدير الجودة يملك صلاحية استبدال نسخ الأدلة في الإصدار الأول."
                    });
                }

                var result = await _evidenceService.SupersedeVersionAsync(
                    request, caller.UserId, caller.IsQualityManager, caller.IsQualityOfficer);
                return Ok(result);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        [HttpPost("versions/revoke")]
        public async Task<ActionResult<EvidenceVersionDto>> RevokeVersion([FromBody] RevokeEvidenceVersionRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var caller = GetCallerInfo();
                if (!caller.IsQualityManager)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ForbiddenRole,
                        Message = "إلغاء نسخ الأدلة (Revocation) مقصور على مدير الجودة حصراً."
                    });
                }

                var result = await _evidenceService.RevokeVersionAsync(
                    request, caller.UserId, caller.IsQualityManager);
                return Ok(result);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        // The endpoint performs its own mandatory dedicated-scheme authentication.
        // AllowAnonymous only bypasses the application's default human-auth scheme;
        // it does NOT make this endpoint anonymous because the action fails closed below.
        [AllowAnonymous]
        [HttpPost("versions/{versionId:guid}/security-scan")]
        public async Task<ActionResult<EvidenceVersionDto>> RecordSecurityScanResult(
            Guid versionId,
            [FromBody] RecordSecurityScanResultRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                // This endpoint MUST authenticate through UniversityScannerAuth only.
                // Never fall back to the application's default/human principal, including
                // in Development or when optional integration settings are missing.
                if (_authenticationSchemeProvider == null)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ScannerAuthorizationRequired,
                        Message = "مصادقة خدمة الماسح الأمني مرفوضة: مزود مخططات المصادقة غير متوفر."
                    });
                }

                var requiredScheme = UniversityScannerHttpIntegrationSettings.RequiredUniversityAuthenticationScheme;
                var dedicatedScheme = await _authenticationSchemeProvider.GetSchemeAsync(requiredScheme);
                if (dedicatedScheme == null)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ScannerAuthorizationRequired,
                        Message = $"مخطط المصادقة المخصص ({requiredScheme}) غير مسجل. حالة العقد: '{_scannerIntegration.ContractStatus}'."
                    });
                }

                var dedicatedAuthResult = await HttpContext.AuthenticateAsync(requiredScheme);
                if (!dedicatedAuthResult.Succeeded || dedicatedAuthResult.Principal == null)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ScannerAuthorizationRequired,
                        Message = "فشلت مصادقة الطلب عبر مخطط خدمة الماسح الأمني المخصص. لا يُقبل رمز مستخدم التطبيق الاعتيادي."
                    });
                }

                var effectivePrincipal = dedicatedAuthResult.Principal;

                var isAuthorizedScannerService = effectivePrincipal.IsInRole("ROLE_SECURITY_SCANNER_SERVICE");
                if (!isAuthorizedScannerService)
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ScannerAuthorizationRequired,
                        Message = "تسجيل نتائج الفحص الأمني مقصور حصراً على خدمة الماسح الأمني المعتمدة للجامعة (ROLE_SECURITY_SCANNER_SERVICE) ولا يُسمح لمدير الجودة بتجاوز الفحص."
                    });
                }

                // Human employee tokens issued by AuthService carry employee_number and must never
                // invoke the machine scanner endpoint even if misconfigured.
                if (!string.IsNullOrWhiteSpace(effectivePrincipal.FindFirstValue("employee_number")))
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ScannerAuthorizationRequired,
                        Message = "مرفوض: رموز المستخدمين البشريين (employee_number) غير مخولة لاستدعاء نقطة الماسح الأمني."
                    });
                }

                // Require machine/client service-principal claim (client_id / azp); do not fall back to human Name / NameIdentifier.
                var scannerIdentity =
                    effectivePrincipal.FindFirstValue("client_id")
                    ?? effectivePrincipal.FindFirstValue("azp");

                if (string.IsNullOrWhiteSpace(scannerIdentity))
                {
                    return StatusCode(403, new ErrorResponseDto
                    {
                        ErrorCode = EvidenceErrorCodes.ScannerAuthorizationRequired,
                        Message = "هوية خدمة الماسح الأمني الآلية مفقودة في رمز الوصول (client_id / azp)."
                    });
                }

                var result = await _evidenceService.RecordAuthoritativeSecurityScanResultAsync(
                    versionId,
                    request,
                    scannerIdentity.Trim(),
                    isAuthorizedScannerService: true);

                return Ok(result);
            }
            catch (EvidenceException ex)
            {
                return MapExceptionToActionResult(ex);
            }
        }

        private ActionResult MapExceptionToActionResult(EvidenceException ex)
        {
            var errorDto = new ErrorResponseDto
            {
                ErrorCode = ex.ErrorCode,
                Message = ex.Message
            };

            return ex switch
            {
                EvidenceNotFoundException => NotFound(errorDto),
                EvidenceAccessDeniedException => StatusCode(403, errorDto),
                EvidenceConflictException => Conflict(errorDto),
                EvidenceValidationException => UnprocessableEntity(errorDto),
                _ => BadRequest(errorDto)
            };
        }
    }
}

