using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;

namespace ZU.IsoSystem.Api.Services.Security
{
    public static class ClaimsPrincipalSecurityExtensions
    {
        public static bool TryGetCallerUserId(this ClaimsPrincipal? principal, out Guid userId)
        {
            var raw = principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? principal?.FindFirstValue("sub");
            return Guid.TryParse(raw, out userId);
        }
    }

    public sealed class CallerAccessContext
    {
        public const string HealthCenterRepRole = "ROLE_HEALTH_CENTER_REP";
        public const string UnitRepRole = "ROLE_UNIT_REPRESENTATIVE";

        public Guid UserId { get; init; }
        public bool IsActiveUser { get; init; }
        public IReadOnlySet<string> ActiveRoles { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool IsQualityManager => IsActiveUser && ActiveRoles.Contains(QualityManagerAuthorizationGuard.QualityManagerRole);
        public bool IsLeadAuditor => IsActiveUser && ActiveRoles.Contains("ROLE_LEAD_AUDITOR");
        public bool IsQualityOfficer => IsActiveUser && ActiveRoles.Contains("ROLE_QUALITY_OFFICER");
        public bool IsHealthCenterRep => IsActiveUser && ActiveRoles.Contains(HealthCenterRepRole);
        public bool IsUnitRepresentative => IsActiveUser && (ActiveRoles.Contains(HealthCenterRepRole) || ActiveRoles.Contains(UnitRepRole));
        public bool HasAnyOperationalRole => IsQualityManager || IsLeadAuditor || IsQualityOfficer;
        public IReadOnlySet<Guid> ActiveUnitIds { get; init; } = new HashSet<Guid>();
        public IReadOnlySet<Guid> ActiveQualityOfficerUnitIds { get; init; } = new HashSet<Guid>();
        public Guid? PrimaryUnitId { get; init; }
    }

    public sealed class AuditReadAuthorizationResult
    {
        public bool AuditExists { get; init; }
        public bool IsAllowed { get; init; }
        public Guid? OrganizationalUnitId { get; init; }
        public CallerAccessContext Caller { get; init; } = new CallerAccessContext();
    }

    public interface IResourceAuthorizationService
    {
        Task<CallerAccessContext> GetCallerContextAsync(Guid callerUserId, CancellationToken cancellationToken = default);
        Task<AuditReadAuthorizationResult> AuthorizeAuditReadAsync(Guid callerUserId, Guid auditId, CancellationToken cancellationToken = default);
        Task<(bool PolicyExists, bool IsAllowed, CallerAccessContext Caller)> AuthorizePolicyReadAsync(Guid callerUserId, Guid policyId, CancellationToken cancellationToken = default);
        Task<IReadOnlySet<Guid>> GetAllowedUnitIdsAsync(CallerAccessContext caller, CancellationToken cancellationToken = default);
        Task<IReadOnlySet<string>> GetAllowedUnitCodesAsync(CallerAccessContext caller, CancellationToken cancellationToken = default);
        Task<bool> IsLeadAuditorAssignedToUnitAsync(Guid callerUserId, Guid organizationalUnitId, CancellationToken cancellationToken = default);
        Task<(bool IsAllowed, CallerAccessContext Caller, Guid? HealthCenterUnitId)> AuthorizeHealthCenterSubmissionAsync(
            Guid callerUserId,
            bool allowQualityManager,
            bool allowHealthCenterRep,
            CancellationToken cancellationToken = default);
        Task<(bool IsAllowed, CallerAccessContext Caller, Guid? ResolvedUnitId)> AuthorizeUnitSubmissionAsync(
            Guid callerUserId,
            Guid? targetUnitId,
            bool allowQualityManager,
            bool allowUnitRep,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Central server-side authorization helper resolving active users, unrevoked role assignments,
    /// and organizational-unit scope strictly from database state.
    /// </summary>
    public sealed class ResourceAuthorizationService : IResourceAuthorizationService
    {
        private readonly IsoDbContext _db;

        public ResourceAuthorizationService(IsoDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<CallerAccessContext> GetCallerContextAsync(Guid callerUserId, CancellationToken cancellationToken = default)
        {
            if (callerUserId == Guid.Empty)
            {
                return new CallerAccessContext { UserId = callerUserId, IsActiveUser = false };
            }

            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == callerUserId, cancellationToken);

            if (user == null || !user.IsActive)
            {
                return new CallerAccessContext { UserId = callerUserId, IsActiveUser = false };
            }

            var activeAssignments = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.UserId == callerUserId && r.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            var activeRoles = activeAssignments
                .Select(r => r.RoleName)
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var activeUnitIds = new HashSet<Guid>();
            var activeQualityOfficerUnitIds = new HashSet<Guid>();
            Guid? primaryUnitId = null;

            // Operational unit scoping for delegated unit representatives (ROLE_HEALTH_CENTER_REP & ROLE_UNIT_REPRESENTATIVE).
            // Quality Officer and Lead Auditor remain excluded from implicit operational unit scoping.
            foreach (var assignment in activeAssignments
                .Where(a => a.OrganizationalUnitId.HasValue
                    && activeRoles.Contains(a.RoleName)
                    && (string.Equals(a.RoleName, CallerAccessContext.HealthCenterRepRole, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a.RoleName, CallerAccessContext.UnitRepRole, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(a => a.AssignedAtUtc))
            {
                activeUnitIds.Add(assignment.OrganizationalUnitId!.Value);
                primaryUnitId ??= assignment.OrganizationalUnitId.Value;
            }

            return new CallerAccessContext
            {
                UserId = callerUserId,
                IsActiveUser = true,
                ActiveRoles = activeRoles,
                ActiveUnitIds = activeUnitIds,
                ActiveQualityOfficerUnitIds = activeQualityOfficerUnitIds,
                PrimaryUnitId = primaryUnitId
            };
        }

        public async Task<AuditReadAuthorizationResult> AuthorizeAuditReadAsync(
            Guid callerUserId,
            Guid auditId,
            CancellationToken cancellationToken = default)
        {
            var caller = await GetCallerContextAsync(callerUserId, cancellationToken);
            if (!caller.IsActiveUser || (!caller.HasAnyOperationalRole && !caller.IsUnitRepresentative))
            {
                return new AuditReadAuthorizationResult
                {
                    Caller = caller,
                    AuditExists = false,
                    IsAllowed = false
                };
            }

            var audit = await _db.Audits
                .AsNoTracking()
                .Where(a => a.Id == auditId)
                .Select(a => new { a.Id, a.OrganizationalUnitId, a.LeadAuditorUserId })
                .FirstOrDefaultAsync(cancellationToken);

            if (audit == null)
            {
                return new AuditReadAuthorizationResult
                {
                    Caller = caller,
                    AuditExists = false,
                    IsAllowed = false
                };
            }

            // V1 Final Operating Model: Only the Quality Manager manages and reads official audits.
            // Neither Lead Auditor nor Quality Officer nor Submission Officer can access official audits.
            var allowed = caller.IsQualityManager;

            return new AuditReadAuthorizationResult
            {
                Caller = caller,
                AuditExists = true,
                IsAllowed = allowed,
                OrganizationalUnitId = audit.OrganizationalUnitId
            };
        }

        public async Task<IReadOnlySet<Guid>> GetAllowedUnitIdsAsync(
            CallerAccessContext caller,
            CancellationToken cancellationToken = default)
        {
            if (!caller.IsActiveUser || (!caller.HasAnyOperationalRole && !caller.IsUnitRepresentative))
            {
                return new HashSet<Guid>();
            }

            if (caller.IsQualityManager)
            {
                return (await _db.OrganizationalUnits
                    .AsNoTracking()
                    .Where(u => u.IsActive)
                    .Select(u => u.Id)
                    .ToListAsync(cancellationToken))
                    .ToHashSet();
            }

            var allowed = new HashSet<Guid>(caller.ActiveUnitIds);

            if (caller.IsQualityOfficer)
            {
                var qoUnitIds = await _db.QualityOfficerAppointments
                    .AsNoTracking()
                    .Where(q => q.NewOfficerUserId == caller.UserId
                        && q.AppointmentStatus == "Active"
                        && q.EffectiveToUtc == null)
                    .Select(q => q.OrganizationalUnitId)
                    .ToListAsync(cancellationToken);

                foreach (var unitId in qoUnitIds)
                {
                    allowed.Add(unitId);
                }
            }

            return allowed;
        }

        public async Task<(bool PolicyExists, bool IsAllowed, CallerAccessContext Caller)> AuthorizePolicyReadAsync(
            Guid callerUserId,
            Guid policyId,
            CancellationToken cancellationToken = default)
        {
            var caller = await GetCallerContextAsync(callerUserId, cancellationToken);
            if (!caller.IsActiveUser || (!caller.HasAnyOperationalRole && !caller.IsUnitRepresentative))
            {
                return (false, false, caller);
            }

            var policy = await _db.QualityPolicies
                .AsNoTracking()
                .Where(p => p.Id == policyId)
                .Select(p => new { p.Id, p.OrganizationalUnitId })
                .FirstOrDefaultAsync(cancellationToken);

            if (policy == null)
            {
                return (false, false, caller);
            }

            if (caller.IsQualityManager)
            {
                return (true, true, caller);
            }

            var allowedUnitIds = await GetAllowedUnitIdsAsync(caller, cancellationToken);
            return (true, allowedUnitIds.Contains(policy.OrganizationalUnitId), caller);
        }

        public async Task<IReadOnlySet<string>> GetAllowedUnitCodesAsync(
            CallerAccessContext caller,
            CancellationToken cancellationToken = default)
        {
            var unitIds = await GetAllowedUnitIdsAsync(caller, cancellationToken);
            if (unitIds.Count == 0)
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            var codes = await _db.OrganizationalUnits
                .AsNoTracking()
                .Where(u => u.IsActive && unitIds.Contains(u.Id))
                .Select(u => u.Code)
                .ToListAsync(cancellationToken);

            return codes
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<bool> IsLeadAuditorAssignedToUnitAsync(
            Guid callerUserId,
            Guid organizationalUnitId,
            CancellationToken cancellationToken = default)
        {
            if (callerUserId == Guid.Empty || organizationalUnitId == Guid.Empty)
            {
                return false;
            }

            return await _db.Audits
                .AsNoTracking()
                .AnyAsync(a => a.LeadAuditorUserId == callerUserId && a.OrganizationalUnitId == organizationalUnitId, cancellationToken);
        }

        public async Task<(bool IsAllowed, CallerAccessContext Caller, Guid? HealthCenterUnitId)> AuthorizeHealthCenterSubmissionAsync(
            Guid callerUserId,
            bool allowQualityManager,
            bool allowHealthCenterRep,
            CancellationToken cancellationToken = default)
        {
            var caller = await GetCallerContextAsync(callerUserId, cancellationToken);
            if (!caller.IsActiveUser)
            {
                return (false, caller, null);
            }

            var hcUnit = await _db.OrganizationalUnits
                .AsNoTracking()
                .Where(u => u.Code == QualityManagerAuthorizationGuard.V1PilotUnitCode && u.IsActive)
                .Select(u => new { u.Id })
                .FirstOrDefaultAsync(cancellationToken);

            if (hcUnit == null)
            {
                return (false, caller, null);
            }

            if (allowQualityManager && caller.IsQualityManager)
            {
                return (true, caller, hcUnit.Id);
            }

            if (allowHealthCenterRep && caller.IsHealthCenterRep)
            {
                var hasActiveHealthCenterAssignment = await _db.UserRoleAssignments
                    .AsNoTracking()
                    .AnyAsync(r => r.UserId == callerUserId
                        && r.RoleName == CallerAccessContext.HealthCenterRepRole
                        && r.RevokedAtUtc == null
                        && r.OrganizationalUnitId == hcUnit.Id, cancellationToken);

                if (hasActiveHealthCenterAssignment)
                {
                    return (true, caller, hcUnit.Id);
                }
            }

            return (false, caller, hcUnit.Id);
        }

        public async Task<(bool IsAllowed, CallerAccessContext Caller, Guid? ResolvedUnitId)> AuthorizeUnitSubmissionAsync(
            Guid callerUserId,
            Guid? targetUnitId,
            bool allowQualityManager,
            bool allowUnitRep,
            CancellationToken cancellationToken = default)
        {
            var caller = await GetCallerContextAsync(callerUserId, cancellationToken);
            if (!caller.IsActiveUser)
            {
                return (false, caller, null);
            }

            if (allowQualityManager && caller.IsQualityManager)
            {
                if (!targetUnitId.HasValue)
                {
                    return (true, caller, null);
                }

                var targetUnit = await _db.OrganizationalUnits
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == targetUnitId.Value && u.IsActive, cancellationToken);

                if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(targetUnit))
                {
                    return (false, caller, null);
                }

                return (true, caller, targetUnit!.Id);
            }

            if (allowUnitRep && caller.IsUnitRepresentative)
            {
                var repAssignments = await _db.UserRoleAssignments
                    .AsNoTracking()
                    .Where(r => r.UserId == callerUserId
                        && r.RevokedAtUtc == null
                        && r.OrganizationalUnitId != null
                        && (r.RoleName == CallerAccessContext.HealthCenterRepRole || r.RoleName == CallerAccessContext.UnitRepRole))
                    .Select(r => new { r.RoleName, UnitId = r.OrganizationalUnitId!.Value })
                    .ToListAsync(cancellationToken);

                if (repAssignments.Count == 0)
                {
                    return (false, caller, null);
                }

                var selectedAssignment = targetUnitId.HasValue
                    ? (repAssignments.FirstOrDefault(a => a.UnitId == targetUnitId.Value) ?? repAssignments[0])
                    : repAssignments[0];

                var assignedUnit = await _db.OrganizationalUnits
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == selectedAssignment.UnitId && u.IsActive, cancellationToken);

                if (assignedUnit == null || !ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(assignedUnit))
                {
                    return (false, caller, null);
                }

                // Preserve strict V1 compatibility: ROLE_HEALTH_CENTER_REP is exclusively valid for HEALTH_CENTER
                if (string.Equals(selectedAssignment.RoleName, CallerAccessContext.HealthCenterRepRole, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(assignedUnit.Code, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    return (false, caller, null);
                }

                if (targetUnitId.HasValue && targetUnitId.Value != assignedUnit.Id)
                {
                    return (false, caller, assignedUnit.Id);
                }

                return (true, caller, assignedUnit.Id);
            }

            return (false, caller, null);
        }
    }
}
