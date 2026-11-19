using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/v1/standards")]
    public class StandardsController : ControllerBase
    {
        private readonly IsoDbContext _db;
        private readonly IAuditService _auditService;

        public StandardsController(IsoDbContext db, IAuditService? auditService = null)
        {
            _db = db;
            _auditService = auditService ?? new AuditService(db);
        }

        [HttpGet]
        public async Task<ActionResult<List<IsoStandardDto>>> GetStandards()
        {
            var standards = await _db.IsoStandards
                .Where(s => s.IsActive)
                .OrderBy(s => s.Code)
                .Select(s => new IsoStandardDto
                {
                    Id = s.Id,
                    Code = s.Code,
                    TitleAr = s.TitleAr,
                    TitleEn = s.TitleEn,
                    VersionYear = s.VersionYear,
                    ClausesCount = s.Clauses.Count,
                    RequirementsCount = s.Clauses.SelectMany(c => c.Requirements).Count()
                })
                .ToListAsync();

            return Ok(standards);
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<IsoStandardDto>> GetStandardById(Guid id)
        {
            var s = await _db.IsoStandards
                .Include(x => x.Clauses)
                    .ThenInclude(c => c.Requirements)
                .FirstOrDefaultAsync(x => x.Id == id && x.IsActive);

            if (s == null)
            {
                return NotFound(new { message = "المعيار المرجعي غير موجود" });
            }

            return Ok(new IsoStandardDto
            {
                Id = s.Id,
                Code = s.Code,
                TitleAr = s.TitleAr,
                TitleEn = s.TitleEn,
                VersionYear = s.VersionYear,
                ClausesCount = s.Clauses.Count,
                RequirementsCount = s.Clauses.SelectMany(c => c.Requirements).Count()
            });
        }

        [HttpGet("{id:guid}/catalog")]
        public async Task<ActionResult<IsoStandardCatalogDto>> GetStandardCatalog(Guid id)
        {
            var catalog = await _auditService.GetStandardCatalogAsync(id);
            if (catalog == null)
            {
                return NotFound(new ErrorResponseDto
                {
                    ErrorCode = AuditTransitionErrorCodes.CatalogEmptyOrMissing,
                    Message = "المعيار المرجعي غير موجود."
                });
            }

            return Ok(catalog);
        }

        [Authorize(Roles = "ROLE_QUALITY_MANAGER")]
        [HttpPost("{id:guid}/ratify")]
        public async Task<ActionResult<CatalogRatificationDto>> RatifyStandardCatalog(
            Guid id,
            [FromBody] RatifyStandardCatalogRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var callerUserId))
            {
                return Unauthorized();
            }

            try
            {
                var ratification = await _auditService.RatifyStandardCatalogAsync(id, request, callerUserId);
                return Ok(ratification);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                return StatusCode(403, new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.CatalogEmptyOrMissing, Message = ex.Message });
            }
            catch (TransitionValidationException ex)
            {
                return BadRequest(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (TransitionDisabledException ex)
            {
                return Conflict(new ErrorResponseDto { ErrorCode = ex.ErrorCode, Message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ErrorResponseDto { ErrorCode = AuditTransitionErrorCodes.CatalogNotRatified, Message = ex.Message });
            }
        }
    }
}
