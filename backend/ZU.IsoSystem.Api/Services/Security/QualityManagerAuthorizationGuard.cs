using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;

namespace ZU.IsoSystem.Api.Services.Security
{
    public sealed class QualityManagerAuthorizationException : Exception
    {
        public string ErrorCode { get; }
        public QualityManagerAuthorizationException(string errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }
    }

    /// <summary>
    /// Enforces service-layer identity and ROLE_QUALITY_MANAGER authorization against persisted database records
    /// so unauthorized callers cannot bypass controller attributes through direct service invocation.
    /// </summary>
    public static class QualityManagerAuthorizationGuard
    {
        public const string QualityManagerRole = "ROLE_QUALITY_MANAGER";
        public const string V1PilotUnitCode = "HEALTH_CENTER";

        public static async Task EnsureActiveQualityManagerAsync(IsoDbContext db, Guid callerUserId)
        {
            if (callerUserId == Guid.Empty)
            {
                throw new QualityManagerAuthorizationException(
                    "FORBIDDEN_ROLE",
                    "هوية المستخدم المرسل غير صالحة؛ يُشترط وجود مستخدم فعّال يحمل دور مدير الجودة (ROLE_QUALITY_MANAGER).");
            }

            var user = await db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == callerUserId);

            if (user == null || !user.IsActive)
            {
                throw new QualityManagerAuthorizationException(
                    "FORBIDDEN_ROLE",
                    "المستخدم المحدد غير موجود أو حسابه معطّل؛ لا يمكن تنفيذ إجراءات مدير الجودة.");
            }

            var hasQualityManagerRole = await db.UserRoleAssignments
                .AsNoTracking()
                .AnyAsync(r => r.UserId == callerUserId
                    && r.RoleName == QualityManagerRole
                    && r.RevokedAtUtc == null);

            if (!hasQualityManagerRole)
            {
                throw new QualityManagerAuthorizationException(
                    "FORBIDDEN_ROLE",
                    "العملية مقصورة حصراً على مدير الجودة (ROLE_QUALITY_MANAGER) في الإصدار الأول.");
            }
        }
    }
}

