using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class QualityOfficerItemDto
    {
        public Guid AppointmentId { get; set; }
        public Guid OrganizationalUnitId { get; set; }
        public string OrganizationalUnitCode { get; set; } = string.Empty;
        public string OrganizationalUnitNameAr { get; set; } = string.Empty;
        public string OrganizationalUnitNameEn { get; set; } = string.Empty;
        public string UnitType { get; set; } = string.Empty;
        public Guid OfficerUserId { get; set; }
        public string? OfficerEmployeeNumber { get; set; }
        public string OfficerFullNameAr { get; set; } = string.Empty;
        public string OfficerFullNameEn { get; set; } = string.Empty;
        public string OfficerEmail { get; set; } = string.Empty;
        public DateTime EffectiveFromUtc { get; set; }
        public string AppointmentStatus { get; set; } = "Active";
        public string Reason { get; set; } = string.Empty;
    }

    public class AppointmentHistoryDto
    {
        public Guid Id { get; set; }
        public Guid OrganizationalUnitId { get; set; }
        public Guid? PreviousOfficerUserId { get; set; }
        public string? PreviousOfficerEmployeeNumber { get; set; }
        public string? PreviousOfficerNameAr { get; set; }
        public Guid NewOfficerUserId { get; set; }
        public string? NewOfficerEmployeeNumber { get; set; }
        public string NewOfficerNameAr { get; set; } = string.Empty;
        public string AppointedByNameAr { get; set; } = string.Empty;
        public string AppointmentStatus { get; set; } = string.Empty;
        public DateTime EffectiveFromUtc { get; set; }
        public DateTime? EffectiveToUtc { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? TerminationReason { get; set; }
        public List<TaskHandoverItemDto>? TaskHandoverSummary { get; set; }
    }

    public class RemoveOfficerRequest : IValidatableObject
    {
        [Required(ErrorMessage = "معرف الوحدة التنظيمية مطلوب")]
        public Guid OrganizationalUnitId { get; set; }

        [Required(ErrorMessage = "يجب تقديم مبرر رسمي معتمد لإنهاء التكليف")]
        [MinLength(5, ErrorMessage = "سبب إنهاء التكليف يجب ألا يقل عن 5 أحرف")]
        public string Reason { get; set; } = string.Empty;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrWhiteSpace(Reason) || Reason.Trim().Length < 5)
            {
                yield return new ValidationResult("سبب إنهاء التكليف لا يمكن أن يكون فارغاً أو يحتوي على مسافات فقط ويجب ألا يقل عن 5 أحرف", new[] { nameof(Reason) });
            }
        }
    }

    public class TaskHandoverItemDto
    {
        public string TaskId { get; set; } = string.Empty;
        public string TaskDescription { get; set; } = string.Empty;
        public string Disposition { get; set; } = "Reassign"; // 'Reassign', 'Archive', 'Escalate'
        public string? Notes { get; set; }
    }

    public class AppointOfficerRequest
    {
        [Required]
        public Guid OrganizationalUnitId { get; set; }

        [Required]
        public Guid NewOfficerUserId { get; set; }

        [Required]
        [MinLength(5, ErrorMessage = "يجب تقديم مبرر رسمي معتمد لقرار التكليف")]
        public string Reason { get; set; } = string.Empty;

        public List<TaskHandoverItemDto>? TaskHandovers { get; set; }
    }

    public class CandidateUserDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? EmployeeNumber { get; set; }
        public string FullNameAr { get; set; } = string.Empty;
        public string FullNameEn { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
    }
}

