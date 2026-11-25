using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public interface IDashboardService
    {
        Task<DashboardMetricsDto> GetMetricsAsync(Guid callerUserId, CancellationToken cancellationToken = default);
        Task<V2InstitutionalOverviewDto> GetV2InstitutionalOverviewAsync(
            Guid callerUserId,
            Guid? unitId = null,
            string? category = null,
            string? search = null,
            CancellationToken cancellationToken = default);
        Task<V2GlobalSearchResponseDto> SearchV2Async(
            Guid callerUserId,
            string? query,
            Guid? unitId = null,
            string? type = null,
            CancellationToken cancellationToken = default);
        Task<List<V2CrossEntityFindingDto>> GetV2FindingsAsync(
            Guid callerUserId,
            Guid? unitId = null,
            string? status = null,
            string? severity = null,
            bool? overdueOnly = null,
            CancellationToken cancellationToken = default);
        Task<V2CrossEntityEvidenceOverviewDto> GetV2EvidenceOverviewAsync(
            Guid callerUserId,
            Guid? unitId = null,
            Guid? auditId = null,
            string? search = null,
            CancellationToken cancellationToken = default);
        Task<List<V2CrossEntityReportItemDto>> GetV2ReportsAsync(
            Guid callerUserId,
            Guid? unitId = null,
            DateTime? fromUtc = null,
            DateTime? toUtc = null,
            CancellationToken cancellationToken = default);
    }
}
