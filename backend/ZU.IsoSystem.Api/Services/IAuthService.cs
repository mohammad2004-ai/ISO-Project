using System;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public interface IAuthService
    {
        Task<AuthTokenResponseDto?> AuthenticateUserAsync(LoginRequestDto request);
        Task<AuthTokenResponseDto?> AuthenticateDevUserAsync(DevLoginRequestDto request, string? devSecretHeader);
        Task<bool> IsUserActiveAsync(Guid userId);
        Task<Guid?> GetActiveOfficerUnitIdAsync(Guid userId);
    }
}

