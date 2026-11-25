using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class UnitRepresentativeOverviewDto
    {
        public List<UnitRepresentativeAssignmentDto> ActiveAssignments { get; set; } = new();
        public List<UnitRepresentativeUnitSummaryDto> OperationalUnits { get; set; } = new();
        public List<UnitRepresentativeCandidateDto> Candidates { get; set; } = new();
    }

    public class UnitRepresentativeUnitSummaryDto
    {
        public Guid UnitId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string UnitType { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public Guid? ActiveAssignmentId { get; set; }
        public Guid? ActiveUserId { get; set; }
        public string? ActiveUserNameAr { get; set; }
        public string? ActiveUserEmployeeNumber { get; set; }
    }

    public class UnitRepresentativeCandidateDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? EmployeeNumber { get; set; }
        public string FullNameAr { get; set; } = string.Empty;
        public string FullNameEn { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public bool IsQualityManager { get; set; }
    }

    public class UnitRepresentativeAssignmentDto
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? EmployeeNumber { get; set; }
        public string FullNameAr { get; set; } = string.Empty;
        public string FullNameEn { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;
        public Guid OrganizationalUnitId { get; set; }
        public string UnitCode { get; set; } = string.Empty;
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime AssignedAtUtc { get; set; }
        public Guid? AssignedByUserId { get; set; }
        public DateTime? RevokedAtUtc { get; set; }
    }

    public class AssignUnitRepresentativeRequest
    {
        [Required]
        public Guid UserId { get; set; }

        [Required]
        public Guid OrganizationalUnitId { get; set; }
    }

    public class RevokeUnitRepresentativeRequest
    {
        [Required]
        public Guid AssignmentId { get; set; }
    }
}
