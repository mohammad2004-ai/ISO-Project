using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Services
{
    public class HealthCenterRepService : IHealthCenterRepService
    {
        private readonly IsoDbContext _db;

        public HealthCenterRepService(IsoDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<HealthCenterRepCurrentDto> GetCurrentAsync(Guid callerUserId, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var hcUnit = await ResolveHealthCenterUnitAsync(cancellationToken);

            var activeLedger = await _db.HealthCenterRepAssignments
                .AsNoTracking()
                .Include(a => a.User)
                .Include(a => a.AssignedByUser)
                .OrderByDescending(a => a.EffectiveFromUtc)
                .FirstOrDefaultAsync(a => a.OrganizationalUnitId == hcUnit.Id && a.AssignmentStatus == "Active" && a.EffectiveToUtc == null, cancellationToken);

            if (activeLedger != null && activeLedger.User != null)
            {
                return new HealthCenterRepCurrentDto
                {
                    HasActiveRep = true,
                    AssignmentStatus = "Active",
                    OrganizationalUnitId = hcUnit.Id,
                    UnitCode = hcUnit.Code,
                    UnitNameAr = hcUnit.NameAr,
                    UnitNameEn = hcUnit.NameEn,
                    AssignmentId = activeLedger.Id,
                    UserId = activeLedger.UserId,
                    Username = activeLedger.User.Username,
                    EmployeeNumber = activeLedger.User.EmployeeNumber,
                    FullNameAr = activeLedger.User.FullNameAr,
                    FullNameEn = activeLedger.User.FullNameEn,
                    Email = activeLedger.User.Email,
                    AssignedByUserId = activeLedger.AssignedByUserId,
                    AssignedByNameAr = activeLedger.AssignedByUser?.FullNameAr,
                    EffectiveFromUtc = activeLedger.EffectiveFromUtc,
                    Reason = activeLedger.Reason
                };
            }

            // Fallback in case an environment has an active ROLE_HEALTH_CENTER_REP assignment seeded directly
            var activeRole = await _db.UserRoleAssignments
                .AsNoTracking()
                .Include(r => r.User)
                .OrderByDescending(r => r.AssignedAtUtc)
                .FirstOrDefaultAsync(r =>
                    r.RoleName == CallerAccessContext.HealthCenterRepRole
                    && r.OrganizationalUnitId == hcUnit.Id
                    && r.RevokedAtUtc == null, cancellationToken);

            if (activeRole != null && activeRole.User != null)
            {
                string? assignerName = null;
                if (activeRole.AssignedByUserId.HasValue)
                {
                    assignerName = await _db.Users
                        .AsNoTracking()
                        .Where(u => u.Id == activeRole.AssignedByUserId.Value)
                        .Select(u => u.FullNameAr)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                return new HealthCenterRepCurrentDto
                {
                    HasActiveRep = true,
                    AssignmentStatus = "Active",
                    OrganizationalUnitId = hcUnit.Id,
                    UnitCode = hcUnit.Code,
                    UnitNameAr = hcUnit.NameAr,
                    UnitNameEn = hcUnit.NameEn,
                    AssignmentId = activeRole.Id,
                    UserId = activeRole.UserId,
                    Username = activeRole.User.Username,
                    EmployeeNumber = activeRole.User.EmployeeNumber,
                    FullNameAr = activeRole.User.FullNameAr,
                    FullNameEn = activeRole.User.FullNameEn,
                    Email = activeRole.User.Email,
                    AssignedByUserId = activeRole.AssignedByUserId,
                    AssignedByNameAr = assignerName,
                    EffectiveFromUtc = activeRole.AssignedAtUtc,
                    Reason = "تكليف نشط بموجب سجل الصلاحيات المؤسسي"
                };
            }

            return new HealthCenterRepCurrentDto
            {
                HasActiveRep = false,
                AssignmentStatus = "Unassigned",
                OrganizationalUnitId = hcUnit.Id,
                UnitCode = hcUnit.Code,
                UnitNameAr = hcUnit.NameAr,
                UnitNameEn = hcUnit.NameEn
            };
        }

        public async Task<List<HealthCenterRepCandidateDto>> GetCandidatesAsync(Guid callerUserId, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var hcUnit = await ResolveHealthCenterUnitAsync(cancellationToken);

            var activeUsers = await _db.Users
                .AsNoTracking()
                .Where(u => u.IsActive)
                .OrderBy(u => u.FullNameAr)
                .ToListAsync(cancellationToken);

            var activeRoles = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.RevokedAtUtc == null)
                .Select(r => new { r.UserId, r.RoleName, r.OrganizationalUnitId })
                .ToListAsync(cancellationToken);

            var scannerUserIds = activeRoles
                .Where(r => string.Equals(r.RoleName, AuthService.ReservedScannerServiceRole, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.UserId)
                .ToHashSet();

            var activeRepUserId = await _db.HealthCenterRepAssignments
                .AsNoTracking()
                .Where(a => a.OrganizationalUnitId == hcUnit.Id && a.AssignmentStatus == "Active" && a.EffectiveToUtc == null)
                .Select(a => (Guid?)a.UserId)
                .FirstOrDefaultAsync(cancellationToken)
                ?? activeRoles
                    .Where(r => string.Equals(r.RoleName, CallerAccessContext.HealthCenterRepRole, StringComparison.OrdinalIgnoreCase)
                        && r.OrganizationalUnitId == hcUnit.Id)
                    .Select(r => (Guid?)r.UserId)
                    .FirstOrDefault();

            var qoUserIds = activeRoles
                .Where(r => string.Equals(r.RoleName, "ROLE_QUALITY_OFFICER", StringComparison.OrdinalIgnoreCase))
                .Select(r => r.UserId)
                .ToHashSet();

            var qmUserIds = activeRoles
                .Where(r => string.Equals(r.RoleName, QualityManagerAuthorizationGuard.QualityManagerRole, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.UserId)
                .ToHashSet();

            return activeUsers
                .Where(u => !scannerUserIds.Contains(u.Id))
                .Select(u => new HealthCenterRepCandidateDto
                {
                    Id = u.Id,
                    Username = u.Username,
                    EmployeeNumber = u.EmployeeNumber,
                    FullNameAr = u.FullNameAr,
                    FullNameEn = u.FullNameEn,
                    Email = u.Email,
                    IsCurrentHealthCenterRep = activeRepUserId.HasValue && activeRepUserId.Value == u.Id,
                    HasQualityOfficerRole = qoUserIds.Contains(u.Id),
                    HasQualityManagerRole = qmUserIds.Contains(u.Id)
                })
                .ToList();
        }

        public async Task<List<HealthCenterRepHistoryItemDto>> GetHistoryAsync(Guid callerUserId, CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var hcUnit = await ResolveHealthCenterUnitAsync(cancellationToken);

            var historyRows = await _db.HealthCenterRepAssignments
                .AsNoTracking()
                .Include(h => h.User)
                .Include(h => h.PreviousRepUser)
                .Include(h => h.AssignedByUser)
                .Include(h => h.RevokedByUser)
                .Where(h => h.OrganizationalUnitId == hcUnit.Id)
                .OrderByDescending(h => h.EffectiveFromUtc)
                .ThenByDescending(h => h.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            return historyRows.Select(MapHistoryDto).ToList();
        }

        public async Task<HealthCenterRepHistoryItemDto> AssignAsync(
            AssignHealthCenterRepRequest request,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            if (request == null) throw new HealthCenterRepException(400, "INVALID_REQUEST", "بيانات الطلب غير صالحة.");

            var trimmedReason = request.Reason?.Trim() ?? string.Empty;
            if (trimmedReason.Length < 5)
            {
                throw new HealthCenterRepException(400, "INVALID_REASON", "يجب تقديم مبرر رسمي لا يقل عن 5 أحرف.");
            }

            var hcUnit = await ResolveAndValidateHealthCenterUnitAsync(request.OrganizationalUnitId, request.UnitCode, cancellationToken);
            var targetUser = await ValidateEligibleEmployeeAsync(request.UserId, cancellationToken);
            var assignerUser = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == callerUserId, cancellationToken);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            try
            {
                await AcquireHealthCenterLockAsync(hcUnit.Id, cancellationToken);

                var existingActiveLedger = await _db.HealthCenterRepAssignments
                    .AsNoTracking()
                    .AnyAsync(a => a.OrganizationalUnitId == hcUnit.Id && a.AssignmentStatus == "Active" && a.EffectiveToUtc == null, cancellationToken);

                var existingActiveRole = await _db.UserRoleAssignments
                    .AsNoTracking()
                    .AnyAsync(r => r.RoleName == CallerAccessContext.HealthCenterRepRole && r.RevokedAtUtc == null, cancellationToken);

                if (existingActiveLedger || existingActiveRole)
                {
                    throw new HealthCenterRepException(
                        409,
                        "HC_REP_ALREADY_ACTIVE",
                        "يوجد ممثل نشط حالياً للمركز الصحي. يرجى استخدام إجراء الاستبدال أو سحب التكليف الحالي أولاً.");
                }

                var now = DateTime.UtcNow;
                var newRole = new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = targetUser.Id,
                    RoleName = CallerAccessContext.HealthCenterRepRole,
                    OrganizationalUnitId = hcUnit.Id,
                    AssignedAtUtc = now,
                    AssignedByUserId = callerUserId,
                    RevokedAtUtc = null
                };
                _db.UserRoleAssignments.Add(newRole);

                var newHistory = new HealthCenterRepAssignment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = hcUnit.Id,
                    UnitCode = QualityManagerAuthorizationGuard.V1PilotUnitCode,
                    UserId = targetUser.Id,
                    PreviousRepUserId = null,
                    AssignedByUserId = callerUserId,
                    RevokedByUserId = null,
                    UserRoleAssignmentId = newRole.Id,
                    AssignmentStatus = "Active",
                    Reason = trimmedReason,
                    TerminationReason = null,
                    EffectiveFromUtc = now,
                    EffectiveToUtc = null,
                    CreatedAtUtc = now
                };
                _db.HealthCenterRepAssignments.Add(newHistory);

                await _db.SaveChangesAsync(cancellationToken);
                if (tx != null) await tx.CommitAsync(cancellationToken);

                return BuildHistoryDto(newHistory, targetUser, null, assignerUser, null);
            }
            catch
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public async Task<HealthCenterRepHistoryItemDto> RevokeAsync(
            RevokeHealthCenterRepRequest request,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            if (request == null) throw new HealthCenterRepException(400, "INVALID_REQUEST", "بيانات الطلب غير صالحة.");

            var trimmedReason = request.Reason?.Trim() ?? string.Empty;
            if (trimmedReason.Length < 5)
            {
                throw new HealthCenterRepException(400, "INVALID_REASON", "يجب تقديم مبرر رسمي لا يقل عن 5 أحرف لسحب التكليف.");
            }

            var hcUnit = await ResolveAndValidateHealthCenterUnitAsync(request.OrganizationalUnitId, request.UnitCode, cancellationToken);
            var revokingUser = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == callerUserId, cancellationToken);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            try
            {
                await AcquireHealthCenterLockAsync(hcUnit.Id, cancellationToken);

                var activeLedger = await _db.HealthCenterRepAssignments
                    .Include(h => h.User)
                    .Include(h => h.PreviousRepUser)
                    .Include(h => h.AssignedByUser)
                    .FirstOrDefaultAsync(h => h.OrganizationalUnitId == hcUnit.Id && h.AssignmentStatus == "Active" && h.EffectiveToUtc == null, cancellationToken);

                var activeRoles = await _db.UserRoleAssignments
                    .Include(r => r.User)
                    .Where(r => r.RoleName == CallerAccessContext.HealthCenterRepRole && r.RevokedAtUtc == null)
                    .ToListAsync(cancellationToken);

                if (activeLedger == null && activeRoles.Count == 0)
                {
                    throw new HealthCenterRepException(
                        409,
                        "HC_REP_NOT_ACTIVE",
                        "لا يوجد ممثل نشط حالياً للمركز الصحي ليتم سحب صلاحيته.");
                }

                var now = DateTime.UtcNow;

                foreach (var role in activeRoles)
                {
                    role.RevokedAtUtc = now;
                }

                HealthCenterRepAssignment updatedRecord;
                User repUser;
                User assignerUser;

                if (activeLedger != null)
                {
                    activeLedger.AssignmentStatus = "Revoked";
                    activeLedger.EffectiveToUtc = now;
                    activeLedger.RevokedByUserId = callerUserId;
                    activeLedger.TerminationReason = trimmedReason;
                    updatedRecord = activeLedger;
                    repUser = activeLedger.User ?? await _db.Users.AsNoTracking().FirstAsync(u => u.Id == activeLedger.UserId, cancellationToken);
                    assignerUser = activeLedger.AssignedByUser ?? await _db.Users.AsNoTracking().FirstAsync(u => u.Id == activeLedger.AssignedByUserId, cancellationToken);
                }
                else
                {
                    var seededRole = activeRoles[0];
                    repUser = seededRole.User ?? await _db.Users.AsNoTracking().FirstAsync(u => u.Id == seededRole.UserId, cancellationToken);
                    var originalAssignerId = seededRole.AssignedByUserId ?? callerUserId;
                    assignerUser = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == originalAssignerId, cancellationToken);

                    updatedRecord = new HealthCenterRepAssignment
                    {
                        Id = Guid.NewGuid(),
                        OrganizationalUnitId = hcUnit.Id,
                        UnitCode = QualityManagerAuthorizationGuard.V1PilotUnitCode,
                        UserId = seededRole.UserId,
                        PreviousRepUserId = null,
                        AssignedByUserId = originalAssignerId,
                        RevokedByUserId = callerUserId,
                        UserRoleAssignmentId = seededRole.Id,
                        AssignmentStatus = "Revoked",
                        Reason = "تكليف سابق مسجل في سجل الصلاحيات",
                        TerminationReason = trimmedReason,
                        EffectiveFromUtc = seededRole.AssignedAtUtc <= now ? seededRole.AssignedAtUtc : now,
                        EffectiveToUtc = now,
                        CreatedAtUtc = now
                    };
                    _db.HealthCenterRepAssignments.Add(updatedRecord);
                }

                await _db.SaveChangesAsync(cancellationToken);
                if (tx != null) await tx.CommitAsync(cancellationToken);

                return BuildHistoryDto(updatedRecord, repUser, activeLedger?.PreviousRepUser, assignerUser, revokingUser);
            }
            catch
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public async Task<HealthCenterRepHistoryItemDto> ReplaceAsync(
            ReplaceHealthCenterRepRequest request,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            if (request == null) throw new HealthCenterRepException(400, "INVALID_REQUEST", "بيانات الطلب غير صالحة.");

            var trimmedReason = request.Reason?.Trim() ?? string.Empty;
            if (trimmedReason.Length < 5)
            {
                throw new HealthCenterRepException(400, "INVALID_REASON", "يجب تقديم مبرر رسمي لا يقل عن 5 أحرف للاستبدال.");
            }

            var hcUnit = await ResolveAndValidateHealthCenterUnitAsync(request.OrganizationalUnitId, request.UnitCode, cancellationToken);
            var incomingUser = await ValidateEligibleEmployeeAsync(request.NewUserId, cancellationToken);
            var qmUser = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == callerUserId, cancellationToken);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            try
            {
                await AcquireHealthCenterLockAsync(hcUnit.Id, cancellationToken);

                var activeLedger = await _db.HealthCenterRepAssignments
                    .Include(h => h.User)
                    .FirstOrDefaultAsync(h => h.OrganizationalUnitId == hcUnit.Id && h.AssignmentStatus == "Active" && h.EffectiveToUtc == null, cancellationToken);

                var activeRoles = await _db.UserRoleAssignments
                    .Include(r => r.User)
                    .Where(r => r.RoleName == CallerAccessContext.HealthCenterRepRole && r.RevokedAtUtc == null)
                    .ToListAsync(cancellationToken);

                if (activeLedger == null && activeRoles.Count == 0)
                {
                    throw new HealthCenterRepException(
                        409,
                        "HC_REP_NOT_ACTIVE",
                        "لا يوجد ممثل نشط حالياً للمركز الصحي للاستبدال؛ يرجى استخدام إجراء التكليف الجديد.");
                }

                var outgoingUserId = activeLedger?.UserId ?? activeRoles[0].UserId;
                if (outgoingUserId == incomingUser.Id)
                {
                    throw new HealthCenterRepException(
                        400,
                        "HC_REP_SAME_USER_REPLACEMENT",
                        "الموظف المختار هو الممثل النشط الحالي للمركز الصحي ولا يمكن استبداله بنفسه.");
                }

                var outgoingUser = activeLedger?.User
                    ?? activeRoles[0].User
                    ?? await _db.Users.AsNoTracking().FirstAsync(u => u.Id == outgoingUserId, cancellationToken);

                var now = DateTime.UtcNow;

                foreach (var role in activeRoles)
                {
                    role.RevokedAtUtc = now;
                }

                if (activeLedger != null)
                {
                    activeLedger.AssignmentStatus = "Replaced";
                    activeLedger.EffectiveToUtc = now;
                    activeLedger.RevokedByUserId = callerUserId;
                    activeLedger.TerminationReason = trimmedReason;
                }
                else
                {
                    var seededRole = activeRoles[0];
                    _db.HealthCenterRepAssignments.Add(new HealthCenterRepAssignment
                    {
                        Id = Guid.NewGuid(),
                        OrganizationalUnitId = hcUnit.Id,
                        UnitCode = QualityManagerAuthorizationGuard.V1PilotUnitCode,
                        UserId = outgoingUserId,
                        PreviousRepUserId = null,
                        AssignedByUserId = seededRole.AssignedByUserId ?? callerUserId,
                        RevokedByUserId = callerUserId,
                        UserRoleAssignmentId = seededRole.Id,
                        AssignmentStatus = "Replaced",
                        Reason = "تكليف سابق مسجل في سجل الصلاحيات",
                        TerminationReason = trimmedReason,
                        EffectiveFromUtc = seededRole.AssignedAtUtc <= now ? seededRole.AssignedAtUtc : now,
                        EffectiveToUtc = now,
                        CreatedAtUtc = now
                    });
                }

                // Flush revocation updates first inside transaction so filtered unique indexes allow the incoming active assignment
                await _db.SaveChangesAsync(cancellationToken);

                var incomingAt = now.AddTicks(10);
                var newRole = new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = incomingUser.Id,
                    RoleName = CallerAccessContext.HealthCenterRepRole,
                    OrganizationalUnitId = hcUnit.Id,
                    AssignedAtUtc = incomingAt,
                    AssignedByUserId = callerUserId,
                    RevokedAtUtc = null
                };
                _db.UserRoleAssignments.Add(newRole);

                var newLedger = new HealthCenterRepAssignment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = hcUnit.Id,
                    UnitCode = QualityManagerAuthorizationGuard.V1PilotUnitCode,
                    UserId = incomingUser.Id,
                    PreviousRepUserId = outgoingUserId,
                    AssignedByUserId = callerUserId,
                    RevokedByUserId = null,
                    UserRoleAssignmentId = newRole.Id,
                    AssignmentStatus = "Active",
                    Reason = trimmedReason,
                    TerminationReason = null,
                    EffectiveFromUtc = incomingAt,
                    EffectiveToUtc = null,
                    CreatedAtUtc = incomingAt
                };
                _db.HealthCenterRepAssignments.Add(newLedger);

                await _db.SaveChangesAsync(cancellationToken);
                if (tx != null) await tx.CommitAsync(cancellationToken);

                return BuildHistoryDto(newLedger, incomingUser, outgoingUser, qmUser, null);
            }
            catch
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }

        private async Task<OrganizationalUnit> ResolveHealthCenterUnitAsync(CancellationToken cancellationToken)
        {
            var hcUnit = await _db.OrganizationalUnits
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Code == QualityManagerAuthorizationGuard.V1PilotUnitCode && u.IsActive, cancellationToken);

            if (hcUnit == null)
            {
                throw new HealthCenterRepException(
                    404,
                    "HEALTH_CENTER_UNIT_NOT_FOUND",
                    "الوحدة التنظيمية للمركز الصحي (HEALTH_CENTER) غير موجودة أو غير فعّالة.");
            }

            return hcUnit;
        }

        private async Task<OrganizationalUnit> ResolveAndValidateHealthCenterUnitAsync(
            Guid? suppliedUnitId,
            string? suppliedUnitCode,
            CancellationToken cancellationToken)
        {
            var hcUnit = await ResolveHealthCenterUnitAsync(cancellationToken);

            if (suppliedUnitId.HasValue && suppliedUnitId.Value != Guid.Empty && suppliedUnitId.Value != hcUnit.Id)
            {
                throw new HealthCenterRepException(
                    400,
                    "HC_REP_INVALID_UNIT_SCOPE",
                    "دور ممثل المركز الصحي (ROLE_HEALTH_CENTER_REP) محصور حصراً في وحدة HEALTH_CENTER ولا يمكن ربطه بأي وحدة أخرى.");
            }

            if (!string.IsNullOrWhiteSpace(suppliedUnitCode)
                && !string.Equals(suppliedUnitCode.Trim(), QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new HealthCenterRepException(
                    400,
                    "HC_REP_INVALID_UNIT_SCOPE",
                    "رمز الوحدة التنظيمية يجب أن يكون HEALTH_CENTER فقط.");
            }

            return hcUnit;
        }

        private async Task<User> ValidateEligibleEmployeeAsync(Guid userId, CancellationToken cancellationToken)
        {
            if (userId == Guid.Empty)
            {
                throw new HealthCenterRepException(400, "INVALID_CANDIDATE", "معرف الموظف المرشح غير صالح.");
            }

            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

            if (user == null)
            {
                throw new HealthCenterRepException(404, "CANDIDATE_NOT_FOUND", "الموظف المحدد غير موجود في سجل الهوية الجامعية.");
            }

            if (!user.IsActive)
            {
                throw new HealthCenterRepException(400, "CANDIDATE_INACTIVE", "لا يمكن تكليف موظف حسابه معطّل في النظام.");
            }

            var isScannerAccount = await _db.UserRoleAssignments
                .AsNoTracking()
                .AnyAsync(r => r.UserId == userId
                    && r.RoleName == AuthService.ReservedScannerServiceRole
                    && r.RevokedAtUtc == null, cancellationToken);

            if (isScannerAccount)
            {
                throw new HealthCenterRepException(400, "CANDIDATE_FORBIDDEN_SERVICE_ACCOUNT", "لا يمكن تكليف حساب خدمة آلي بدور ممثل المركز الصحي.");
            }

            return user;
        }

        private async Task AcquireHealthCenterLockAsync(Guid hcUnitId, CancellationToken cancellationToken)
        {
            if (!_db.IsRealRelationalDatabase)
            {
                return;
            }

            var conn = _db.Database.GetDbConnection();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandText = "SELECT id FROM public.organizational_units WHERE id = @unitId FOR UPDATE;";
            var p = cmd.CreateParameter();
            p.ParameterName = "@unitId";
            p.Value = hcUnitId;
            cmd.Parameters.Add(p);
            await cmd.ExecuteScalarAsync(cancellationToken);
        }

        private static HealthCenterRepHistoryItemDto MapHistoryDto(HealthCenterRepAssignment item)
        {
            return BuildHistoryDto(item, item.User, item.PreviousRepUser, item.AssignedByUser, item.RevokedByUser);
        }

        private static HealthCenterRepHistoryItemDto BuildHistoryDto(
            HealthCenterRepAssignment item,
            User repUser,
            User? previousRepUser,
            User assignerUser,
            User? revokerUser)
        {
            return new HealthCenterRepHistoryItemDto
            {
                Id = item.Id,
                OrganizationalUnitId = item.OrganizationalUnitId,
                UnitCode = item.UnitCode,
                UserId = item.UserId,
                Username = repUser?.Username ?? string.Empty,
                EmployeeNumber = repUser?.EmployeeNumber,
                FullNameAr = repUser?.FullNameAr ?? string.Empty,
                FullNameEn = repUser?.FullNameEn ?? string.Empty,
                Email = repUser?.Email ?? string.Empty,
                PreviousRepUserId = item.PreviousRepUserId,
                PreviousRepNameAr = previousRepUser?.FullNameAr,
                PreviousRepNameEn = previousRepUser?.FullNameEn,
                AssignedByUserId = item.AssignedByUserId,
                AssignedByNameAr = assignerUser?.FullNameAr ?? string.Empty,
                RevokedByUserId = item.RevokedByUserId,
                RevokedByNameAr = revokerUser?.FullNameAr,
                AssignmentStatus = item.AssignmentStatus,
                Reason = item.Reason,
                TerminationReason = item.TerminationReason,
                EffectiveFromUtc = item.EffectiveFromUtc,
                EffectiveToUtc = item.EffectiveToUtc
            };
        }
    }
}

