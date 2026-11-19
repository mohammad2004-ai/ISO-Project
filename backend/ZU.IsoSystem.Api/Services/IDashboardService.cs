using System;
using System.Threading;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public interface IDashboardService
    {
        Task<DashboardMetricsDto> GetMetricsAsync(Guid callerUserId, CancellationToken cancellationToken = default);
    }
}
