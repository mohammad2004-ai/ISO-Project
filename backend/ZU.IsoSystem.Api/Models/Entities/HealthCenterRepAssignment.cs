using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZU.IsoSystem.Api.Models.Entities
{
    [Table("health_center_rep_assignments")]
    public class HealthCenterRepAssignment
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("organizational_unit_id")]
        public Guid OrganizationalUnitId { get; set; }

        [ForeignKey(nameof(OrganizationalUnitId))]
        public OrganizationalUnit OrganizationalUnit { get; set; } = null!;

        [Column("unit_code")]
        [MaxLength(50)]
        public string UnitCode { get; set; } = "HEALTH_CENTER";

        [Column("user_id")]
        public Guid UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public User User { get; set; } = null!;

        [Column("previous_rep_user_id")]
        public Guid? PreviousRepUserId { get; set; }

        [ForeignKey(nameof(PreviousRepUserId))]
        public User? PreviousRepUser { get; set; }

        [Column("assigned_by_user_id")]
        public Guid AssignedByUserId { get; set; }

        [ForeignKey(nameof(AssignedByUserId))]
        public User AssignedByUser { get; set; } = null!;

        [Column("revoked_by_user_id")]
        public Guid? RevokedByUserId { get; set; }

        [ForeignKey(nameof(RevokedByUserId))]
        public User? RevokedByUser { get; set; }

        [Column("user_role_assignment_id")]
        public Guid? UserRoleAssignmentId { get; set; }

        [ForeignKey(nameof(UserRoleAssignmentId))]
        public UserRoleAssignment? UserRoleAssignment { get; set; }

        [Column("assignment_status")]
        [MaxLength(20)]
        public string AssignmentStatus { get; set; } = "Active"; // 'Active', 'Revoked', 'Replaced'

        [Column("reason")]
        public string Reason { get; set; } = string.Empty;

        [Column("termination_reason")]
        public string? TerminationReason { get; set; }

        [Column("effective_from_utc")]
        public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;

        [Column("effective_to_utc")]
        public DateTime? EffectiveToUtc { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}

