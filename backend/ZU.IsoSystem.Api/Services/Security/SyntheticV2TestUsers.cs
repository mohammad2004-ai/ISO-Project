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
    /// Controlled 30-identity synthetic test fixture for isolated development/test environments ONLY.
    /// Covers Quality Manager, Lead Auditors, Quality Officers, all 16 Zarqa University colleges,
    /// and all other approved operational administrative/service entities.
    /// Strictly blocked from seeding into Production environments.
    /// </summary>
    public static class SyntheticV2TestUsers
    {
        public const int RequiredCount = 30;

        public static IReadOnlyList<SyntheticUserDescriptor> Definitions { get; } = new List<SyntheticUserDescriptor>
        {
            // 1. Quality Manager (1)
            new(Guid.Parse("99000001-0000-4000-8000-000000000001"), "syn.qm.01", "9901", "syn.qm.01@synthetic.test.zu.edu.jo", "مستخدم اختباري - مدير الجودة 01", "Synthetic Quality Manager 01", "ROLE_QUALITY_MANAGER", null),

            // 2-3. Lead Auditors (2)
            new(Guid.Parse("99000001-0000-4000-8000-000000000002"), "syn.la.02", "9902", "syn.la.02@synthetic.test.zu.edu.jo", "مستخدم اختباري - مدقق رئيسي 02", "Synthetic Lead Auditor 02", "ROLE_LEAD_AUDITOR", null),
            new(Guid.Parse("99000001-0000-4000-8000-000000000003"), "syn.la.03", "9903", "syn.la.03@synthetic.test.zu.edu.jo", "مستخدم اختباري - مدقق رئيسي 03", "Synthetic Lead Auditor 03", "ROLE_LEAD_AUDITOR", null),

            // 4-6. Quality Officers (3)
            new(Guid.Parse("99000001-0000-4000-8000-000000000004"), "syn.qo.04", "9904", "syn.qo.04@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة المركز الصحي 04", "Synthetic Quality Officer HC 04", "ROLE_QUALITY_OFFICER", "HEALTH_CENTER"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000005"), "syn.qo.05", "9905", "syn.qo.05@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة تكنولوجيا المعلومات 05", "Synthetic Quality Officer IT 05", "ROLE_QUALITY_OFFICER", "FAC_IT"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000006"), "syn.qo.06", "9906", "syn.qo.06@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة المكتبة 06", "Synthetic Quality Officer Library 06", "ROLE_QUALITY_OFFICER", "LIBRARY"),

            // 7. Health Center Unit Representative (1) — uses ROLE_UNIT_REPRESENTATIVE to avoid colliding with V1 single-active ROLE_HEALTH_CENTER_REP
            new(Guid.Parse("99000001-0000-4000-8000-000000000007"), "syn.rep.hc.07", "9907", "syn.rep.hc.07@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل المركز الصحي 07", "Synthetic Health Center Rep 07", "ROLE_UNIT_REPRESENTATIVE", "HEALTH_CENTER"),

            // 8-23. All 16 Official Zarqa University College Representatives (16)
            new(Guid.Parse("99000001-0000-4000-8000-000000000008"), "syn.rep.sharia.08", "9908", "syn.rep.sharia.08@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الشريعة 08", "Synthetic Sharia Rep 08", "ROLE_UNIT_REPRESENTATIVE", "FAC_SHARIA"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000009"), "syn.rep.arts.09", "9909", "syn.rep.arts.09@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الآداب 09", "Synthetic Arts Rep 09", "ROLE_UNIT_REPRESENTATIVE", "FAC_ARTS"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000010"), "syn.rep.econ.10", "9910", "syn.rep.econ.10@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الاقتصاد والعلوم الإدارية 10", "Synthetic Econ & Admin Rep 10", "ROLE_UNIT_REPRESENTATIVE", "FAC_ECON_ADMIN"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000011"), "syn.rep.edu.11", "9911", "syn.rep.edu.11@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية العلوم التربوية 11", "Synthetic Education Rep 11", "ROLE_UNIT_REPRESENTATIVE", "FAC_EDU"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000012"), "syn.rep.law.12", "9912", "syn.rep.law.12@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الحقوق 12", "Synthetic Law Rep 12", "ROLE_UNIT_REPRESENTATIVE", "FAC_LAW"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000013"), "syn.rep.design.13", "9913", "syn.rep.design.13@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الفنون والتصميم 13", "Synthetic Arts & Design Rep 13", "ROLE_UNIT_REPRESENTATIVE", "FAC_ARTS_DESIGN"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000014"), "syn.rep.media.14", "9914", "syn.rep.media.14@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الإعلام 14", "Synthetic Media Rep 14", "ROLE_UNIT_REPRESENTATIVE", "FAC_MEDIA"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000015"), "syn.rep.dent.15", "9915", "syn.rep.dent.15@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية طب الأسنان 15", "Synthetic Dentistry Rep 15", "ROLE_UNIT_REPRESENTATIVE", "FAC_DENTISTRY"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000016"), "syn.rep.pharm.16", "9916", "syn.rep.pharm.16@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الصيدلة 16", "Synthetic Pharmacy Rep 16", "ROLE_UNIT_REPRESENTATIVE", "FAC_PHARMACY"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000017"), "syn.rep.nurs.17", "9917", "syn.rep.nurs.17@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية التمريض 17", "Synthetic Nursing Rep 17", "ROLE_UNIT_REPRESENTATIVE", "FAC_NURSING"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000018"), "syn.rep.allied.18", "9918", "syn.rep.allied.18@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية العلوم الطبية المساندة 18", "Synthetic Allied Medical Rep 18", "ROLE_UNIT_REPRESENTATIVE", "FAC_ALLIED_MEDICAL"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000019"), "syn.rep.sci.19", "9919", "syn.rep.sci.19@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية العلوم 19", "Synthetic Science Rep 19", "ROLE_UNIT_REPRESENTATIVE", "FAC_SCIENCE"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000020"), "syn.rep.it.20", "9920", "syn.rep.it.20@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية تكنولوجيا المعلومات 20", "Synthetic IT Rep 20", "ROLE_UNIT_REPRESENTATIVE", "FAC_IT"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000021"), "syn.rep.eng.21", "9921", "syn.rep.eng.21@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الهندسة التكنولوجية 21", "Synthetic Tech Eng Rep 21", "ROLE_UNIT_REPRESENTATIVE", "FAC_TECH_ENG"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000022"), "syn.rep.grad.22", "9922", "syn.rep.grad.22@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل كلية الدراسات العليا 22", "Synthetic Graduate Studies Rep 22", "ROLE_UNIT_REPRESENTATIVE", "FAC_GRADUATE_STUDIES"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000023"), "syn.rep.tech.23", "9923", "syn.rep.tech.23@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل الكلية التقنية 23", "Synthetic Technical College Rep 23", "ROLE_UNIT_REPRESENTATIVE", "FAC_TECHNICAL_COLLEGE"),

            // 24-29. Administrative & Service Entity Representatives (6)
            new(Guid.Parse("99000001-0000-4000-8000-000000000024"), "syn.rep.lib.24", "9924", "syn.rep.lib.24@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل المكتبة المركزية 24", "Synthetic Library Rep 24", "ROLE_UNIT_REPRESENTATIVE", "LIBRARY"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000025"), "syn.rep.cc.25", "9925", "syn.rep.cc.25@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل مركز الحاسوب 25", "Synthetic Computer Center Rep 25", "ROLE_UNIT_REPRESENTATIVE", "COMPUTER_CENTER"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000026"), "syn.rep.adm.26", "9926", "syn.rep.adm.26@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل القبول والتسجيل 26", "Synthetic Admissions Rep 26", "ROLE_UNIT_REPRESENTATIVE", "ADMISSIONS_REGISTRATION"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000027"), "syn.rep.prc.27", "9927", "syn.rep.prc.27@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل المشتريات واللوازم 27", "Synthetic Procurement Rep 27", "ROLE_UNIT_REPRESENTATIVE", "PROCUREMENT"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000028"), "syn.rep.res.28", "9928", "syn.rep.res.28@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل البحث العلمي 28", "Synthetic Scientific Research Rep 28", "ROLE_UNIT_REPRESENTATIVE", "SCIENTIFIC_RESEARCH"),
            new(Guid.Parse("99000001-0000-4000-8000-000000000029"), "syn.rep.diw.29", "9929", "syn.rep.diw.29@synthetic.test.zu.edu.jo", "مستخدم اختباري - ممثل ديوان الرئاسة 29", "Synthetic Presidency Diwan Rep 29", "ROLE_UNIT_REPRESENTATIVE", "PRESIDENCY_DIWAN"),

            // 30. Additional Quality Officer for Engineering (1) -> Total = 30
            new(Guid.Parse("99000001-0000-4000-8000-000000000030"), "syn.qo.eng.30", "9930", "syn.qo.eng.30@synthetic.test.zu.edu.jo", "مستخدم اختباري - ضابط جودة الهندسة التكنولوجية 30", "Synthetic Quality Officer Tech Eng 30", "ROLE_QUALITY_OFFICER", "FAC_TECH_ENG")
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

            return await SeedDefinitionsAsync(db, environment, Definitions, passwordHash, cancellationToken);
        }

        internal static async Task<int> SeedDefinitionsAsync(
            IsoDbContext db,
            IHostEnvironment environment,
            IReadOnlyList<SyntheticUserDescriptor> definitions,
            string passwordHash,
            CancellationToken cancellationToken = default)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION: Synthetic test identities must never be seeded into a Production environment.");
            }

            var unitsByCode = (await db.OrganizationalUnits.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(u => u.Code, StringComparer.OrdinalIgnoreCase);

            var existingUsers = (await db.Users.AsNoTracking().ToListAsync(cancellationToken))
                .Select(u => u.Id)
                .ToHashSet();

            var existingAssignments = (await db.UserRoleAssignments.AsNoTracking()
                    .Where(r => r.RevokedAtUtc == null)
                    .ToListAsync(cancellationToken))
                .Select(r => (r.UserId, r.RoleName.ToUpperInvariant(), r.OrganizationalUnitId))
                .ToHashSet();

            var inserted = 0;
            var assignmentsInserted = 0;
            foreach (var def in definitions)
            {
                Guid? unitId = null;
                if (!string.IsNullOrWhiteSpace(def.UnitCode))
                {
                    if (!unitsByCode.TryGetValue(def.UnitCode.Trim(), out var unit))
                    {
                        throw new InvalidOperationException(
                            $"SYNTHETIC_SEED_INVALID_UNIT: Organizational unit '{def.UnitCode}' referenced by synthetic user '{def.Username}' ({def.EmployeeNumber}) does not exist.");
                    }
                    unitId = unit.Id;
                }

                if (!existingUsers.Contains(def.UserId))
                {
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
                    inserted++;
                }

                var assignmentKey = (def.UserId, def.RoleName.ToUpperInvariant(), unitId);
                if (!existingAssignments.Contains(assignmentKey))
                {
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = def.UserId,
                        RoleName = def.RoleName,
                        OrganizationalUnitId = unitId,
                        AssignedAtUtc = DateTime.UtcNow
                    });
                    existingAssignments.Add(assignmentKey);
                    assignmentsInserted++;
                }
            }

            if (inserted > 0 || assignmentsInserted > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return inserted;
        }
    }
}
