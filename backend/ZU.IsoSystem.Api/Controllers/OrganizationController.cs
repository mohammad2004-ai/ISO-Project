using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/v1/organization")]
    public class OrganizationController : ControllerBase
    {
        private readonly IsoDbContext _db;
        private readonly IResourceAuthorizationService _authz;

        public OrganizationController(IsoDbContext db, IResourceAuthorizationService authz)
        {
            _db = db;
            _authz = authz;
        }

        [HttpGet("units")]
        public async Task<ActionResult<List<OrganizationalUnitDto>>> GetUnits()
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser || !caller.HasAnyOperationalRole)
            {
                return Forbid();
            }

            var query = _db.OrganizationalUnits.Where(u => u.IsActive);
            if (!caller.IsQualityManager)
            {
                var allowedUnitIds = await _authz.GetAllowedUnitIdsAsync(caller);
                query = query.Where(u => allowedUnitIds.Contains(u.Id));
            }

            var activeOfficerNames = await LoadActiveOfficerNamesByUnitAsync();

            var units = await query
                .OrderBy(u => u.UnitType)
                .ThenBy(u => u.NameAr)
                .Select(u => new OrganizationalUnitDto
                {
                    Id = u.Id,
                    Code = u.Code,
                    NameAr = u.NameAr,
                    NameEn = u.NameEn,
                    UnitType = u.UnitType,
                    ParentUnitId = u.ParentUnitId,
                    ActiveQualityOfficerNameAr = activeOfficerNames.GetValueOrDefault(u.Id)
                })
                .ToListAsync();

            return Ok(units);
        }

        [HttpGet("units/{id:guid}")]
        public async Task<ActionResult<OrganizationalUnitDto>> GetUnitById(Guid id)
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser || !caller.HasAnyOperationalRole)
            {
                return Forbid();
            }

            if (!caller.IsQualityManager)
            {
                var allowedUnitIds = await _authz.GetAllowedUnitIdsAsync(caller);
                if (!allowedUnitIds.Contains(id))
                {
                    return Forbid();
                }
            }

            var u = await _db.OrganizationalUnits.FindAsync(id);
            if (u == null) return NotFound(new { message = "الوحدة التنظيمية غير موجودة" });

            var activeOfficerNames = await LoadActiveOfficerNamesByUnitAsync();
            var qoName = activeOfficerNames.GetValueOrDefault(u.Id);

            return Ok(new OrganizationalUnitDto
            {
                Id = u.Id,
                Code = u.Code,
                NameAr = u.NameAr,
                NameEn = u.NameEn,
                UnitType = u.UnitType,
                ParentUnitId = u.ParentUnitId,
                ActiveQualityOfficerNameAr = qoName
            });
        }

        [HttpGet("units/{id:guid}/sub-units")]
        public async Task<ActionResult<List<OrganizationalUnitDto>>> GetSubUnits(Guid id)
        {
            if (!User.TryGetCallerUserId(out var callerUserId))
            {
                return Unauthorized();
            }

            var caller = await _authz.GetCallerContextAsync(callerUserId);
            if (!caller.IsActiveUser || !caller.HasAnyOperationalRole)
            {
                return Forbid();
            }

            IReadOnlySet<Guid>? allowedUnitIds = null;
            if (!caller.IsQualityManager)
            {
                allowedUnitIds = await _authz.GetAllowedUnitIdsAsync(caller);
                if (!allowedUnitIds.Contains(id))
                {
                    return Forbid();
                }
            }

            var parentExists = await _db.OrganizationalUnits.AnyAsync(u => u.Id == id);
            if (!parentExists)
            {
                return NotFound(new { message = "الوحدة التنظيمية المحددة غير موجودة" });
            }

            var subQuery = _db.OrganizationalUnits.Where(u => u.ParentUnitId == id && u.IsActive);
            if (allowedUnitIds != null)
            {
                subQuery = subQuery.Where(u => allowedUnitIds.Contains(u.Id));
            }

            var activeOfficerNames = await LoadActiveOfficerNamesByUnitAsync();

            var subUnits = await subQuery
                .OrderBy(u => u.UnitType)
                .ThenBy(u => u.NameAr)
                .Select(u => new OrganizationalUnitDto
                {
                    Id = u.Id,
                    Code = u.Code,
                    NameAr = u.NameAr,
                    NameEn = u.NameEn,
                    UnitType = u.UnitType,
                    ParentUnitId = u.ParentUnitId,
                    ActiveQualityOfficerNameAr = activeOfficerNames.GetValueOrDefault(u.Id)
                })
                .ToListAsync();

            return Ok(subUnits);
        }

        private async Task<Dictionary<Guid, string>> LoadActiveOfficerNamesByUnitAsync()
        {
            var activeAppts = await _db.QualityOfficerAppointments
                .Include(q => q.NewOfficerUser)
                .AsNoTracking()
                .Where(q => q.AppointmentStatus == "Active" && q.EffectiveToUtc == null)
                .OrderByDescending(q => q.EffectiveFromUtc)
                .ToListAsync();

            var qoRoles = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId.HasValue)
                .Select(r => new { r.UserId, UnitId = r.OrganizationalUnitId!.Value, r.RevokedAtUtc })
                .ToListAsync();

            var result = new Dictionary<Guid, string>();
            foreach (var q in activeAppts)
            {
                if (result.ContainsKey(q.OrganizationalUnitId))
                {
                    continue;
                }

                if (q.NewOfficerUser == null || !q.NewOfficerUser.IsActive)
                {
                    continue;
                }

                var hasRolesForPair = qoRoles.Any(r => r.UserId == q.NewOfficerUserId && r.UnitId == q.OrganizationalUnitId);
                var hasActiveRoleForPair = qoRoles.Any(r => r.UserId == q.NewOfficerUserId && r.UnitId == q.OrganizationalUnitId && r.RevokedAtUtc == null);
                if (hasRolesForPair && !hasActiveRoleForPair)
                {
                    continue;
                }

                result[q.OrganizationalUnitId] = q.NewOfficerUser.FullNameAr;
            }

            return result;
        }
    }
}
