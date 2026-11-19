using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class HealthCenterRepCurrentDto
    {
        public bool HasActiveRep { get; set; }
        public string AssignmentStatus { get; set; } = "Unassigned"; // 'Active' | 'Unassigned'
        public Guid OrganizationalUnitId { get; set; }
        public string UnitCode { get; set; } = "HEALTH_CENTER";
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public Guid? AssignmentId { get; set; }
        public Guid? UserId { get; set; }
        public string? Username { get; set; }
        public string? EmployeeNumber { get; set; }
        public string? FullNameAr { get; set; }
        public string? FullNameEn { get; set; }
        public string? Email { get; set; }
        public Guid? AssignedByUserId { get; set; }
        public string? AssignedByNameAr { get; set; }
        public DateTime? EffectiveFromUtc { get; set; }
        public string? Reason { get; set; }
    }

    public class HealthCenterRepCandidateDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? EmployeeNumber { get; set; }
        public string FullNameAr { get; set; } = string.Empty;
        public string FullNameEn { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool IsCurrentHealthCenterRep { get; set; }
        public bool HasQualityOfficerRole { get; set; }
        public bool HasQualityManagerRole { get; set; }
    }

    public class HealthCenterRepHistoryItemDto
    {
        public Guid Id { get; set; }
        public Guid OrganizationalUnitId { get; set; }
        public string UnitCode { get; set; } = "HEALTH_CENTER";
        public Guid UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? EmployeeNumber { get; set; }
        public string FullNameAr { get; set; } = string.Empty;
        public string FullNameEn { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public Guid? PreviousRepUserId { get; set; }
        public string? PreviousRepNameAr { get; set; }
        public string? PreviousRepNameEn { get; set; }
        public Guid AssignedByUserId { get; set; }
        public string AssignedByNameAr { get; set; } = string.Empty;
        public Guid? RevokedByUserId { get; set; }
        public string? RevokedByNameAr { get; set; }
        public string AssignmentStatus { get; set; } = string.Empty; // 'Active' | 'Revoked' | 'Replaced'
        public string Reason { get; set; } = string.Empty;
        public string? TerminationReason { get; set; }
        public DateTime EffectiveFromUtc { get; set; }
        public DateTime? EffectiveToUtc { get; set; }
    }

    public class AssignHealthCenterRepRequest : IValidatableObject
    {
        [Required]
        public Guid UserId { get; set; }

        [Required]
        [MinLength(5, ErrorMessage = "يجب تقديم مبرر رسمي لا يقل عن 5 أحرف لتكليف ممثل المركز الصحي.")]
        public string Reason { get; set; } = string.Empty;

        // Optional client-provided scope fields validated strictly against HEALTH_CENTER on server
        public Guid? OrganizationalUnitId { get; set; }
        public string? UnitCode { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (UserId == Guid.Empty)
            {
                yield return new ValidationResult("معرف الموظف المرشح مطلوب.", new[] { nameof(UserId) });
            }

            if (string.IsNullOrWhiteSpace(Reason) || Reason.Trim().Length < 5)
            {
                yield return new ValidationResult("سبب التكليف مطلوب ويجب ألا يقل عن 5 أحرف.", new[] { nameof(Reason) });
            }
        }
    }

    public class RevokeHealthCenterRepRequest : IValidatableObject
    {
        [Required]
        [MinLength(5, ErrorMessage = "يجب تقديم مبرر رسمي لا يقل عن 5 أحرف لسحب صلاحية ممثل المركز الصحي.")]
        public string Reason { get; set; } = string.Empty;

        public Guid? OrganizationalUnitId { get; set; }
        public string? UnitCode { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrWhiteSpace(Reason) || Reason.Trim().Length < 5)
            {
                yield return new ValidationResult("سبب سحب التكليف مطلوب ويجب ألا يقل عن 5 أحرف.", new[] { nameof(Reason) });
            }
        }
    }

    public class ReplaceHealthCenterRepRequest : IValidatableObject
    {
        [Required]
        public Guid NewUserId { get; set; }

        [Required]
        [MinLength(5, ErrorMessage = "يجب تقديم مبرر رسمي لا يقل عن 5 أحرف لاستبدال ممثل المركز الصحي.")]
        public string Reason { get; set; } = string.Empty;

        public Guid? OrganizationalUnitId { get; set; }
        public string? UnitCode { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (NewUserId == Guid.Empty)
            {
                yield return new ValidationResult("معرف الموظف البديل مطلوب.", new[] { nameof(NewUserId) });
            }

            if (string.IsNullOrWhiteSpace(Reason) || Reason.Trim().Length < 5)
            {
                yield return new ValidationResult("سبب الاستبدال مطلوب ويجب ألا يقل عن 5 أحرف.", new[] { nameof(Reason) });
            }
        }
    }
}

