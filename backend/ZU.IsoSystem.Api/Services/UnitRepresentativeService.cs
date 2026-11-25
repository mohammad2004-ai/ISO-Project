using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Services
{
    public interface IUnitRepresentativeService
    {
        Task<UnitRepresentativeOverviewDto> GetOverviewAsync(Guid callerUserId, Guid? unitId = null, CancellationToken cancellationToken = default);
        Task<List<UnitRepresentativeAssignmentDto>> GetHistoryAsync(Guid callerUserId, Guid? unitId = null, CancellationToken cancellationToken = default);
        Task<UnitRepresentativeAssignmentDto> AssignAsync(AssignUnitRepresentativeRequest request, Guid callerUserId, CancellationToken cancellationToken = default);
        Task<UnitRepresentativeAssignmentDto> ReplaceAsync(AssignUnitRepresentativeRequest request, Guid callerUserId, CancellationToken cancellationToken = default);
        Task<UnitRepresentativeAssignmentDto> RevokeAsync(RevokeUnitRepresentativeRequest request, Guid callerUserId, CancellationToken cancellationToken = default);
    }

    public class UnitRepresentativeException : Exception
    {
        public string ErrorCode { get; }
        public int StatusCode { get; }

        public UnitRepresentativeException(string errorCode, string message, int statusCode = 400)
            : base(message)
        {
            ErrorCode = errorCode;
            StatusCode = statusCode;
        }
    }

    public class UnitRepresentativeService : IUnitRepresentativeService
    {
        private readonly IsoDbContext _db;

        public UnitRepresentativeService(IsoDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<UnitRepresentativeOverviewDto> GetOverviewAsync(Guid callerUserId, Guid? unitId = null, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var allUnits = (await _db.OrganizationalUnits
                .AsNoTracking()
                .Where(u => u.IsActive)
                .OrderBy(u => u.Code)
                .ToListAsync(cancellationToken))
                .Where(u => EntityScopeResolver.IsOperationalUnit(u))
                .Where(u => !unitId.HasValue || u.Id == unitId.Value)
                .ToList();

            var unitIds = allUnits.Select(u => u.Id).ToHashSet();

            var activeAssignments = await _db.UserRoleAssignments
                .AsNoTracking()
                .Include(r => r.User)
                .Include(r => r.OrganizationalUnit)
                .Where(r => r.RevokedAtUtc == null
                    && r.OrganizationalUnitId != null
                    && unitIds.Contains(r.OrganizationalUnitId.Value)
                    && (r.RoleName == CallerAccessContext.UnitRepRole || r.RoleName == CallerAccessContext.HealthCenterRepRole))
                .OrderByDescending(r => r.AssignedAtUtc)
                .ToListAsync(cancellationToken);

            var activeByUnit = activeAssignments
                .GroupBy(a => a.OrganizationalUnitId!.Value)
                .ToDictionary(g => g.Key, g => g.First());

            var qmUserIds = (await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.RevokedAtUtc == null && r.RoleName == QualityManagerAuthorizationGuard.QualityManagerRole)
                .Select(r => r.UserId)
                .ToListAsync(cancellationToken))
                .ToHashSet();

            var candidates = await _db.Users
                .AsNoTracking()
                .Where(u => u.IsActive)
                .OrderBy(u => u.FullNameAr)
                .Select(u => new UnitRepresentativeCandidateDto
                {
                    Id = u.Id,
                    Username = u.Username,
                    EmployeeNumber = u.EmployeeNumber,
                    FullNameAr = u.FullNameAr,
                    FullNameEn = u.FullNameEn ?? u.FullNameAr,
                    Email = u.Email,
                    IsActive = u.IsActive,
                    IsQualityManager = qmUserIds.Contains(u.Id)
                })
                .ToListAsync(cancellationToken);

            return new UnitRepresentativeOverviewDto
            {
                ActiveAssignments = activeAssignments.Select(MapDto).ToList(),
                OperationalUnits = allUnits.Select(u =>
                {
                    activeByUnit.TryGetValue(u.Id, out var a);
                    return new UnitRepresentativeUnitSummaryDto
                    {
                        UnitId = u.Id,
                        Code = u.Code,
                        NameAr = u.NameAr,
                        NameEn = u.NameEn ?? u.NameAr,
                        UnitType = u.UnitType,
                        IsActive = u.IsActive,
                        ActiveAssignmentId = a?.Id,
                        ActiveUserId = a?.UserId,
                        ActiveUserNameAr = a?.User?.FullNameAr,
                        ActiveUserEmployeeNumber = a?.User?.EmployeeNumber
                    };
                }).ToList(),
                Candidates = candidates
            };
        }

        public async Task<List<UnitRepresentativeAssignmentDto>> GetHistoryAsync(Guid callerUserId, Guid? unitId = null, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var query = _db.UserRoleAssignments
                .AsNoTracking()
                .Include(r => r.User)
                .Include(r => r.OrganizationalUnit)
                .Where(r => r.OrganizationalUnitId != null
                    && (r.RoleName == CallerAccessContext.UnitRepRole || r.RoleName == CallerAccessContext.HealthCenterRepRole));

            if (unitId.HasValue)
            {
                query = query.Where(r => r.OrganizationalUnitId == unitId.Value);
            }

            var records = await query
                .OrderByDescending(r => r.AssignedAtUtc)
                .ToListAsync(cancellationToken);

            return records.Select(MapDto).ToList();
        }

        public async Task<UnitRepresentativeAssignmentDto> AssignAsync(AssignUnitRepresentativeRequest request, Guid callerUserId, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var (user, unit) = await ValidateUserAndUnitAsync(request.UserId, request.OrganizationalUnitId, cancellationToken);

            var duplicateExists = await _db.UserRoleAssignments
                .AsNoTracking()
                .AnyAsync(r => r.UserId == user.Id
                    && r.OrganizationalUnitId == unit.Id
                    && r.RoleName == CallerAccessContext.UnitRepRole
                    && r.RevokedAtUtc == null, cancellationToken);

            if (duplicateExists)
            {
                throw new UnitRepresentativeException("DUPLICATE_ACTIVE_ASSIGNMENT", "المستخدم مكلّف بالفعل كممثل فعّال لهذه الجهة.", 409);
            }

            var created = new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                RoleName = CallerAccessContext.UnitRepRole,
                OrganizationalUnitId = unit.Id,
                AssignedAtUtc = DateTime.UtcNow,
                AssignedByUserId = callerUserId,
                RevokedAtUtc = null
            };

            _db.UserRoleAssignments.Add(created);
            await _db.SaveChangesAsync(cancellationToken);

            created.User = user;
            created.OrganizationalUnit = unit;
            return MapDto(created);
        }

        public async Task<UnitRepresentativeAssignmentDto> ReplaceAsync(AssignUnitRepresentativeRequest request, Guid callerUserId, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var (user, unit) = await ValidateUserAndUnitAsync(request.UserId, request.OrganizationalUnitId, cancellationToken);
            var now = DateTime.UtcNow;

            var existingActive = await _db.UserRoleAssignments
                .Where(r => r.OrganizationalUnitId == unit.Id
                    && r.RoleName == CallerAccessContext.UnitRepRole
                    && r.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            foreach (var old in existingActive)
            {
                old.RevokedAtUtc = now;
            }

            var created = new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                RoleName = CallerAccessContext.UnitRepRole,
                OrganizationalUnitId = unit.Id,
                AssignedAtUtc = now,
                AssignedByUserId = callerUserId,
                RevokedAtUtc = null
            };

            _db.UserRoleAssignments.Add(created);
            await _db.SaveChangesAsync(cancellationToken);

            created.User = user;
            created.OrganizationalUnit = unit;
            return MapDto(created);
        }

        public async Task<UnitRepresentativeAssignmentDto> RevokeAsync(RevokeUnitRepresentativeRequest request, Guid callerUserId, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var assignment = await _db.UserRoleAssignments
                .Include(r => r.User)
                .Include(r => r.OrganizationalUnit)
                .FirstOrDefaultAsync(r => r.Id == request.AssignmentId
                    && (r.RoleName == CallerAccessContext.UnitRepRole || r.RoleName == CallerAccessContext.HealthCenterRepRole),
                    cancellationToken);

            if (assignment == null)
            {
                throw new UnitRepresentativeException("ASSIGNMENT_NOT_FOUND", "سجل التكليف المطلوب غير موجود.", 404);
            }

            if (assignment.RevokedAtUtc != null)
            {
                throw new UnitRepresentativeException("ASSIGNMENT_ALREADY_REVOKED", "سجل التكليف منتهٍ مسبقاً ولا يمكن إعادة إنهائه.", 409);
            }

            assignment.RevokedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);

            return MapDto(assignment);
        }

        private async Task<(User User, OrganizationalUnit Unit)> ValidateUserAndUnitAsync(Guid userId, Guid unitId, CancellationToken cancellationToken)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null || !user.IsActive)
            {
                throw new UnitRepresentativeException("INVALID_OR_INACTIVE_USER", "المستخدم غير موجود أو غير فعّال.", 400);
            }

            var unit = await _db.OrganizationalUnits.FirstOrDefaultAsync(u => u.Id == unitId, cancellationToken);
            if (unit == null || !unit.IsActive || !EntityScopeResolver.IsOperationalUnit(unit))
            {
                throw new UnitRepresentativeException("INVALID_OR_INACTIVE_UNIT", "الجهة التنظيمية غير موجودة أو غير فعّالة أو خارج النطاق التشغيلي.", 400);
            }

            return (user, unit);
        }

        private static UnitRepresentativeAssignmentDto MapDto(UserRoleAssignment r)
        {
            return new UnitRepresentativeAssignmentDto
            {
                Id = r.Id,
                UserId = r.UserId,
                Username = r.User?.Username ?? string.Empty,
                EmployeeNumber = r.User?.EmployeeNumber,
                FullNameAr = r.User?.FullNameAr ?? string.Empty,
                FullNameEn = r.User?.FullNameEn ?? r.User?.FullNameAr ?? string.Empty,
                RoleName = r.RoleName,
                OrganizationalUnitId = r.OrganizationalUnitId ?? Guid.Empty,
                UnitCode = r.OrganizationalUnit?.Code ?? string.Empty,
                UnitNameAr = r.OrganizationalUnit?.NameAr ?? string.Empty,
                UnitNameEn = r.OrganizationalUnit?.NameEn ?? r.OrganizationalUnit?.NameAr ?? string.Empty,
                IsActive = r.RevokedAtUtc == null,
                AssignedAtUtc = r.AssignedAtUtc,
                AssignedByUserId = r.AssignedByUserId,
                RevokedAtUtc = r.RevokedAtUtc
            };
        }
    }
}
