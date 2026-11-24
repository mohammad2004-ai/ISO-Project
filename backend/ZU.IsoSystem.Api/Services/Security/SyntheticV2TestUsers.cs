using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Services.Security
{
    public sealed record SyntheticUserDescriptor(
        Guid UserId,
        string Username,
        string EmployeeNumber,
        string Email,
        string FullNameAr,
        string FullNameEn,
        string RoleName,
        string? UnitCode);

    /// <summary>
    /// Controlled 15-identity synthetic test fixture for isolated development/test environments ONLY.
    /// Strictly blocked from seeding into Production environments.
    /// </summary>
    public static class SyntheticV2TestUsers
    {
        public const int RequiredCount = 15;

        public static IReadOnlyList<SyntheticUserDescriptor> Definitions { get; } = new List<SyntheticUserDescriptor>
        {
            new(Guid.Parse("99000001-0000-4000-8000-000000000001"), "syn.qm.01", "9901", "syn.qm.01@synthetic.test.zu.edu.jo", "مستخدم اختباري - مدير الجودة 01", "Synthetic Quality Manager 01", "ROLE_QUALITY_MANAGER", null),
            new(Guid.Parse("99000001-0000-4000-8000-000000000002"), "syn.la.02", "9902", "syn.la.02@synthetic.test.zu.edu.jo", "مستخدم اختباري - مدقق رئيسي 02", "Synthetic Lead Auditor 02", "ROLE_LEAD_AUDITOR", null),
            new(Guid.Parse("99000001-0000-4000-8000-000000000003"), "syn.la.03", "9903", "syn.la.03@synthetic.test.zu.edu.jo", "مستخدم اختباري - مدقق رئيسي 03", "Synthetic Lead Auditor 03", "ROLE_LEAD_AUDITOR", null),
            new(Guid.Parse("99000001-0000-4000-8000-000000000004"), "syn.qo.04", "9904", "syn.qo.04@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة 04", "Synthetic Quality Officer 04", "ROLE_QUALITY_OFFICER", "HEALTH_CENTER"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000005"), "syn.qo.05", "9905", "syn.qo.05@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة 05", "Synthetic Quality Officer 05", "ROLE_QUALITY_OFFICER", "COLLEGES"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000006"), "syn.qo.06", "9906", "syn.qo.06@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة 06", "Synthetic Quality Officer 06", "ROLE_QUALITY_OFFICER", "LIBRARY"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000007"), "syn.qo.07", "9907", "syn.qo.07@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة 07", "Synthetic Quality Officer 07", "ROLE_QUALITY_OFFICER", "COMPUTER_CENTER"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000008"), "syn.hcrep.08", "9908", "syn.hcrep.08@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل المركز الصحي 08", "Synthetic Health Center Rep 08", "ROLE_HEALTH_CENTER_REP", "HEALTH_CENTER"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000009"), "syn.rep.col.09", "9909", "syn.rep.col.09@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل الكليات 09", "Synthetic Colleges Rep 09", "ROLE_UNIT_REPRESENTATIVE", "COLLEGES"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000010"), "syn.rep.lib.10", "9910", "syn.rep.lib.10@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل المكتبة 10", "Synthetic Library Rep 10", "ROLE_UNIT_REPRESENTATIVE", "LIBRARY"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000011"), "syn.rep.cc.11", "9911", "syn.rep.cc.11@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل مركز الحاسوب 11", "Synthetic Computer Center Rep 11", "ROLE_UNIT_REPRESENTATIVE", "COMPUTER_CENTER"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000012"), "syn.rep.adm.12", "9912", "syn.rep.adm.12@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل القبول والتسجيل 12", "Synthetic Admissions Rep 12", "ROLE_UNIT_REPRESENTATIVE", "ADMISSIONS_REGISTRATION"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000013"), "syn.rep.prc.13", "9913", "syn.rep.prc.13@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل المشتريات 13", "Synthetic Procurement Rep 13", "ROLE_UNIT_REPRESENTATIVE", "PROCUREMENT"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000014"), "syn.rep.res.14", "9914", "syn.rep.res.14@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل البحث العلمي 14", "Synthetic Scientific Research Rep 14", "ROLE_UNIT_REPRESENTATIVE", "SCIENTIFIC_RESEARCH"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000015"), "syn.rep.diw.15", "9915", "syn.rep.diw.15@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل ديوان الرئاسة 15", "Synthetic Presidency Diwan Rep 15", "ROLE_UNIT_REPRESENTATIVE", "PRESIDENCY_DIWAN")
        };

        public static async Task<int> SeedIntoIsolatedEnvironmentAsync(
            IsoDbContext db,
            IHostEnvironment environment,
            string passwordHash,
            CancellationToken cancellationToken = default)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION: Synthetic test identities must never be seeded into a Production environment.");
            }

            if (Definitions.Count != RequiredCount)
            {
                throw new InvalidOperationException($"Expected exactly {RequiredCount} synthetic users, found {Definitions.Count}.");
            }

            var unitsByCode = (await db.OrganizationalUnits.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(u => u.Code, StringComparer.OrdinalIgnoreCase);

            var existingUsers = (await db.Users.AsNoTracking().ToListAsync(cancellationToken))
                .Select(u => u.Id)
                .ToHashSet();

            var inserted = 0;
            foreach (var def in Definitions)
            {
                if (existingUsers.Contains(def.UserId)) continue;

                Guid? unitId = null;
                if (!string.IsNullOrWhiteSpace(def.UnitCode) && unitsByCode.TryGetValue(def.UnitCode, out var unit))
                {
                    unitId = unit.Id;
                }

                db.Users.Add(new User
                {
                    Id = def.UserId,
                    Username = def.Username,
                    Email = def.Email,
                    EmployeeNumber = def.EmployeeNumber,
                    FullNameAr = def.FullNameAr,
                    FullNameEn = def.FullNameEn,
                    PasswordHash = passwordHash,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });

                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = def.UserId,
                    RoleName = def.RoleName,
                    OrganizationalUnitId = unitId,
                    AssignedAtUtc = DateTime.UtcNow
                });

                inserted++;
            }

            if (inserted > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return inserted;
        }
    }
}
