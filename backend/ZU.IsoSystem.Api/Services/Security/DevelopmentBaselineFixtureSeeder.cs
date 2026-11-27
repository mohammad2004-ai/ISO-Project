using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Hosting;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;

namespace ZU.IsoSystem.Api.Services.Security
{
    /// <summary>
    /// Deterministic, dump-free, PostgreSQL-free baseline fixture seeder for isolated
    /// Development and automated testing Native JSON stores ONLY.
    /// Strictly blocked from executing in Production environments.
    /// </summary>
    public static class DevelopmentBaselineFixtureSeeder
    {
        public const string DefaultDevPasswordHash =
            "AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew==";

        public static readonly Guid PresidencyUnitId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public static readonly Guid DeanQualityUnitId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        public static readonly Guid FacultyItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        public static readonly Guid FacultyNursingUnitId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        public static readonly Guid FacultyPharmacyUnitId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        public static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        public static readonly Guid QmUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        public static readonly Guid LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        public static readonly Guid QoItUserId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        public static readonly Guid SamerUserId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

        public static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        public static readonly Guid Iso21001StandardId = Guid.Parse("88888888-9999-9999-9999-999999999999");
        public static readonly Guid Iso9001Clause41Id = Guid.Parse("11111111-3333-4444-5555-000000000001");
        public static readonly Guid Iso9001Clause52Id = Guid.Parse("11111111-3333-4444-5555-000000000002");
        public static readonly Guid Iso9001Req41AId = Guid.Parse("22222222-3333-4444-5555-000000000001");
        public static readonly Guid Iso9001Req52AId = Guid.Parse("22222222-3333-4444-5555-000000000002");
        public static readonly Guid ActiveCycleId = Guid.Parse("88888888-8888-8888-8888-888888888888");

        public static void SeedIntoIsolatedEnvironment(IsoDbContext db, IHostEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "DEV_BASELINE_FORBIDDEN_IN_PRODUCTION: Development baseline fixtures must never be seeded into Production.");
            }

            var now = DateTime.UtcNow;
            var changed = false;

            var baselineUnits = new List<OrganizationalUnit>
            {
                new()
                {
                    Id = PresidencyUnitId,
                    Code = "PRESIDENCY",
                    NameAr = "رئاسة الجامعة",
                    NameEn = "University Presidency",
                    UnitType = "Presidency",
                    ParentUnitId = null,
                    IsActive = true,
                    CreatedAtUtc = now
                },
                new()
                {
                    Id = DeanQualityUnitId,
                    Code = "DEAN_QUALITY",
                    NameAr = "عمادة التطوير الأكاديمي وضمان الجودة",
                    NameEn = "Deanship of Academic Development & Quality Assurance",
                    UnitType = "Administrative",
                    ParentUnitId = PresidencyUnitId,
                    IsActive = true,
                    CreatedAtUtc = now
                },
                new()
                {
                    Id = FacultyItUnitId,
                    Code = "FAC_IT",
                    NameAr = "كلية تكنولوجيا المعلومات",
                    NameEn = "Faculty of Information Technology",
                    UnitType = "Faculty",
                    ParentUnitId = PresidencyUnitId,
                    IsActive = true,
                    CreatedAtUtc = now
                },
                new()
                {
                    Id = FacultyNursingUnitId,
                    Code = "FAC_NURSING",
                    NameAr = "كلية التمريض",
                    NameEn = "Faculty of Nursing",
                    UnitType = "Faculty",
                    ParentUnitId = PresidencyUnitId,
                    IsActive = true,
                    CreatedAtUtc = now
                },
                new()
                {
                    Id = FacultyPharmacyUnitId,
                    Code = "FAC_PHARMACY",
                    NameAr = "كلية الصيدلة",
                    NameEn = "Faculty of Pharmacy",
                    UnitType = "Faculty",
                    ParentUnitId = PresidencyUnitId,
                    IsActive = true,
                    CreatedAtUtc = now
                },
                new()
                {
                    Id = HealthCenterUnitId,
                    Code = "HEALTH_CENTER",
                    NameAr = "المركز الصحي",
                    NameEn = "Health Center",
                    UnitType = "Administrative",
                    ParentUnitId = PresidencyUnitId,
                    IsActive = true,
                    CreatedAtUtc = now
                }
            };

            var existingUnitCodes = db.OrganizationalUnits.Select(u => u.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var existingUnitIds = db.OrganizationalUnits.Select(u => u.Id).ToHashSet();

            foreach (var u in baselineUnits)
            {
                if (!existingUnitIds.Contains(u.Id) && !existingUnitCodes.Contains(u.Code))
                {
                    db.OrganizationalUnits.Add(u);
                    existingUnitIds.Add(u.Id);
                    existingUnitCodes.Add(u.Code);
                    changed = true;
                }
            }

            foreach (var v2Unit in EntityScopeResolver.CreateAllMissingV2Units(PresidencyUnitId, now))
            {
                if (!existingUnitIds.Contains(v2Unit.Id) && !existingUnitCodes.Contains(v2Unit.Code))
                {
                    db.OrganizationalUnits.Add(v2Unit);
                    existingUnitIds.Add(v2Unit.Id);
                    existingUnitCodes.Add(v2Unit.Code);
                    changed = true;
                }
            }

            if (changed)
            {
                db.SaveChanges();
                changed = false;
            }

            var baselineUsers = new (Guid Id, string Username, string Emp, string Email, string Ar, string En, string? Role, Guid? UnitId)[]
            {
                (QmUserId, "qm.dev", "41082", "qm.dev@synthetic.test.zu.edu.jo", "د. أحمد الزعبي [حساب تجريبي للتطوير]", "Dr. Ahmad Al-Zoubi [Dev Test]", QualityManagerAuthorizationGuard.QualityManagerRole, null),
                (LeadAuditorUserId, "auditor.lead", "42015", "auditor.lead@synthetic.test.zu.edu.jo", "أ. سارة القضاة [المدقق الرئيس]", "Sara Al-Qudah [Lead Auditor]", "ROLE_LEAD_AUDITOR", null),
                (QoItUserId, "qo.it", "43108", "qo.it@synthetic.test.zu.edu.jo", "م. خالد حداد [ضابط جودة تكنولوجيا المعلومات]", "Khaled Haddad [IT Quality Officer]", "ROLE_QUALITY_OFFICER", FacultyItUnitId),
                (SamerUserId, "samer.khaled", "48920", "samer.khaled@synthetic.test.zu.edu.jo", "أ. سامر خالد [مرشح اختباري]", "Samer Khaled [Test Candidate]", null, null)
            };

            foreach (var (id, uname, emp, email, ar, en, role, unitId) in baselineUsers)
            {
                if (db.Users.Find(id) == null)
                {
                    db.Users.Add(new User
                    {
                        Id = id,
                        Username = uname,
                        EmployeeNumber = emp,
                        Email = email,
                        FullNameAr = ar,
                        FullNameEn = en,
                        PasswordHash = DefaultDevPasswordHash,
                        IsActive = true,
                        CreatedAtUtc = now
                    });
                    changed = true;
                }

                if (role != null && !db.UserRoleAssignments.Any(r => r.UserId == id && r.RoleName == role && r.RevokedAtUtc == null))
                {
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = id,
                        RoleName = role,
                        OrganizationalUnitId = unitId,
                        AssignedAtUtc = now,
                        AssignedByUserId = QmUserId
                    });
                    changed = true;
                }
            }

            if (!db.QualityOfficerAppointments.Any(a => a.OrganizationalUnitId == FacultyItUnitId && a.AppointmentStatus == "Active"))
            {
                db.QualityOfficerAppointments.Add(new QualityOfficerAppointment
                {
                    Id = Guid.Parse("cccccccc-1111-4000-8000-000000000001"),
                    OrganizationalUnitId = FacultyItUnitId,
                    PreviousOfficerUserId = null,
                    NewOfficerUserId = QoItUserId,
                    AppointedByUserId = QmUserId,
                    AppointmentStatus = "Active",
                    EffectiveFromUtc = now,
                    Reason = "تكليف ضابط جودة كلية تكنولوجيا المعلومات في بيئة الاختبار",
                    CreatedAtUtc = now
                });
                changed = true;
            }

            if (db.IsoStandards.Find(Iso9001StandardId) == null)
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
                changed = true;
            }

            if (db.IsoStandards.Find(Iso21001StandardId) == null)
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
                changed = true;
            }

            if (db.IsoClauses.Find(Iso9001Clause41Id) == null)
            {
                db.IsoClauses.Add(new IsoClause
                {
                    Id = Iso9001Clause41Id,
                    IsoStandardId = Iso9001StandardId,
                    ClauseNumber = "4.1",
                    TitleAr = "فهم المؤسسة وسياقها",
                    TitleEn = "Understanding the organization and its context",
                    ParentClauseId = null
                });
                changed = true;
            }

            if (db.IsoRequirements.Find(Iso9001Req41AId) == null)
            {
                db.IsoRequirements.Add(new IsoRequirement
                {
                    Id = Iso9001Req41AId,
                    IsoClauseId = Iso9001Clause41Id,
                    RequirementCode = "REQ-9001-4.1-A",
                    DescriptionAr = "تحديد القضايا الخارجية والداخلية ذات الصلة بالغرض والتوجه الاستراتيجي",
                    DescriptionEn = "Determine external and internal issues relevant to purpose and strategic direction",
                    IsMandatory = true,
                    DefaultEvidenceGuidance = "وثيقة تحليل السياق المؤسسي المعتمدة"
                });
                changed = true;
            }

            if (db.IsoClauses.Find(Iso9001Clause52Id) == null)
            {
                db.IsoClauses.Add(new IsoClause
                {
                    Id = Iso9001Clause52Id,
                    IsoStandardId = Iso9001StandardId,
                    ClauseNumber = "5.2",
                    TitleAr = "سياسة الجودة",
                    TitleEn = "Quality Policy",
                    ParentClauseId = null
                });
                changed = true;
            }

            if (db.IsoRequirements.Find(Iso9001Req52AId) == null)
            {
                db.IsoRequirements.Add(new IsoRequirement
                {
                    Id = Iso9001Req52AId,
                    IsoClauseId = Iso9001Clause52Id,
                    RequirementCode = "REQ-9001-5.2-A",
                    DescriptionAr = "إقرار سياسة الجودة وتعميمها وفهمها وتطبيقها داخل الوحدة",
                    DescriptionEn = "Establish, communicate, and apply the quality policy within the unit",
                    IsMandatory = true,
                    DefaultEvidenceGuidance = "وثيقة سياسة الجودة المعتمدة وتعميمها"
                });
                changed = true;
            }

            if (db.AuditCycles.Find(ActiveCycleId) == null)
            {
                db.AuditCycles.Add(new AuditCycle
                {
                    Id = ActiveCycleId,
                    Code = "CYCLE-2025-2026",
                    NameAr = "دورة التدقيق الداخلي التجريبية 2025-2026",
                    NameEn = "Test Internal Audit Cycle 2025-2026",
                    StartDate = new DateTime(2025, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 8, 31, 23, 59, 59, DateTimeKind.Utc),
                    IsActive = true,
                    CreatedAtUtc = now
                });
                changed = true;
            }

            if (changed)
            {
                db.SaveChanges();
            }
        }
    }
}
