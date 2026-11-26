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
                if (normalized.StartsWith("FAC_", StringComparison.OrdinalIgnoreCase))
                {
                    return CollegesProfileCode;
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

        /// <summary>
        /// Returns the 13 Zarqa University colleges not already present in the baseline dump
        /// (FAC_IT, FAC_NURSING, FAC_PHARMACY already exist in the baseline dump), completing all 16 official colleges.
        /// </summary>
        public static IReadOnlyList<OrganizationalUnit> CreateMissingV2Colleges(
            Guid presidencyParentId,
            DateTime utcNow)
        {
            return new List<OrganizationalUnit>
            {
                new() { Id = Guid.Parse("88000001-0001-4000-8000-000000000001"), Code = "FAC_SHARIA", NameAr = "كلية الشريعة", NameEn = "Faculty of Sharia", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0002-4000-8000-000000000002"), Code = "FAC_ARTS", NameAr = "كلية الآداب", NameEn = "Faculty of Arts", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0003-4000-8000-000000000003"), Code = "FAC_ECON_ADMIN", NameAr = "كلية الاقتصاد والعلوم الإدارية", NameEn = "Faculty of Economics and Administrative Sciences", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0004-4000-8000-000000000004"), Code = "FAC_EDU", NameAr = "كلية العلوم التربوية", NameEn = "Faculty of Educational Sciences", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0005-4000-8000-000000000005"), Code = "FAC_LAW", NameAr = "كلية الحقوق", NameEn = "Faculty of Law", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0006-4000-8000-000000000006"), Code = "FAC_ARTS_DESIGN", NameAr = "كلية الفنون والتصميم", NameEn = "Faculty of Arts and Design", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0007-4000-8000-000000000007"), Code = "FAC_MEDIA", NameAr = "كلية الإعلام", NameEn = "Faculty of Media", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0008-4000-8000-000000000008"), Code = "FAC_DENTISTRY", NameAr = "كلية طب الأسنان", NameEn = "Faculty of Dentistry", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0009-4000-8000-000000000009"), Code = "FAC_ALLIED_MEDICAL", NameAr = "كلية العلوم الطبية المساندة", NameEn = "Faculty of Allied Medical Sciences", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0010-4000-8000-000000000010"), Code = "FAC_SCIENCE", NameAr = "كلية العلوم", NameEn = "Faculty of Science", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0011-4000-8000-000000000011"), Code = "FAC_TECH_ENG", NameAr = "كلية الهندسة التكنولوجية", NameEn = "Faculty of Technological Engineering", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0012-4000-8000-000000000012"), Code = "FAC_GRADUATE_STUDIES", NameAr = "كلية الدراسات العليا", NameEn = "Faculty of Graduate Studies", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow },
                new() { Id = Guid.Parse("88000001-0013-4000-8000-000000000013"), Code = "FAC_TECHNICAL_COLLEGE", NameAr = "الكلية التقنية", NameEn = "Zarqa Technical College", UnitType = "Faculty", ParentUnitId = presidencyParentId, IsActive = true, CreatedAtUtc = utcNow }
            };
        }

        public static IReadOnlyList<OrganizationalUnit> CreateAllMissingV2Units(
            Guid presidencyParentId,
            DateTime utcNow)
        {
            var all = new List<OrganizationalUnit>();
            all.AddRange(CreateMissingV2AdministrativeUnits(presidencyParentId, utcNow));
            all.AddRange(CreateMissingV2Colleges(presidencyParentId, utcNow));
            return all;
        }
    }
}
