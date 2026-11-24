using System;
using System.Collections.Generic;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Services.Compliance
{
    /// <summary>
    /// Authoritative server-side resolver mapping an <see cref="OrganizationalUnit"/> to its
    /// operational V2 eligibility and its institutional checklist catalogue profile code.
    /// Faculty/College units share the <c>COLLEGES</c> catalogue profile while retaining strict
    /// per-unit <see cref="OrganizationalUnit.Id"/> operational isolation.
    /// </summary>
    public static class EntityScopeResolver
    {
        public const string CollegesProfileCode = "COLLEGES";
        public const string FacultyUnitType = "Faculty";
        public const string CollegeUnitType = "College";

        public static bool IsOperationalUnit(OrganizationalUnit? unit)
            => unit != null && unit.IsActive && ResolveCatalogueProfileCode(unit.Code, unit.UnitType) != null;

        public static string? ResolveCatalogueProfileCode(OrganizationalUnit? unit)
            => unit == null || !unit.IsActive
                ? null
                : ResolveCatalogueProfileCode(unit.Code, unit.UnitType);

        public static string? ResolveCatalogueProfileCode(string? unitCode, string? unitType = null)
        {
            if (!string.IsNullOrWhiteSpace(unitCode))
            {
                var normalized = unitCode.Trim().ToUpperInvariant();
                if (V2EntityExperienceRegistry.IsSupportedEntityCode(normalized))
                {
                    return normalized;
                }
            }

            if (!string.IsNullOrWhiteSpace(unitType) &&
                (string.Equals(unitType.Trim(), FacultyUnitType, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(unitType.Trim(), CollegeUnitType, StringComparison.OrdinalIgnoreCase)))
            {
                return CollegesProfileCode;
            }

            return null;
        }

        public static IReadOnlyList<OrganizationalUnit> CreateMissingV2AdministrativeUnits(
            Guid presidencyParentId,
            DateTime utcNow)
        {
            return new List<OrganizationalUnit>
            {
                new()
                {
                    Id = Guid.Parse("77777777-0001-4000-8000-000000000001"),
                    Code = "LIBRARY",
                    NameAr = "المكتبة المركزية",
                    NameEn = "Central Library",
                    UnitType = "SupportUnit",
                    ParentUnitId = presidencyParentId,
                    IsActive = true,
                    CreatedAtUtc = utcNow
                },
                new()
                {
                    Id = Guid.Parse("77777777-0002-4000-8000-000000000002"),
                    Code = "COMPUTER_CENTER",
                    NameAr = "مركز الحاسوب",
                    NameEn = "Computer Center",
                    UnitType = "Center",
                    ParentUnitId = presidencyParentId,
                    IsActive = true,
                    CreatedAtUtc = utcNow
                },
                new()
                {
                    Id = Guid.Parse("77777777-0003-4000-8000-000000000003"),
                    Code = "ADMISSIONS_REGISTRATION",
                    NameAr = "القبول والتسجيل",
                    NameEn = "Admissions & Registration",
                    UnitType = "Administrative",
                    ParentUnitId = presidencyParentId,
                    IsActive = true,
                    CreatedAtUtc = utcNow
                },
                new()
                {
                    Id = Guid.Parse("77777777-0004-4000-8000-000000000004"),
                    Code = "PROCUREMENT",
                    NameAr = "المشتريات واللوازم",
                    NameEn = "Procurement & Supplies",
                    UnitType = "Administrative",
                    ParentUnitId = presidencyParentId,
                    IsActive = true,
                    CreatedAtUtc = utcNow
                },
                new()
                {
                    Id = Guid.Parse("77777777-0005-4000-8000-000000000005"),
                    Code = "SCIENTIFIC_RESEARCH",
                    NameAr = "البحث العلمي",
                    NameEn = "Scientific Research Deanship",
                    UnitType = "Deanship",
                    ParentUnitId = presidencyParentId,
                    IsActive = true,
                    CreatedAtUtc = utcNow
                },
                new()
                {
                    Id = Guid.Parse("77777777-0006-4000-8000-000000000006"),
                    Code = "PRESIDENCY_DIWAN",
                    NameAr = "ديوان الرئاسة",
                    NameEn = "Presidency Diwan",
                    UnitType = "Administrative",
                    ParentUnitId = presidencyParentId,
                    IsActive = true,
                    CreatedAtUtc = utcNow
                }
            };
        }
    }
}
