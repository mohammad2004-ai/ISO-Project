using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class LoginRequestDto
    {
        [Required(ErrorMessage = "الرقم الوظيفي مطلوب")]
        public string EmployeeNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "كلمة المرور مطلوبة")]
        public string Password { get; set; } = string.Empty;
    }

    public class DevLoginRequestDto
    {
        public string Username { get; set; } = string.Empty;
        public string? DevSecret { get; set; }
    }

    public class UserProfileDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? EmployeeNumber { get; set; }
        public string FullNameAr { get; set; } = string.Empty;
        public string FullNameEn { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public List<string> Roles { get; set; } = new();
        public Guid? AssignedUnitId { get; set; }
        public string? AssignedUnitCode { get; set; }
        public string? AssignedUnitNameAr { get; set; }
        public string? AssignedUnitNameEn { get; set; }
    }

    public class AuthTokenResponseDto
    {
        public string AccessToken { get; set; } = string.Empty;
        public string TokenType { get; set; } = "Bearer";
        public DateTime ExpiresAtUtc { get; set; }
        public UserProfileDto User { get; set; } = new();
    }
}

