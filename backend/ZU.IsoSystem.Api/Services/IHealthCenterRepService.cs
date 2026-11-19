using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public sealed class HealthCenterRepException : Exception
    {
        public int StatusCode { get; }
        public string ErrorCode { get; }

        public HealthCenterRepException(int statusCode, string errorCode, string message) : base(message)
        {
            StatusCode = statusCode;
            ErrorCode = errorCode;
        }
    }

    public interface IHealthCenterRepService
    {
        Task<HealthCenterRepCurrentDto> GetCurrentAsync(Guid callerUserId, CancellationToken cancellationToken = default);
        Task<List<HealthCenterRepCandidateDto>> GetCandidatesAsync(Guid callerUserId, CancellationToken cancellationToken = default);
        Task<List<HealthCenterRepHistoryItemDto>> GetHistoryAsync(Guid callerUserId, CancellationToken cancellationToken = default);
        Task<HealthCenterRepHistoryItemDto> AssignAsync(AssignHealthCenterRepRequest request, Guid callerUserId, CancellationToken cancellationToken = default);
        Task<HealthCenterRepHistoryItemDto> RevokeAsync(RevokeHealthCenterRepRequest request, Guid callerUserId, CancellationToken cancellationToken = default);
        Task<HealthCenterRepHistoryItemDto> ReplaceAsync(ReplaceHealthCenterRepRequest request, Guid callerUserId, CancellationToken cancellationToken = default);
    }
}

