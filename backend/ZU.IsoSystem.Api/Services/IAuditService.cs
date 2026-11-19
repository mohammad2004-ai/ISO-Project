using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public interface IAuditService
    {
        Task<List<AuditItemDto>> GetAuditsAsync(AuditFilterDto? filter = null);
        Task<AuditDetailDto?> GetAuditByIdAsync(Guid id);
        Task<AuditItemDto> CreateAuditAsync(CreateAuditRequest request, Guid currentUserId);
        Task<AuditDetailDto> AssignLeadAuditorAsync(Guid auditId, AssignLeadAuditorRequest request, Guid callerUserId);
        Task<TransitionResult> TransitionAuditAsync(Guid auditId, TransitionAuditRequest request, Guid callerUserId);
        Task<TransitionResult> ExecuteT04AssessmentToQualityReviewAsync(Guid auditId, TransitionAuditRequest request, Guid callerUserId);
        Task ValidateT04ScopeCoverageAsync(Guid auditId);

        // Transition Timeline & Findings (Scope A)
        Task<List<AuditTransitionHistoryDto>> GetAuditTransitionsAsync(Guid auditId);
        Task<List<AuditFindingItemDto>> GetAuditFindingsAsync(Guid auditId);
        Task<AuditFindingItemDto> LogAuditFindingAsync(Guid auditId, LogAuditFindingRequest request, Guid callerUserId);

        // ISO Catalog & Audit Scope Management (Scope B)
        Task<IsoStandardCatalogDto?> GetStandardCatalogAsync(Guid standardId);
        Task<CatalogRatificationDto> RatifyStandardCatalogAsync(Guid standardId, RatifyStandardCatalogRequest request, Guid callerUserId);
        Task<AuditScopeDto> GetAuditScopeAsync(Guid auditId);
        Task<AuditScopeDto> UpsertAuditScopeClassificationsAsync(Guid auditId, UpsertAuditScopeRequest request, Guid callerUserId);
        Task<AuditScopeExemptionDto> AuthorizeScopeExemptionAsync(Guid auditId, AuthorizeScopeExemptionRequest request, Guid callerUserId);
        Task<AuditScopeSnapshotDto> RatifyAuditScopeAsync(Guid auditId, RatifyAuditScopeRequest? request, Guid callerUserId);
    }
}

