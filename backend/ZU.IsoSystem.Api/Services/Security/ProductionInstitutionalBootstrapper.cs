using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;

namespace ZU.IsoSystem.Api.Services.Security
{
    public sealed record ProductionEmployeeRecord(
        Guid UserId,
        string Username,
        string EmployeeNumber,
        string Email,
        string FullNameAr,
        string FullNameEn,
        string? RoleName,
        string? UnitCode);

    /// <summary>
    /// Explicit, idempotent institutional directory and ISO baseline bootstrapper for Production Native JSON Storage.
    /// Invoked ONLY via explicit administrative CLI command (--init-production-db), never implicitly at runtime.
    /// </summary>
    public static class ProductionInstitutionalBootstrapper
    {
        public static readonly Guid PresidencyUnitId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public static readonly Guid DeanQualityUnitId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        public static readonly Guid FacultyItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        public static readonly Guid FacultyNursingUnitId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        public static readonly Guid FacultyPharmacyUnitId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        public static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        public static readonly Guid QmUserId = Guid.Parse("a1000001-0000-4000-8000-000000000001");
        public static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        public static readonly Guid Iso21001StandardId = Guid.Parse("88888888-9999-9999-9999-999999999999");
        public static readonly Guid Iso9001Clause41Id = Guid.Parse("11111111-3333-4444-5555-000000000001");
        public static readonly Guid Iso9001Clause52Id = Guid.Parse("11111111-3333-4444-5555-000000000002");
        public static readonly Guid Iso9001Req41AId = Guid.Parse("22222222-3333-4444-5555-000000000001");
        public static readonly Guid Iso9001Req52AId = Guid.Parse("22222222-3333-4444-5555-000000000002");
        public static readonly Guid ActiveCycleId = Guid.Parse("88888888-8888-8888-8888-888888888888");

        public static IReadOnlyList<ProductionEmployeeRecord> EmployeeDirectory { get; } = new List<ProductionEmployeeRecord>
        {
            // Quality Management & Lead Auditors
            new(QmUserId, "qm.zu", "41082", "qm@zu.edu.jo", "د. أحمد محمد الزعبي", "Dr. Ahmad Mohammad Al-Zoubi", QualityManagerAuthorizationGuard.QualityManagerRole, null),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000002"), "auditor.lead", "42015", "s.qudah@zu.edu.jo", "أ. سارة علي القضاة", "Sara Ali Al-Qudah", "ROLE_LEAD_AUDITOR", null),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000003"), "auditor.tariq", "42016", "t.hasan@zu.edu.jo", "د. طارق محمود الحسن", "Dr. Tariq Mahmoud Al-Hasan", "ROLE_LEAD_AUDITOR", null),

            // Quality Officers
            new(Guid.Parse("a1000001-0000-4000-8000-000000000004"), "qo.it", "43108", "k.haddad@zu.edu.jo", "م. خالد سامي حداد", "Eng. Khaled Sami Haddad", "ROLE_QUALITY_OFFICER", "FAC_IT"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000005"), "qo.hc", "43109", "l.mansour@zu.edu.jo", "د. ليلى يوسف المنصور", "Dr. Layla Yousef Al-Mansour", "ROLE_QUALITY_OFFICER", "HEALTH_CENTER"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000006"), "qo.lib", "43110", "r.abdullah@zu.edu.jo", "أ. ريم حسن العبدالله", "Reem Hasan Al-Abdullah", "ROLE_QUALITY_OFFICER", "LIBRARY"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000007"), "qo.eng", "43111", "o.khasawneh@zu.edu.jo", "م. عمر فايز الخصاونة", "Eng. Omar Fayez Al-Khasawneh", "ROLE_QUALITY_OFFICER", "FAC_TECH_ENG"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000008"), "samer.khaled", "48920", "s.khaled@zu.edu.jo", "أ. سامر خالد العلي", "Samer Khaled Al-Ali", null, null),

            // All 23 Operational Entity Representatives (16 Colleges + Health Center + 6 Administrative/Service Entities)
            new(Guid.Parse("a1000001-0000-4000-8000-000000000101"), "rep.hc", "50101", "hc.rep@zu.edu.jo", "د. هدى سالم الرواشدة - ممثل المركز الصحي", "Dr. Huda Salem Al-Rawashdeh - Health Center Rep", "ROLE_UNIT_REPRESENTATIVE", "HEALTH_CENTER"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000102"), "rep.sharia", "50102", "sharia.rep@zu.edu.jo", "د. عبد الرحمن أحمد بني حمد - ممثل كلية الشريعة", "Dr. Abdulrahman Bani Hamad - Sharia Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_SHARIA"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000103"), "rep.arts", "50103", "arts.rep@zu.edu.jo", "د. نوال إبراهيم المجالي - ممثل كلية الآداب", "Dr. Nawal Al-Majali - Arts Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_ARTS"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000104"), "rep.econ", "50104", "econ.rep@zu.edu.jo", "د. مهند عيسى الطراونة - ممثل كلية الاقتصاد والعلوم الإدارية", "Dr. Muhannad Al-Tarawneh - Econ & Admin Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_ECON_ADMIN"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000105"), "rep.edu", "50105", "edu.rep@zu.edu.jo", "د. ختام محمد العتوم - ممثل كلية العلوم التربوية", "Dr. Khitam Al-Otoum - Education Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_EDU"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000106"), "rep.law", "50106", "law.rep@zu.edu.jo", "د. بلال عدنان المومني - ممثل كلية الحقوق", "Dr. Bilal Al-Momani - Law Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_LAW"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000107"), "rep.design", "50107", "design.rep@zu.edu.jo", "أ. دانا سمير أبو غوش - ممثل كلية الفنون والتصميم", "Dana Abu Ghosh - Arts & Design Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_ARTS_DESIGN"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000108"), "rep.media", "50108", "media.rep@zu.edu.jo", "د. وائل ناصر الشطناوي - ممثل كلية الإعلام", "Dr. Wael Al-Shatnawi - Media Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_MEDIA"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000109"), "rep.dentistry", "50109", "dentistry.rep@zu.edu.jo", "د. رامي خليل عودة - ممثل كلية طب الأسنان", "Dr. Rami Odeh - Dentistry Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_DENTISTRY"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000110"), "rep.pharmacy", "50110", "pharmacy.rep@zu.edu.jo", "د. ميسون زياد الخطيب - ممثل كلية الصيدلة", "Dr. Maysoon Al-Khatib - Pharmacy Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_PHARMACY"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000111"), "rep.nursing", "50111", "nursing.rep@zu.edu.jo", "د. إيمان فؤاد الحياري - ممثل كلية التمريض", "Dr. Iman Al-Hiyari - Nursing Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_NURSING"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000112"), "rep.allied", "50112", "allied.rep@zu.edu.jo", "د. حسام الدين الشلبي - ممثل كلية العلوم الطبية المساندة", "Dr. Husam Al-Shalabi - Allied Medical Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_ALLIED_MEDICAL"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000113"), "rep.science", "50113", "science.rep@zu.edu.jo", "د. باسم كامل جرادات - ممثل كلية العلوم", "Dr. Basem Jaradat - Science Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_SCIENCE"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000114"), "rep.it", "50114", "it.rep@zu.edu.jo", "د. معاذ غالب الزغول - ممثل كلية تكنولوجيا المعلومات", "Dr. Moath Al-Zghoul - IT Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_IT"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000115"), "rep.eng", "50115", "eng.rep@zu.edu.jo", "م. زيد تيسير أبو زيد - ممثل كلية الهندسة التكنولوجية", "Eng. Zaid Abu Zaid - Tech Eng Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_TECH_ENG"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000116"), "rep.grad", "50116", "grad.rep@zu.edu.jo", "د. سناء علي العواملة - ممثل كلية الدراسات العليا", "Dr. Sanaa Al-Awamleh - Graduate Studies Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_GRADUATE_STUDIES"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000117"), "rep.tech", "50117", "tech.rep@zu.edu.jo", "م. أحمد عطا الله الدلابيح - ممثل الكلية التقنية", "Eng. Ahmad Al-Dalabih - Technical College Rep", "ROLE_UNIT_REPRESENTATIVE", "FAC_TECHNICAL_COLLEGE"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000118"), "rep.library", "50118", "library.rep@zu.edu.jo", "أ. منى رشيد الكيلاني - ممثل المكتبة المركزية", "Muna Al-Kilani - Central Library Rep", "ROLE_UNIT_REPRESENTATIVE", "LIBRARY"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000119"), "rep.cc", "50119", "cc.rep@zu.edu.jo", "م. يزن مروان الصمادي - ممثل مركز الحاسوب", "Eng. Yazan Al-Smadi - Computer Center Rep", "ROLE_UNIT_REPRESENTATIVE", "COMPUTER_CENTER"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000120"), "rep.admissions", "50120", "admissions.rep@zu.edu.jo", "أ. علاء الدين العساف - ممثل القبول والتسجيل", "Alaa Al-Assaf - Admissions & Registration Rep", "ROLE_UNIT_REPRESENTATIVE", "ADMISSIONS_REGISTRATION"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000121"), "rep.procurement", "50121", "procurement.rep@zu.edu.jo", "أ. محمد نور البشابشة - ممثل المشتريات واللوازم", "Mohammad Al-Bashabsheh - Procurement Rep", "ROLE_UNIT_REPRESENTATIVE", "PROCUREMENT"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000122"), "rep.research", "50122", "research.rep@zu.edu.jo", "د. فادي ماجد النسور - ممثل البحث العلمي", "Dr. Fadi Al-Nsour - Scientific Research Rep", "ROLE_UNIT_REPRESENTATIVE", "SCIENTIFIC_RESEARCH"),
            new(Guid.Parse("a1000001-0000-4000-8000-000000000123"), "rep.diwan", "50123", "diwan.rep@zu.edu.jo", "أ. رائد حسين أبو عودة - ممثل ديوان الرئاسة", "Raed Abu Odeh - Presidency Diwan Rep", "ROLE_UNIT_REPRESENTATIVE", "PRESIDENCY_DIWAN")
        };

        public static async Task<(int UnitsAdded, int UsersAdded, bool CatalogueActivated)> BootstrapAsync(
            IsoDbContext db,
            IPasswordHasher<User> passwordHasher,
            string initialPassword,
            IV2CatalogueImportService? v2Importer,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(initialPassword) || initialPassword.Length < 10)
            {
                throw new InvalidOperationException("Initial production bootstrap password must be at least 10 characters.");
            }

            var now = DateTime.UtcNow;
            var unitsAdded = 0;

            var coreUnits = new List<OrganizationalUnit>
            {
                new() { Id = PresidencyUnitId, Code = "PRESIDENCY", NameAr = "رئاسة الجامعة", NameEn = "University Presidency", UnitType = "Presidency", ParentUnitId = null, IsActive = true, CreatedAtUtc = now },
                new() { Id = DeanQualityUnitId, Code = "DEAN_QUALITY", NameAr = "عمادة التطوير الأكاديمي وضمان الجودة", NameEn = "Deanship of Academic Development & Quality Assurance", UnitType = "Administrative", ParentUnitId = PresidencyUnitId, IsActive = true, CreatedAtUtc = now },
                new() { Id = FacultyItUnitId, Code = "FAC_IT", NameAr = "كلية تكنولوجيا المعلومات", NameEn = "Faculty of Information Technology", UnitType = "Faculty", ParentUnitId = PresidencyUnitId, IsActive = true, CreatedAtUtc = now },
                new() { Id = FacultyNursingUnitId, Code = "FAC_NURSING", NameAr = "كلية التمريض", NameEn = "Faculty of Nursing", UnitType = "Faculty", ParentUnitId = PresidencyUnitId, IsActive = true, CreatedAtUtc = now },
                new() { Id = FacultyPharmacyUnitId, Code = "FAC_PHARMACY", NameAr = "كلية الصيدلة", NameEn = "Faculty of Pharmacy", UnitType = "Faculty", ParentUnitId = PresidencyUnitId, IsActive = true, CreatedAtUtc = now },
                new() { Id = HealthCenterUnitId, Code = "HEALTH_CENTER", NameAr = "المركز الصحي", NameEn = "Health Center", UnitType = "Administrative", ParentUnitId = PresidencyUnitId, IsActive = true, CreatedAtUtc = now }
            };

            var existingUnitCodes = (await db.OrganizationalUnits.AsNoTracking().Select(u => u.Code).ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var unit in coreUnits.Concat(EntityScopeResolver.CreateAllMissingV2Units(PresidencyUnitId, now)))
            {
                if (!existingUnitCodes.Contains(unit.Code))
                {
                    db.OrganizationalUnits.Add(unit);
                    existingUnitCodes.Add(unit.Code);
                    unitsAdded++;
                }
            }

            if (unitsAdded > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            var unitsByCode = (await db.OrganizationalUnits.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(u => u.Code, StringComparer.OrdinalIgnoreCase);

            var existingUsersByEmp = (await db.Users.AsNoTracking()
                .Where(u => !string.IsNullOrWhiteSpace(u.EmployeeNumber))
                .ToListAsync(cancellationToken))
                .ToDictionary(u => u.EmployeeNumber!, StringComparer.OrdinalIgnoreCase);

            var existingRoles = await db.UserRoleAssignments.AsNoTracking()
                .Where(r => r.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            var usersAdded = 0;
            foreach (var emp in EmployeeDirectory)
            {
                Guid userId;
                if (!existingUsersByEmp.TryGetValue(emp.EmployeeNumber, out var existingUser))
                {
                    var newUser = new User
                    {
                        Id = emp.UserId,
                        Username = emp.Username,
                        EmployeeNumber = emp.EmployeeNumber,
                        Email = emp.Email,
                        FullNameAr = emp.FullNameAr,
                        FullNameEn = emp.FullNameEn,
                        IsActive = true,
                        CreatedAtUtc = now
                    };
                    newUser.PasswordHash = passwordHasher.HashPassword(newUser, initialPassword);
                    db.Users.Add(newUser);
                    userId = newUser.Id;
                    usersAdded++;
                }
                else
                {
                    userId = existingUser.Id;
                }

                Guid? unitId = null;
                if (!string.IsNullOrWhiteSpace(emp.UnitCode) && unitsByCode.TryGetValue(emp.UnitCode, out var unit))
                {
                    unitId = unit.Id;
                }

                if (!string.IsNullOrWhiteSpace(emp.RoleName) &&
                    !existingRoles.Any(r => r.UserId == userId && r.RoleName == emp.RoleName && r.OrganizationalUnitId == unitId))
                {
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        RoleName = emp.RoleName,
                        OrganizationalUnitId = unitId,
                        AssignedAtUtc = now,
                        AssignedByUserId = QmUserId
                    });
                }

                if (emp.RoleName == "ROLE_QUALITY_OFFICER" && unitId.HasValue &&
                    !await db.QualityOfficerAppointments.AnyAsync(a => a.OrganizationalUnitId == unitId.Value && a.AppointmentStatus == "Active", cancellationToken))
                {
                    db.QualityOfficerAppointments.Add(new QualityOfficerAppointment
                    {
                        Id = Guid.NewGuid(),
                        OrganizationalUnitId = unitId.Value,
                        PreviousOfficerUserId = null,
                        NewOfficerUserId = userId,
                        AppointedByUserId = QmUserId,
                        AppointmentStatus = "Active",
                        EffectiveFromUtc = now,
                        Reason = $"تعيين ضابط جودة معتمد ({emp.UnitCode})",
                        CreatedAtUtc = now
                    });
                }
            }

            if (await db.IsoStandards.FindAsync(new object[] { Iso9001StandardId }, cancellationToken) == null)
            {
                db.IsoStandards.Add(new IsoStandard
                {
                    Id = Iso9001StandardId,
                    Code = "ISO_9001_2015",
                    TitleAr = "نظام إدارة الجودة ISO 9001:2015",
                    TitleEn = "Quality Management System ISO 9001:2015",
                    VersionYear = 2015,
                    IsActive = true
                });
            }

            if (await db.IsoStandards.FindAsync(new object[] { Iso21001StandardId }, cancellationToken) == null)
            {
                db.IsoStandards.Add(new IsoStandard
                {
                    Id = Iso21001StandardId,
                    Code = "ISO_21001_2025",
                    TitleAr = "نظام إدارة المؤسسات التعليمية ISO 21001:2025",
                    TitleEn = "Educational Organizations Management System ISO 21001:2025",
                    VersionYear = 2025,
                    IsActive = true
                });
            }

            if (await db.IsoClauses.FindAsync(new object[] { Iso9001Clause41Id }, cancellationToken) == null)
            {
                db.IsoClauses.Add(new IsoClause { Id = Iso9001Clause41Id, IsoStandardId = Iso9001StandardId, ClauseNumber = "4.1", TitleAr = "فهم المؤسسة وسياقها", TitleEn = "Understanding the organization and its context", ParentClauseId = null });
            }

            if (await db.IsoRequirements.FindAsync(new object[] { Iso9001Req41AId }, cancellationToken) == null)
            {
                db.IsoRequirements.Add(new IsoRequirement { Id = Iso9001Req41AId, IsoClauseId = Iso9001Clause41Id, RequirementCode = "REQ-9001-4.1-A", DescriptionAr = "تحديد القضايا الخارجية والداخلية ذات الصلة بالغرض والتوجه الاستراتيجي", DescriptionEn = "Determine external and internal issues relevant to purpose and strategic direction", IsMandatory = true, DefaultEvidenceGuidance = "وثيقة تحليل السياق المؤسسي المعتمدة" });
            }

            if (await db.IsoClauses.FindAsync(new object[] { Iso9001Clause52Id }, cancellationToken) == null)
            {
                db.IsoClauses.Add(new IsoClause { Id = Iso9001Clause52Id, IsoStandardId = Iso9001StandardId, ClauseNumber = "5.2", TitleAr = "سياسة الجودة", TitleEn = "Quality Policy", ParentClauseId = null });
            }

            if (await db.IsoRequirements.FindAsync(new object[] { Iso9001Req52AId }, cancellationToken) == null)
            {
                db.IsoRequirements.Add(new IsoRequirement { Id = Iso9001Req52AId, IsoClauseId = Iso9001Clause52Id, RequirementCode = "REQ-9001-5.2-A", DescriptionAr = "إقرار سياسة الجودة وتعميمها وفهمها وتطبيقها داخل الوحدة", DescriptionEn = "Establish, communicate, and apply the quality policy within the unit", IsMandatory = true, DefaultEvidenceGuidance = "وثيقة سياسة الجودة المعتمدة وتعميمها" });
            }

            if (await db.AuditCycles.FindAsync(new object[] { ActiveCycleId }, cancellationToken) == null)
            {
                db.AuditCycles.Add(new AuditCycle
                {
                    Id = ActiveCycleId,
                    Code = "CYCLE-2025-2026",
                    NameAr = "دورة التدقيق الداخلي 2025-2026",
                    NameEn = "Internal Audit Cycle 2025-2026",
                    StartDate = new DateTime(2025, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 8, 31, 23, 59, 59, DateTimeKind.Utc),
                    IsActive = true,
                    CreatedAtUtc = now
                });
            }

            await db.SaveChangesAsync(cancellationToken);

            var catalogueActivated = false;
            var v2ChecklistExists = await db.InstitutionalChecklists.AsNoTracking()
                .AnyAsync(c => c.ChecklistCode == V2CatalogueImportService.TargetChecklistCode
                    && c.Version == V2CatalogueImportService.TargetVersion
                    && c.IsActive, cancellationToken);

            if (!v2ChecklistExists && v2Importer != null)
            {
                var dryRun = await v2Importer.RunDryRunAsync(null, cancellationToken);
                if (dryRun.SourceValidationPassed && dryRun.ActivationGatePassed)
                {
                    await v2Importer.ExecuteApprovedImportAndActivationAsync(
                        new V2CatalogueImportApprovalRequest
                        {
                            ExplicitlyApproved = true,
                            ExpectedDryRunFingerprint = dryRun.DryRunFingerprint,
                            ApprovingUserId = QmUserId
                        },
                        cancellationToken);
                    catalogueActivated = true;
                }
            }

            return (unitsAdded, usersAdded, catalogueActivated);
        }
    }
}
