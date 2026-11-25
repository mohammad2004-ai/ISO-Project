using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public sealed record SubmissionAttachmentDownloadResult(
        byte[] FileBytes,
        string MimeType,
        string FileName);

    public interface ISubmissionService
    {
        Task<List<SubmissionRequestEligibleAuditDto>> GetEligibleAuditsAsync(
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<List<SubmissionRequestSummaryDto>> GetSubmissionsAsync(
            Guid callerUserId,
            Guid? auditId = null,
            string? status = null,
            Guid? unitId = null,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> GetSubmissionDetailAsync(
            Guid requestId,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> CreateRequestAsync(
            CreateSubmissionRequestDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> SaveDraftAsync(
            Guid requestId,
            SaveSubmissionDraftDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionAttachmentDto> UploadAttachmentAsync(
            Guid requestId,
            IFormFile file,
            string? description,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> RemoveAttachmentAsync(
            Guid requestId,
            Guid attachmentId,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> SubmitPackageAsync(
            Guid requestId,
            SubmitSubmissionPackageDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> StartReviewAsync(
            Guid requestId,
            StartSubmissionReviewDto? dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> ReturnForCorrectionAsync(
            Guid requestId,
            ReturnSubmissionDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionRequestDetailDto> AcceptForAuditReviewAsync(
            Guid requestId,
            AcceptSubmissionDto? dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionAttachmentDto> RecordAuthoritativeAttachmentScanAsync(
            Guid attachmentId,
            RecordSecurityScanResultRequest request,
            string scannerIdentity,
            bool isAuthorizedScannerService,
            CancellationToken cancellationToken = default);

        Task<EvidenceVersionDto> PromoteAttachmentToEvidenceAsync(
            Guid requestId,
            Guid attachmentId,
            PromoteSubmissionAttachmentDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<SubmissionAttachmentDownloadResult> DownloadAttachmentAsync(
            Guid requestId,
            Guid attachmentId,
            Guid callerUserId,
            CancellationToken cancellationToken = default);

        Task<DashboardSubmissionSummaryDto> GetDashboardSubmissionSummaryAsync(
            Guid callerUserId,
            Guid? requestedUnitId = null,
            CancellationToken cancellationToken = default);
    }
}

