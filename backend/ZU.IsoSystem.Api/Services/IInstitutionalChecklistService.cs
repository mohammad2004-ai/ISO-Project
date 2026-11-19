using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public interface IInstitutionalChecklistService
    {
        Task<InstitutionalChecklistCatalogDto> GetActiveCatalogAsync(string? unitCode = null);
        Task<AuditChecklistWorkspaceDto> GetAuditChecklistWorkspaceAsync(Guid auditId);
        Task<AuditChecklistQuestionStateDto> UpdateQuestionAssessmentAsync(
            Guid auditId,
            Guid questionId,
            UpdateChecklistQuestionAssessmentRequest request,
            Guid callerUserId);

        Task<AuditChecklistRequiredEvidenceSlotDto> UpdateEvidenceSlotObservationAsync(
            Guid auditId,
            Guid requiredEvidenceItemId,
            UpdateChecklistEvidenceObservationRequest request,
            Guid callerUserId);

        Task<AuditChecklistRequiredEvidenceSlotDto> LinkEvidenceToSlotAsync(
            Guid auditId,
            Guid requiredEvidenceItemId,
            LinkChecklistEvidenceRequest request,
            Guid callerUserId);

        Task DeactivateEvidenceLinkAsync(Guid auditId, Guid linkId, Guid callerUserId);

        Task<AuditChecklistLinkedFindingDto> CreateFindingForQuestionAsync(
            Guid auditId,
            Guid questionId,
            CreateChecklistQuestionFindingRequest request,
            Guid callerUserId);

        Task<AuditChecklistLinkedFindingDto> LinkExistingFindingToQuestionAsync(
            Guid auditId,
            Guid questionId,
            LinkExistingFindingToChecklistQuestionRequest request,
            Guid callerUserId);

        Task<AuditAuthorizationGateDto> UpdateAuthorizationGateAsync(
            Guid auditId,
            UpdateAuditAuthorizationGateRequest request,
            Guid callerUserId);

        Task<List<AuditAuthorizationGateEventDto>> GetAuthorizationGateHistoryAsync(Guid auditId);

        Task<List<ReportRecommendationItemDto>> GetReportRecommendationsAsync(Guid auditId);
        Task<ReportRecommendationItemDto> AddReportRecommendationAsync(
            Guid auditId,
            CreateOfficialReportRecommendationRequest request,
            Guid callerUserId);

        Task DeactivateReportRecommendationAsync(Guid auditId, Guid recommendationId, Guid callerUserId);

        Task<ReportChecklistAppendixDto?> BuildReportAppendixAsync(Guid auditId);
    }
}

