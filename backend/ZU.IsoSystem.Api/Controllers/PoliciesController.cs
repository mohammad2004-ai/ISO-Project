using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/v1/policies")]
    public class PoliciesController : ControllerBase
    {
        private readonly IPolicyService _policyService;
        private readonly IResourceAuthorizationService _authz;

        public PoliciesController(IPolicyService policyService, IResourceAuthorizationService authz)
        {
            _policyService = policyService;
            _authz = authz;
        }

        private bool TryGetCallerUserId(out Guid callerUserId) => User.TryGetCallerUserId(out callerUserId);

        private ActionResult MapPolicyException(PolicyDomainException ex) =>
            StatusCode(ex.HttpStatusCode, new ErrorResponseDto
            {
                ErrorCode = ex.ErrorCode,
                Message = ex.Message
            });

        [HttpGet]
        public async Task<ActionResult<List<PolicyDto>>> GetPolicies(
            [FromQuery] string? unitCode,
            [FromQuery] string? status,
            [FromQuery] string? category,
            [FromQuery] string? search)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser || !caller.HasAnyOperationalRole)
            {
                return Forbid();
            }

            if (caller.IsQualityManager)
            {
                var allItems = await _policyService.GetPoliciesAsync(unitCode, status, category, search);
                return Ok(allItems);
            }

            var allowedCodes = await _authz.GetAllowedUnitCodesAsync(caller);
            if (allowedCodes.Count == 0)
            {
                return Forbid();
            }

            string? queryUnitCode = null;
            if (!string.IsNullOrWhiteSpace(unitCode))
            {
                var requestedCode = unitCode.Trim();
                if (!allowedCodes.Contains(requestedCode))
                {
                    return Forbid();
                }
                queryUnitCode = requestedCode;
            }
            else if (allowedCodes.Count == 1)
            {
                queryUnitCode = allowedCodes.First();
            }

            var items = await _policyService.GetPoliciesAsync(queryUnitCode, status, category, search);
            if (queryUnitCode == null)
            {
                items = items.Where(p => allowedCodes.Contains(p.UnitCode)).ToList();
            }

            return Ok(items);
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<PolicyDetailDto>> GetPolicyById(Guid id)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var authCheck = await _authz.AuthorizePolicyReadAsync(callerUserId, id);
            if (!authCheck.Caller.IsQualityManager && !authCheck.IsAllowed)
            {
                return Forbid();
            }
            if (!authCheck.PolicyExists)
            {
                return NotFound(new ErrorResponseDto
                {
                    ErrorCode = PolicyErrorCodes.NotFound,
                    Message = "السياسة المحددة غير موجودة."
                });
            }
            if (!authCheck.IsAllowed)
            {
                return Forbid();
            }

            var item = await _policyService.GetPolicyByIdAsync(id);
            if (item == null)
            {
                return NotFound(new ErrorResponseDto
                {
                    ErrorCode = PolicyErrorCodes.NotFound,
                    Message = "السياسة المحددة غير موجودة."
                });
            }
            return Ok(item);
        }

        [HttpGet("{id:guid}/versions")]
        public async Task<ActionResult<List<PolicyVersionDto>>> GetPolicyVersions(Guid id)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var authCheck = await _authz.AuthorizePolicyReadAsync(callerUserId, id);
            if (!authCheck.Caller.IsQualityManager && !authCheck.IsAllowed)
            {
                return Forbid();
            }
            if (!authCheck.PolicyExists)
            {
                return NotFound(new ErrorResponseDto
                {
                    ErrorCode = PolicyErrorCodes.NotFound,
                    Message = "السياسة المحددة غير موجودة."
                });
            }
            if (!authCheck.IsAllowed)
            {
                return Forbid();
            }

            try
            {
                var versions = await _policyService.GetPolicyVersionsAsync(id);
                return Ok(versions);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpPost]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<ActionResult<PolicyDetailDto>> CreatePolicy([FromBody] SavePolicyRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var created = await _policyService.CreatePolicyAsync(request, callerUserId);
                return CreatedAtAction(nameof(GetPolicyById), new { id = created.Id }, created);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpPut("{id:guid}")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<ActionResult<PolicyDetailDto>> UpdatePolicy(Guid id, [FromBody] SavePolicyRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var updated = await _policyService.UpdatePolicyAsync(id, request, callerUserId);
                if (updated == null)
                {
                    return NotFound(new ErrorResponseDto { ErrorCode = PolicyErrorCodes.NotFound, Message = "السياسة المحددة غير موجودة." });
                }
                return Ok(updated);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpPost("{id:guid}/versions")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<ActionResult<PolicyVersionDto>> CreatePolicyVersion(Guid id, [FromBody] CreatePolicyVersionRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var version = await _policyService.CreatePolicyVersionAsync(id, request, callerUserId);
                return Ok(version);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpPost("{id:guid}/upload")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<PolicyVersionDto>> UploadPolicyDocument(
            Guid id,
            IFormFile file,
            [FromForm] Guid? targetVersionId = null,
            [FromForm] string? changeNotes = null)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var version = await _policyService.UploadPolicyDocumentAsync(id, targetVersionId, file, changeNotes, callerUserId);
                return Ok(version);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpGet("{id:guid}/versions/{versionId:guid}/download")]
        public async Task<IActionResult> DownloadPolicyVersionDocument(Guid id, Guid versionId)
        {
            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var authCheck = await _authz.AuthorizePolicyReadAsync(callerUserId, id);
            if (!authCheck.Caller.IsQualityManager && !authCheck.IsAllowed)
            {
                return Forbid();
            }
            if (!authCheck.PolicyExists)
            {
                return NotFound(new ErrorResponseDto
                {
                    ErrorCode = PolicyErrorCodes.NotFound,
                    Message = "السياسة المحددة غير موجودة."
                });
            }
            if (!authCheck.IsAllowed)
            {
                return Forbid();
            }

            try
            {
                var (stream, mimeType, fileName, sha256) = await _policyService.DownloadPolicyVersionDocumentAsync(id, versionId);
                if (!string.IsNullOrWhiteSpace(sha256))
                {
                    Response.Headers.Append("X-Content-SHA256", sha256);
                }
                return File(stream, mimeType, fileName);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpPost("{id:guid}/links/requirements")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<ActionResult<PolicyDetailDto>> LinkRequirements(Guid id, [FromBody] LinkPolicyRequirementsRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var updated = await _policyService.LinkPolicyRequirementsAsync(id, request, callerUserId);
                return Ok(updated);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpPost("{id:guid}/links/audits")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<ActionResult<PolicyDetailDto>> LinkAudit(Guid id, [FromBody] LinkPolicyAuditRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var updated = await _policyService.LinkPolicyAuditAsync(id, request, callerUserId);
                return Ok(updated);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpPost("{id:guid}/archive")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public async Task<ActionResult<PolicyDetailDto>> ArchivePolicy(Guid id, [FromBody] ArchivePolicyRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var archived = await _policyService.ArchivePolicyAsync(id, request, callerUserId);
                if (archived == null)
                {
                    return NotFound(new ErrorResponseDto { ErrorCode = PolicyErrorCodes.NotFound, Message = "السياسة المحددة غير موجودة." });
                }
                return Ok(archived);
            }
            catch (PolicyDomainException ex)
            {
                return MapPolicyException(ex);
            }
        }

        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        public IActionResult DeletePolicy(Guid id)
        {
            return Conflict(new ErrorResponseDto
            {
                ErrorCode = PolicyErrorCodes.DestructiveDeleteForbidden,
                Message = "الحذف الإتلافي لوثائق السياسات وسجل إصداراتها محظور؛ يرجى استخدام إجراء الأرشفة (/archive) للحفاظ على السجل التاريخي."
            });
        }
    }
}
