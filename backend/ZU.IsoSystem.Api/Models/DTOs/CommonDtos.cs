using System;
using System.Collections.Generic;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class OrganizationalUnitDto
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string UnitType { get; set; } = string.Empty;
        public Guid? ParentUnitId { get; set; }
        public string? ActiveQualityOfficerNameAr { get; set; }
    }

    public class IsoStandardDto
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public int VersionYear { get; set; }
        public int ClausesCount { get; set; }
        public int RequirementsCount { get; set; }
    }

    public class UserSummaryDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullNameAr { get; set; } = string.Empty;
        public string FullNameEn { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
    }

    public class ErrorResponseDto
    {
        public string ErrorCode { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }
}
