using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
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
    public class QualityOfficerService : IQualityOfficerService
    {
        private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> InMemoryUnitLocks = new();
        private readonly IsoDbContext _db;

        public QualityOfficerService(IsoDbContext db)
        {
            _db = db;
        }

        public async Task<List<QualityOfficerItemDto>> GetOfficersOverviewAsync()
        {
            var units = await _db.OrganizationalUnits
                .Where(u => u.IsActive)
                .OrderBy(u => u.UnitType)
                .ThenBy(u => u.NameAr)
                .ToListAsync();

            var activeAppts = await _db.QualityOfficerAppointments
                .Include(q => q.NewOfficerUser)
                .Where(q => q.AppointmentStatus == "Active" && q.EffectiveToUtc == null)
                .OrderByDescending(q => q.EffectiveFromUtc)
                .ToListAsync();

            var qoRoleAssignments = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId.HasValue)
                .Select(r => new { r.UserId, UnitId = r.OrganizationalUnitId!.Value, r.RevokedAtUtc })
                .ToListAsync();

            var list = new List<QualityOfficerItemDto>();

            foreach (var u in units)
            {
                var appt = activeAppts.FirstOrDefault(q =>
                    q.OrganizationalUnitId == u.Id
                    && q.NewOfficerUser != null
                    && q.NewOfficerUser.IsActive
                    && (!qoRoleAssignments.Any(r => r.UserId == q.NewOfficerUserId && r.UnitId == q.OrganizationalUnitId)
                        || qoRoleAssignments.Any(r => r.UserId == q.NewOfficerUserId && r.UnitId == q.OrganizationalUnitId && r.RevokedAtUtc == null)));

                if (appt != null)
                {
                    list.Add(new QualityOfficerItemDto
                    {
                        AppointmentId = appt.Id,
                        OrganizationalUnitId = u.Id,
                        OrganizationalUnitCode = u.Code,
                        OrganizationalUnitNameAr = u.NameAr,
                        OrganizationalUnitNameEn = u.NameEn,
                        UnitType = u.UnitType,
                        OfficerUserId = appt.NewOfficerUserId,
                        OfficerEmployeeNumber = appt.NewOfficerUser.EmployeeNumber,
                        OfficerFullNameAr = appt.NewOfficerUser.FullNameAr,
                        OfficerFullNameEn = appt.NewOfficerUser.FullNameEn,
                        OfficerEmail = appt.NewOfficerUser.Email,
                        EffectiveFromUtc = appt.EffectiveFromUtc,
                        AppointmentStatus = "Active",
                        Reason = appt.Reason
                    });
                }
                else
                {
                    list.Add(new QualityOfficerItemDto
                    {
                        AppointmentId = Guid.Empty,
                        OrganizationalUnitId = u.Id,
                        OrganizationalUnitCode = u.Code,
                        OrganizationalUnitNameAr = u.NameAr,
                        OrganizationalUnitNameEn = u.NameEn,
                        UnitType = u.UnitType,
                        OfficerUserId = Guid.Empty,
                        OfficerFullNameAr = "غير مكلّف حالياً",
                        OfficerFullNameEn = "Unassigned",
                        OfficerEmail = string.Empty,
                        EffectiveFromUtc = DateTime.MinValue,
                        AppointmentStatus = "Unassigned",
                        Reason = string.Empty
                    });
                }
            }

            return list;
        }

        public async Task<List<AppointmentHistoryDto>> GetAppointmentHistoryAsync(Guid unitId)
        {
            var appts = await _db.QualityOfficerAppointments
                .Include(q => q.PreviousOfficerUser)
                .Include(q => q.NewOfficerUser)
                .Include(q => q.AppointedByUser)
                .Where(q => q.OrganizationalUnitId == unitId)
                .OrderByDescending(q => q.EffectiveFromUtc)
                .ToListAsync();

            return appts.Select(q =>
            {
                List<TaskHandoverItemDto>? handoverItems = null;
                if (!string.IsNullOrEmpty(q.TaskHandoverSummary))
                {
                    try
                    {
                        handoverItems = JsonSerializer.Deserialize<List<TaskHandoverItemDto>>(q.TaskHandoverSummary);
                    }
                    catch
                    {
                        // Fallback gracefully if summary parsing fails
                    }
                }

                return new AppointmentHistoryDto
                {
                    Id = q.Id,
                    OrganizationalUnitId = q.OrganizationalUnitId,
                    PreviousOfficerUserId = q.PreviousOfficerUserId,
                    PreviousOfficerEmployeeNumber = q.PreviousOfficerUser?.EmployeeNumber,
                    PreviousOfficerNameAr = q.PreviousOfficerUser?.FullNameAr,
                    NewOfficerUserId = q.NewOfficerUserId,
                    NewOfficerEmployeeNumber = q.NewOfficerUser.EmployeeNumber,
                    NewOfficerNameAr = q.NewOfficerUser.FullNameAr,
                    AppointedByNameAr = q.AppointedByUser.FullNameAr,
                    AppointmentStatus = q.AppointmentStatus,
                    EffectiveFromUtc = q.EffectiveFromUtc,
                    EffectiveToUtc = q.EffectiveToUtc,
                    Reason = q.Reason,
                    TerminationReason = q.TerminationReason,
                    TaskHandoverSummary = handoverItems
                };
            }).ToList();
        }

        public async Task<List<CandidateUserDto>> GetCandidatesAsync(Guid unitId)
        {
            if (unitId == Guid.Empty)
            {
                throw new ArgumentException("معرف الوحدة التنظيمية غير صالح");
            }

            var unit = await _db.OrganizationalUnits
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == unitId && u.IsActive);

            if (unit == null)
            {
                throw new ArgumentException("الوحدة التنظيمية المحددة غير موجودة أو غير نشطة");
            }

            var activeUsers = await _db.Users
                .AsNoTracking()
                .Where(u => u.IsActive)
                .OrderBy(u => u.FullNameAr)
                .ToListAsync();

            var scannerUserIds = (await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.RevokedAtUtc == null && r.RoleName == AuthService.ReservedScannerServiceRole)
                .Select(r => r.UserId)
                .ToListAsync())
                .ToHashSet();

            var unitQoRoles = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == unitId)
                .Select(r => new { r.UserId, r.RevokedAtUtc })
                .ToListAsync();

            var activeUnitQoUserIds = unitQoRoles
                .Where(r => r.RevokedAtUtc == null)
                .Select(r => r.UserId)
                .ToHashSet();

            var activeUnitAppointments = await _db.QualityOfficerAppointments
                .AsNoTracking()
                .Where(q => q.OrganizationalUnitId == unitId
                    && q.AppointmentStatus == "Active"
                    && q.EffectiveToUtc == null)
                .Select(q => q.NewOfficerUserId)
                .ToListAsync();

            foreach (var officerUserId in activeUnitAppointments)
            {
                var hasRoleRecordsForPair = unitQoRoles.Any(r => r.UserId == officerUserId);
                var hasActiveRoleForPair = unitQoRoles.Any(r => r.UserId == officerUserId && r.RevokedAtUtc == null);
                if (!hasRoleRecordsForPair || hasActiveRoleForPair)
                {
                    activeUnitQoUserIds.Add(officerUserId);
                }
            }

            return activeUsers
                .Where(u => !scannerUserIds.Contains(u.Id) && !activeUnitQoUserIds.Contains(u.Id))
                .Select(u => new CandidateUserDto
                {
                    Id = u.Id,
                    Username = u.Username,
                    EmployeeNumber = u.EmployeeNumber,
                    FullNameAr = u.FullNameAr,
                    FullNameEn = u.FullNameEn,
                    Email = u.Email
                })
                .ToList();
        }

        public async Task<AppointmentHistoryDto> AppointOfficerAsync(AppointOfficerRequest request, Guid appointedByUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, appointedByUserId);

            if (request == null)
            {
                throw new ArgumentException("بيانات طلب التكليف غير صالحة");
            }

            var trimmedReason = request.Reason?.Trim() ?? string.Empty;
            if (trimmedReason.Length < 5)
            {
                throw new ArgumentException("يجب تقديم مبرر رسمي معتمد لقرار التكليف لا يقل عن 5 أحرف");
            }

            var unit = await _db.OrganizationalUnits.FindAsync(request.OrganizationalUnitId);
            if (unit == null || !unit.IsActive)
            {
                throw new ArgumentException("الوحدة التنظيمية المحددة غير موجودة أو غير نشطة");
            }

            var newOfficer = await _db.Users.FindAsync(request.NewOfficerUserId);
            if (newOfficer == null || !newOfficer.IsActive)
            {
                throw new ArgumentException("المستخدم المحدد للتعيين غير موجود أو حسابه معطّل");
            }

            var isScannerServiceAccount = await _db.UserRoleAssignments
                .AsNoTracking()
                .AnyAsync(r => r.UserId == request.NewOfficerUserId
                    && r.RoleName == AuthService.ReservedScannerServiceRole
                    && r.RevokedAtUtc == null);

            if (isScannerServiceAccount)
            {
                throw new ArgumentException("لا يمكن تكليف حساب خدمة الفحص الأمني الآلي بدور مسؤول جودة");
            }

            var appointingUser = await _db.Users.FindAsync(appointedByUserId);
            if (appointingUser == null || !appointingUser.IsActive)
            {
                throw new ArgumentException("المستخدم القائم بالتعيين غير موجود أو غير نشط في النظام");
            }

            SemaphoreSlim? unitLock = null;
            if (!_db.IsRealRelationalDatabase)
            {
                unitLock = InMemoryUnitLocks.GetOrAdd(request.OrganizationalUnitId, _ => new SemaphoreSlim(1, 1));
                await unitLock.WaitAsync();
            }

            try
            {
                await using var tx = await _db.BeginStorageTransactionAsync();

                try
                {
                    await AcquireUnitLockAsync(request.OrganizationalUnitId);

                    var currentActiveList = await _db.QualityOfficerAppointments
                        .Include(q => q.NewOfficerUser)
                        .Where(q => q.OrganizationalUnitId == request.OrganizationalUnitId && q.AppointmentStatus == "Active")
                        .OrderByDescending(q => q.EffectiveFromUtc)
                        .ToListAsync();

                    var existingTargetUserUnitRoles = await _db.UserRoleAssignments
                        .AsNoTracking()
                        .Where(r => r.RoleName == "ROLE_QUALITY_OFFICER"
                            && r.OrganizationalUnitId == request.OrganizationalUnitId
                            && r.UserId == request.NewOfficerUserId)
                        .Select(r => r.RevokedAtUtc)
                        .ToListAsync();

                    var hasActiveTargetUnitRole = existingTargetUserUnitRoles.Any(revokedAt => revokedAt == null);
                    var hasAnyTargetUnitRoleHistory = existingTargetUserUnitRoles.Count > 0;
                    var hasActiveSameUnitAppointment = currentActiveList.Any(q =>
                        q.NewOfficerUserId == request.NewOfficerUserId
                        && q.EffectiveToUtc == null
                        && (!hasAnyTargetUnitRoleHistory || hasActiveTargetUnitRole));

                    if (hasActiveTargetUnitRole || hasActiveSameUnitAppointment)
                    {
                        throw new InvalidOperationException("المستخدم المحدد مكلّف بالفعل كمسؤول جودة نشط في هذه الوحدة التنظيمية");
                    }

                    var now = DateTime.UtcNow;
                    var incomingAt = now.AddTicks(10);
                    Guid? prevOfficerId = null;
                    string? prevOfficerEmpNo = null;
                    string? prevOfficerName = null;

                    var currentActive = currentActiveList.FirstOrDefault();
                    if (currentActive != null)
                    {
                        prevOfficerId = currentActive.NewOfficerUserId;
                        prevOfficerEmpNo = currentActive.NewOfficerUser?.EmployeeNumber;
                        prevOfficerName = currentActive.NewOfficerUser?.FullNameAr;

                        if (currentActive.EffectiveFromUtc >= incomingAt)
                        {
                            incomingAt = currentActive.EffectiveFromUtc.AddTicks(10);
                        }
                    }

                    foreach (var activeAppt in currentActiveList)
                    {
                        activeAppt.AppointmentStatus = "Superceded";
                        activeAppt.EffectiveToUtc = now;
                    }

                    // Soft-revoke any active ROLE_QUALITY_OFFICER assignment on this unit belonging to another user,
                    // preserving assignment history instead of deleting rows.
                    var outgoingOfficerRoles = await _db.UserRoleAssignments
                        .Where(r => r.RoleName == "ROLE_QUALITY_OFFICER"
                            && r.OrganizationalUnitId == request.OrganizationalUnitId
                            && r.UserId != request.NewOfficerUserId
                            && r.RevokedAtUtc == null)
                        .ToListAsync();

                    foreach (var prevRole in outgoingOfficerRoles)
                    {
                        prevRole.RevokedAtUtc = now;
                    }

                    // Flush revocations within the transaction before inserting the new active appointment/role
                    if (currentActiveList.Count > 0 || outgoingOfficerRoles.Count > 0)
                    {
                        await _db.SaveChangesAsync();
                    }

                    // Serialize task handover summary if provided
                    string? handoverJson = null;
                    if (request.TaskHandovers != null && request.TaskHandovers.Count > 0)
                    {
                        handoverJson = JsonSerializer.Serialize(request.TaskHandovers);
                    }

                    // Create new active appointment
                    var newAppt = new QualityOfficerAppointment
                    {
                        OrganizationalUnitId = request.OrganizationalUnitId,
                        PreviousOfficerUserId = prevOfficerId,
                        NewOfficerUserId = request.NewOfficerUserId,
                        AppointedByUserId = appointedByUserId,
                        AppointmentStatus = "Active",
                        EffectiveFromUtc = incomingAt,
                        Reason = trimmedReason,
                        TaskHandoverSummary = handoverJson
                    };

                    _db.QualityOfficerAppointments.Add(newAppt);

                    // Assign role to user for this unit if no active assignment exists
                    var existingRole = await _db.UserRoleAssignments
                        .FirstOrDefaultAsync(r => r.UserId == request.NewOfficerUserId
                                                  && r.RoleName == "ROLE_QUALITY_OFFICER"
                                                  && r.OrganizationalUnitId == request.OrganizationalUnitId
                                                  && r.RevokedAtUtc == null);

                    if (existingRole == null)
                    {
                        _db.UserRoleAssignments.Add(new UserRoleAssignment
                        {
                            UserId = request.NewOfficerUserId,
                            RoleName = "ROLE_QUALITY_OFFICER",
                            OrganizationalUnitId = request.OrganizationalUnitId,
                            AssignedByUserId = appointedByUserId,
                            AssignedAtUtc = incomingAt,
                            RevokedAtUtc = null
                        });
                    }

                    await _db.SaveChangesAsync();
                    if (tx != null) await tx.CommitAsync();

                    return new AppointmentHistoryDto
                    {
                        Id = newAppt.Id,
                        OrganizationalUnitId = newAppt.OrganizationalUnitId,
                        PreviousOfficerUserId = prevOfficerId,
                        PreviousOfficerEmployeeNumber = prevOfficerEmpNo,
                        PreviousOfficerNameAr = prevOfficerName,
                        NewOfficerUserId = newAppt.NewOfficerUserId,
                        NewOfficerEmployeeNumber = newOfficer.EmployeeNumber,
                        NewOfficerNameAr = newOfficer.FullNameAr,
                        AppointedByNameAr = appointingUser.FullNameAr,
                        AppointmentStatus = newAppt.AppointmentStatus,
                        EffectiveFromUtc = newAppt.EffectiveFromUtc,
                        EffectiveToUtc = null,
                        Reason = newAppt.Reason,
                        TerminationReason = null,
                        TaskHandoverSummary = request.TaskHandovers
                    };
                }
                catch
                {
                    if (tx != null) await tx.RollbackAsync();
                    throw;
                }
            }
            finally
            {
                unitLock?.Release();
            }
        }

        public async Task<AppointmentHistoryDto> RemoveOfficerAsync(RemoveOfficerRequest request, Guid removedByUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, removedByUserId);

            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 5)
            {
                throw new ArgumentException("سبب إنهاء التكليف غير صالح أو يقل عن 5 أحرف");
            }

            var unit = await _db.OrganizationalUnits.FindAsync(request.OrganizationalUnitId);
            if (unit == null)
            {
                throw new ArgumentException("الوحدة التنظيمية المحددة غير موجودة");
            }

            var removingUser = await _db.Users.FindAsync(removedByUserId);
            if (removingUser == null)
            {
                throw new ArgumentException("المستخدم القائم بالإزالة غير موجود في النظام");
            }

            SemaphoreSlim? unitLock = null;
            if (!_db.IsRealRelationalDatabase)
            {
                unitLock = InMemoryUnitLocks.GetOrAdd(request.OrganizationalUnitId, _ => new SemaphoreSlim(1, 1));
                await unitLock.WaitAsync();
            }

            try
            {
                // Atomic transaction when running against PostgreSQL
                await using var tx = await _db.BeginStorageTransactionAsync();
                try
                {
                    await AcquireUnitLockAsync(request.OrganizationalUnitId);

                    Guid? activeApptId = null;
                    if (_db.IsRealRelationalDatabase)
                    {
                        var conn = _db.Database.GetDbConnection();
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                            cmd.CommandText = "SELECT id FROM quality_officer_appointments WHERE organizational_unit_id = @unitId AND appointment_status = 'Active' AND effective_to_utc IS NULL FOR UPDATE;";
                            var param = cmd.CreateParameter();
                            param.ParameterName = "@unitId";
                            param.Value = request.OrganizationalUnitId;
                            cmd.Parameters.Add(param);

                            var scalarResult = await cmd.ExecuteScalarAsync();
                            if (scalarResult != null && scalarResult != DBNull.Value)
                            {
                                activeApptId = (Guid)scalarResult;
                            }
                        }
                    }
                    else
                    {
                        activeApptId = await _db.QualityOfficerAppointments
                            .Where(q => q.OrganizationalUnitId == request.OrganizationalUnitId && q.AppointmentStatus == "Active" && q.EffectiveToUtc == null)
                            .Select(q => (Guid?)q.Id)
                            .FirstOrDefaultAsync();
                    }

                    if (!activeApptId.HasValue)
                    {
                        throw new InvalidOperationException("الوحدة التنظيمية غير مكلف بها أي مسؤول جودة حالياً أو تم إنهاء التكليف مسبقاً");
                    }

                    // Load active appointment with related entities
                    var currentActive = await _db.QualityOfficerAppointments
                        .Include(q => q.NewOfficerUser)
                        .Include(q => q.AppointedByUser)
                        .Include(q => q.PreviousOfficerUser)
                        .FirstOrDefaultAsync(q => q.Id == activeApptId.Value);

                    if (currentActive == null)
                    {
                        throw new InvalidOperationException("الوحدة التنظيمية غير مكلف بها أي مسؤول جودة حالياً أو تم إنهاء التكليف مسبقاً");
                    }

                    var now = DateTime.UtcNow;

                    // Terminate active appointment
                    currentActive.AppointmentStatus = "Terminated";
                    currentActive.EffectiveToUtc = now;
                    currentActive.TerminationReason = request.Reason.Trim();
                    // Preserve original appointment Reason and TaskHandoverSummary without alteration

                    // Soft-revoke active matching ROLE_QUALITY_OFFICER for this officer and this unit ONLY,
                    // preserving assignment history instead of deleting rows.
                    var activeOfficerRoles = await _db.UserRoleAssignments
                        .Where(r => r.UserId == currentActive.NewOfficerUserId
                                    && r.RoleName == "ROLE_QUALITY_OFFICER"
                                    && r.OrganizationalUnitId == request.OrganizationalUnitId
                                    && r.RevokedAtUtc == null)
                        .ToListAsync();

                    foreach (var role in activeOfficerRoles)
                    {
                        role.RevokedAtUtc = now;
                    }

                    await _db.SaveChangesAsync();
                    if (tx != null) await tx.CommitAsync();

                    List<TaskHandoverItemDto>? handoverItems = null;
                    if (!string.IsNullOrEmpty(currentActive.TaskHandoverSummary))
                    {
                        try
                        {
                            handoverItems = JsonSerializer.Deserialize<List<TaskHandoverItemDto>>(currentActive.TaskHandoverSummary);
                        }
                        catch
                        {
                            // Fallback gracefully
                        }
                    }

                    return new AppointmentHistoryDto
                    {
                        Id = currentActive.Id,
                        OrganizationalUnitId = currentActive.OrganizationalUnitId,
                        PreviousOfficerUserId = currentActive.PreviousOfficerUserId,
                        PreviousOfficerEmployeeNumber = currentActive.PreviousOfficerUser?.EmployeeNumber,
                        PreviousOfficerNameAr = currentActive.PreviousOfficerUser?.FullNameAr,
                        NewOfficerUserId = currentActive.NewOfficerUserId,
                        NewOfficerEmployeeNumber = currentActive.NewOfficerUser.EmployeeNumber,
                        NewOfficerNameAr = currentActive.NewOfficerUser.FullNameAr,
                        AppointedByNameAr = removingUser.FullNameAr,
                        AppointmentStatus = currentActive.AppointmentStatus,
                        EffectiveFromUtc = currentActive.EffectiveFromUtc,
                        EffectiveToUtc = currentActive.EffectiveToUtc,
                        Reason = currentActive.Reason,
                        TerminationReason = currentActive.TerminationReason,
                        TaskHandoverSummary = handoverItems
                    };
                }
                catch
                {
                    if (tx != null) await tx.RollbackAsync();
                    throw;
                }
            }
            finally
            {
                unitLock?.Release();
            }
        }

        private async Task AcquireUnitLockAsync(Guid unitId)
        {
            if (!_db.IsRealRelationalDatabase)
            {
                return;
            }

            var conn = _db.Database.GetDbConnection();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandText = "SELECT id FROM public.organizational_units WHERE id = @unitId FOR UPDATE;";
            var param = cmd.CreateParameter();
            param.ParameterName = "@unitId";
            param.Value = unitId;
            cmd.Parameters.Add(param);
            await cmd.ExecuteScalarAsync();
        }
    }
}

