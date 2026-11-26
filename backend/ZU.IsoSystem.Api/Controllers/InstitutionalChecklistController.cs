using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize]
    public class InstitutionalChecklistController : ControllerBase
    {
        private readonly IInstitutionalChecklistService _service;
        private readonly IResourceAuthorizationService _authz;
        private readonly IV2CatalogueImportService? _v2Importer;
        private readonly ILegacyAuditChecklistBackfillService? _backfillService;

        public InstitutionalChecklistController(
            IInstitutionalChecklistService service,
            IResourceAuthorizationService authz,
            IV2CatalogueImportService? v2Importer = null,
            ILegacyAuditChecklistBackfillService? backfillService = null)
        {
            _service = service;
            _authz = authz;
            _v2Importer = v2Importer;
            _backfillService = backfillService;
        }

        private async Task<ActionResult?> AuthorizeAuditReadAsync(Guid auditId)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var authCheck = await _authz.AuthorizeAuditReadAsync(callerUserId, auditId);
            if (!authCheck.Caller.IsQualityManager && !authCheck.IsAllowed)
            {
                return Forbid();
            }
            if (!authCheck.AuditExists)
            {
                return NotFound(new ErrorResponseDto
                {
                    ErrorCode = AuditTransitionErrorCodes.AuditNotFound,
                    Message = "عملية التدقيق غير موجودة."
                });
            }
            return authCheck.IsAllowed ? null : Forbid();
        }

        [HttpGet("api/v1/checklist/catalog")]
        public async Task<ActionResult<InstitutionalChecklistCatalogDto>> GetCatalog([FromQuery] string? unitCode = null)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser || !caller.IsQualityManager)
            {
                return Forbid();
            }

            try
            {
                return Ok(await _service.GetActiveCatalogAsync(unitCode));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpGet("api/v1/checklist/health-center-guide")]
        public async Task<ActionResult<InstitutionalChecklistCatalogDto>> GetHealthCenterRequirementsGuide()
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var authCheck = await _authz.AuthorizeHealthCenterSubmissionAsync(
                callerUserId,
                allowQualityManager: true,
                allowHealthCenterRep: true);

            if (!authCheck.IsAllowed)
            {
                return Forbid();
            }

            try
            {
                return Ok(await _service.GetActiveCatalogAsync(QualityManagerAuthorizationGuard.V1PilotUnitCode));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpGet("api/v1/checklist/entity-profiles")]
        public async Task<ActionResult<IReadOnlyList<V2EntityProfileDescriptor>>> GetV2EntityProfiles()
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser)
            {
                return Forbid();
            }

            return Ok(V2EntityExperienceRegistry.All);
        }

        [HttpGet("api/v1/checklist/entities/{unitCode}/guide")]
        public async Task<ActionResult<InstitutionalChecklistCatalogDto>> GetEntityRequirementsGuide(string unitCode)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var normalizedUnitCode = unitCode.Trim().ToUpperInvariant();
            var profileCode = ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(normalizedUnitCode);
            if (profileCode == null)
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "UNSUPPORTED_ENTITY_CODE",
                    Message = $"Entity code '{unitCode}' is not an approved V2 organizational profile."
                });
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser)
            {
                return Forbid();
            }

            if (!caller.IsQualityManager)
            {
                var allowedUnitCodes = await _authz.GetAllowedUnitCodesAsync(caller);
                var hasDirectUnitAccess = allowedUnitCodes.Contains(normalizedUnitCode);
                var hasCollegeProfileAccess = string.Equals(normalizedUnitCode, "COLLEGES", StringComparison.OrdinalIgnoreCase) &&
                    allowedUnitCodes.Any(c => ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(c) == "COLLEGES");
                if (!hasDirectUnitAccess && !hasCollegeProfileAccess)
                {
                    return Forbid();
                }
            }

            try
            {
                return Ok(await _service.GetActiveCatalogAsync(profileCode));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/checklist/v2-import/dry-run")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<V2CatalogueImportDryRunReport>> RunV2CatalogueImportDryRun()
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsQualityManager) return Forbid();
            if (_v2Importer == null) return StatusCode(501, new ErrorResponseDto { ErrorCode = "V2_IMPORTER_UNAVAILABLE", Message = "V2 catalogue import service is not configured." });

            try
            {
                return Ok(await _v2Importer.RunDryRunAsync());
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/checklist/v2-import/execute")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<V2CatalogueImportExecutionResult>> ExecuteV2CatalogueImport([FromBody] V2CatalogueImportApprovalRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            if (_v2Importer == null) return StatusCode(501, new ErrorResponseDto { ErrorCode = "V2_IMPORTER_UNAVAILABLE", Message = "V2 catalogue import service is not configured." });

            try
            {
                var boundRequest = new V2CatalogueImportApprovalRequest
                {
                    ExplicitlyApproved = request.ExplicitlyApproved,
                    ExpectedDryRunFingerprint = request.ExpectedDryRunFingerprint,
                    ApprovingUserId = callerUserId,
                    ApprovalJustification = request.ApprovalJustification,
                    SourceJsonPath = request.SourceJsonPath
                };
                return Ok(await _v2Importer.ExecuteApprovedImportAndActivationAsync(boundRequest));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/checklist/backfill/dry-run")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditChecklistBackfillDryRunReport>> RunLegacyBackfillDryRun()
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsQualityManager) return Forbid();
            if (_backfillService == null) return StatusCode(501, new ErrorResponseDto { ErrorCode = "BACKFILL_UNAVAILABLE", Message = "Legacy backfill service is not configured." });

            try
            {
                return Ok(await _backfillService.RunDryRunAsync());
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/checklist/backfill/execute")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditChecklistBackfillExecutionResult>> ExecuteLegacyBackfill([FromBody] AuditChecklistBackfillApprovalRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            if (_backfillService == null) return StatusCode(501, new ErrorResponseDto { ErrorCode = "BACKFILL_UNAVAILABLE", Message = "Legacy backfill service is not configured." });

            try
            {
                var boundRequest = new AuditChecklistBackfillApprovalRequest
                {
                    ExplicitlyApproved = request.ExplicitlyApproved,
                    ExpectedDryRunFingerprint = request.ExpectedDryRunFingerprint,
                    ApprovingUserId = callerUserId,
                    ApprovalJustification = request.ApprovalJustification
                };
                return Ok(await _backfillService.ExecuteApprovedBackfillAsync(boundRequest));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpGet("api/v1/audits/{auditId:guid}/checklist")]
        public async Task<ActionResult<AuditChecklistWorkspaceDto>> GetAuditChecklist(Guid auditId)
        {
            var authError = await AuthorizeAuditReadAsync(auditId);
            if (authError != null) return authError;

            try
            {
                return Ok(await _service.GetAuditChecklistWorkspaceAsync(auditId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPut("api/v1/audits/{auditId:guid}/checklist/questions/{questionId:guid}/assessment")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditChecklistQuestionStateDto>> UpdateQuestionAssessment(
            Guid auditId,
            Guid questionId,
            [FromBody] UpdateChecklistQuestionAssessmentRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.UpdateQuestionAssessmentAsync(auditId, questionId, request, callerUserId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPut("api/v1/audits/{auditId:guid}/checklist/evidence-items/{requiredEvidenceItemId:guid}/observation")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditChecklistRequiredEvidenceSlotDto>> UpdateEvidenceSlotObservation(
            Guid auditId,
            Guid requiredEvidenceItemId,
            [FromBody] UpdateChecklistEvidenceObservationRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.UpdateEvidenceSlotObservationAsync(auditId, requiredEvidenceItemId, request, callerUserId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/audits/{auditId:guid}/checklist/evidence-items/{requiredEvidenceItemId:guid}/link-evidence")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditChecklistRequiredEvidenceSlotDto>> LinkEvidenceToSlot(
            Guid auditId,
            Guid requiredEvidenceItemId,
            [FromBody] LinkChecklistEvidenceRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.LinkEvidenceToSlotAsync(auditId, requiredEvidenceItemId, request, callerUserId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpDelete("api/v1/audits/{auditId:guid}/checklist/evidence-links/{linkId:guid}")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<IActionResult> DeactivateEvidenceLink(Guid auditId, Guid linkId)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                await _service.DeactivateEvidenceLinkAsync(auditId, linkId, callerUserId);
                return NoContent();
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/audits/{auditId:guid}/checklist/questions/{questionId:guid}/findings")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditChecklistLinkedFindingDto>> CreateFindingForQuestion(
            Guid auditId,
            Guid questionId,
            [FromBody] CreateChecklistQuestionFindingRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                var created = await _service.CreateFindingForQuestionAsync(auditId, questionId, request, callerUserId);
                return StatusCode(201, created);
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/audits/{auditId:guid}/checklist/questions/{questionId:guid}/link-finding")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditChecklistLinkedFindingDto>> LinkExistingFinding(
            Guid auditId,
            Guid questionId,
            [FromBody] LinkExistingFindingToChecklistQuestionRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.LinkExistingFindingToQuestionAsync(auditId, questionId, request, callerUserId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPut("api/v1/audits/{auditId:guid}/checklist/authorization")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<AuditAuthorizationGateDto>> UpdateAuthorizationGate(
            Guid auditId,
            [FromBody] UpdateAuditAuthorizationGateRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                return Ok(await _service.UpdateAuthorizationGateAsync(auditId, request, callerUserId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpGet("api/v1/audits/{auditId:guid}/checklist/authorization/history")]
        public async Task<ActionResult<List<AuditAuthorizationGateEventDto>>> GetAuthorizationGateHistory(Guid auditId)
        {
            var authError = await AuthorizeAuditReadAsync(auditId);
            if (authError != null) return authError;

            try
            {
                return Ok(await _service.GetAuthorizationGateHistoryAsync(auditId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpGet("api/v1/audits/{auditId:guid}/report/recommendations")]
        public async Task<ActionResult<List<ReportRecommendationItemDto>>> GetRecommendations(Guid auditId)
        {
            var authError = await AuthorizeAuditReadAsync(auditId);
            if (authError != null) return authError;

            try
            {
                return Ok(await _service.GetReportRecommendationsAsync(auditId));
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpPost("api/v1/audits/{auditId:guid}/report/recommendations")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<ActionResult<ReportRecommendationItemDto>> AddRecommendation(
            Guid auditId,
            [FromBody] CreateOfficialReportRecommendationRequest request)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                var created = await _service.AddReportRecommendationAsync(auditId, request, callerUserId);
                return StatusCode(201, created);
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        [HttpDelete("api/v1/audits/{auditId:guid}/report/recommendations/{recommendationId:guid}")]
        [Authorize(Roles = QualityManagerAuthorizationGuard.QualityManagerRole)]
        public async Task<IActionResult> DeactivateRecommendation(Guid auditId, Guid recommendationId)
        {
            if (!TryGetCallerUserId(out var callerUserId)) return Unauthorized();
            try
            {
                await _service.DeactivateReportRecommendationAsync(auditId, recommendationId, callerUserId);
                return NoContent();
            }
            catch (Exception ex) { return HandleMutationException(ex); }
        }

        private ActionResult HandleMutationException(Exception ex)
        {
            return ex switch
            {
                AuditNotFoundException notFound => NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.AuditNotFound, Message = notFound.Message }),
                KeyNotFoundException keyNotFound => NotFound(new ErrorResponseDto { ErrorCode = "CHECKLIST_ITEM_NOT_FOUND", Message = keyNotFound.Message }),
                QualityManagerAuthorizationException authEx => StatusCode(403, new ErrorResponseDto { ErrorCode = authEx.ErrorCode, Message = authEx.Message }),
                AuditScopeException scopeEx => StatusCode(403, new ErrorResponseDto { ErrorCode = scopeEx.ErrorCode, Message = scopeEx.Message }),
                ArgumentException argEx => BadRequest(new ErrorResponseDto { ErrorCode = "CHECKLIST_VALIDATION_ERROR", Message = argEx.Message }),
                TransitionValidationException trEx => Conflict(new ErrorResponseDto { ErrorCode = trEx.ErrorCode, Message = trEx.Message }),
                JsonStorageConstraintException jsEx when jsEx.SqlState is "23505" or "23503" or "23514" =>
                    Conflict(new ErrorResponseDto
                    {
                        ErrorCode = string.IsNullOrWhiteSpace(jsEx.ErrorCode) ? "STORAGE_INTEGRITY_CONFLICT" : jsEx.ErrorCode,
                        Message = "تعذر إتمام العملية بسبب تعارض في قيود تكامل البيانات."
                    }),
                JsonStorageConstraintException =>
                    StatusCode(500, new ErrorResponseDto
                    {
                        ErrorCode = "STORAGE_CONSTRAINT_ERROR",
                        Message = "حدث خطأ داخلي في طبقة تخزين البيانات."
                    }),
                InvalidOperationException invEx when invEx.Message.Contains("قائمة تدقيق") || invEx.Message.Contains("checklist", StringComparison.OrdinalIgnoreCase) =>
                    Conflict(new ErrorResponseDto
                    {
                        ErrorCode = "NO_CATALOGUE_APPLICABLE",
                        Message = "لا توجد قائمة تدقيق مؤسسية معتمدة ونشطة متاحة لهذه العملية."
                    }),
                _ => throw ex
            };
        }

        private bool TryGetCallerUserId(out Guid userId)
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(claim, out userId);
        }
    }
}

