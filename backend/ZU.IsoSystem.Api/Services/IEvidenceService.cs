using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public interface IEvidenceService
    {
        Task<EvidenceDocumentDto> CreateDocumentAsync(CreateEvidenceDocumentRequest request, Guid callerUserId, bool isQualityManager);
        Task<List<EvidenceDocumentDto>> GetDocumentsAsync(Guid? organizationalUnitId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer);
        Task<EvidenceDocumentDto?> GetDocumentByIdAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer);
        Task<List<EvidenceVersionDto>> GetDocumentVersionsAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer);
        Task<List<EvidenceVersionDto>> GetAuditVersionsAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer);
        Task<EvidenceVersionDto> UploadVersionAsync(UploadEvidenceVersionRequest request, IFormFile file, Guid callerUserId, bool isQualityManager, bool isQualityOfficer);
        Task<AuditEvidenceSummaryDto> GetAuditEvidenceAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer);
        Task<(Stream FileStream, string MimeType, string OriginalFileName)> DownloadVersionAsync(Guid versionId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer);
        Task<EvidenceRequirementMappingDto> MapRequirementAsync(CreateEvidenceRequirementMappingRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer);
        Task<EvidenceRequirementMappingDto> EvaluateSufficiencyAsync(Guid mappingId, EvaluateEvidenceSufficiencyRequest request, Guid callerUserId, bool isQualityManager);
        Task<EvidenceVersionDto> SupersedeVersionAsync(SupersedeEvidenceVersionRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer);
        Task<EvidenceVersionDto> RevokeVersionAsync(RevokeEvidenceVersionRequest request, Guid callerUserId, bool isQualityManager);
        Task<EvidenceVersionDto> RecordSecurityScanResultAsync(Guid versionId, string scanStatus, string? notes, Guid callerUserId, bool isQualityManager);
        Task<EvidenceVersionDto> RecordAuthoritativeSecurityScanResultAsync(Guid versionId, RecordSecurityScanResultRequest request, string scannerIdentity, bool isAuthorizedScannerService);
    }
}

