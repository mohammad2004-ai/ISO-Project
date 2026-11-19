using System;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Services.Security
{
    public sealed record AuthoritativeSecurityScanCommand(
        Guid EvidenceVersionId,
        string ScanStatus,
        string ScannerIdentity,
        string ScannerName,
        string EngineVersion,
        string? DefinitionVersion,
        string ExpectedFileSha256,
        string ScanReportCorrelationId,
        DateTime ScannerReportedAtUtc,
        DateTime ResultReceivedAtUtc,
        string? Notes);

    public sealed record AuthoritativeSecurityScanProcedureResult(
        Guid VersionId,
        string ResultingScanStatus,
        string ResultingLifecycleStatus,
        int PromotedMappingCount,
        int RevokedMappingCount,
        DateTime ScannerReportedAtUtc,
        DateTime ResultReceivedAtUtc,
        DateTime EventIngestedAtUtc);

    /// <summary>
    /// Isolates authoritative security scan persistence behind a dedicated scanner-privileged
    /// database channel that executes <c>public.fn_record_authoritative_security_scan</c>.
    /// Ordinary application DB roles must never execute scan-column writes.
    /// </summary>
    public interface IAuthoritativeSecurityScanGateway
    {
        Task<AuthoritativeSecurityScanProcedureResult> ExecuteAuthoritativeSecurityScanAsync(
            AuthoritativeSecurityScanCommand command,
            CancellationToken cancellationToken = default);
    }

    public sealed record SubmissionAttachmentSecurityScanCommand(
        Guid AttachmentId,
        string ScanStatus,
        string ScannerIdentity,
        string ScannerName,
        string EngineVersion,
        string? DefinitionVersion,
        string ExpectedFileSha256,
        string ScanReportCorrelationId,
        DateTime ScannerReportedAtUtc,
        DateTime ResultReceivedAtUtc,
        string? Notes);

    public sealed record SubmissionAttachmentSecurityScanProcedureResult(
        Guid AttachmentId,
        string ResultingScanStatus,
        DateTime ScannerReportedAtUtc,
        DateTime ResultReceivedAtUtc,
        DateTime EventIngestedAtUtc);

    /// <summary>
    /// Dedicated authoritative scanner gateway for Phase 2B submission attachments
    /// executing <c>public.fn_record_submission_attachment_security_scan</c>.
    /// </summary>
    public interface ISubmissionAttachmentSecurityScanGateway
    {
        Task<SubmissionAttachmentSecurityScanProcedureResult> ExecuteAttachmentSecurityScanAsync(
            SubmissionAttachmentSecurityScanCommand command,
            CancellationToken cancellationToken = default);
    }
}
