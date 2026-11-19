using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    /// <summary>
    /// JSON-backed authoritative security scan gateway replacing PostgreSQL stored procedures
    /// <c>fn_record_authoritative_security_scan</c> and <c>fn_record_submission_attachment_security_scan</c>.
    /// Enforces trusted scanner identity verification, SHA-256 matching, lifecycle guards,
    /// append-only scan event logging, and transactional evidence mapping promotion/revocation.
    /// </summary>
    public sealed class JsonAuthoritativeSecurityScanGateway :
        IAuthoritativeSecurityScanGateway,
        ISubmissionAttachmentSecurityScanGateway
    {
        private static readonly Regex Sha256Regex = new("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

        private static readonly HashSet<string> ForbiddenScannerBoundRoles = new(StringComparer.OrdinalIgnoreCase)
        {
            "zu_iso_user",
            "zu_iso_test_user",
            "postgres",
            "PUBLIC"
        };

        private readonly IJsonStore _store;
        private readonly IJsonConcurrencyManager _concurrency;
        private readonly IJsonTransactionManager _transactionManager;

        public JsonAuthoritativeSecurityScanGateway(
            IJsonStore store,
            IJsonConcurrencyManager concurrency,
            IJsonTransactionManager transactionManager)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _concurrency = concurrency ?? throw new ArgumentNullException(nameof(concurrency));
            _transactionManager = transactionManager ?? throw new ArgumentNullException(nameof(transactionManager));
        }

        public async Task<AuthoritativeSecurityScanProcedureResult> ExecuteAuthoritativeSecurityScanAsync(
            AuthoritativeSecurityScanCommand command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (command.ScanStatus is not (FileSecurityScanStatuses.Passed or FileSecurityScanStatuses.Failed or FileSecurityScanStatuses.Quarantined))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.InvalidSecurityScanStatus,
                    $"Authoritative scan status '{command.ScanStatus}' must be Passed, Failed, or Quarantined.");
            }

            if (string.IsNullOrWhiteSpace(command.ScannerIdentity) ||
                string.IsNullOrWhiteSpace(command.ScannerName) ||
                string.IsNullOrWhiteSpace(command.EngineVersion) ||
                string.IsNullOrWhiteSpace(command.ScanReportCorrelationId) ||
                string.IsNullOrWhiteSpace(command.ExpectedFileSha256) ||
                !Sha256Regex.IsMatch(command.ExpectedFileSha256.Trim()) ||
                command.ScannerReportedAtUtc == default ||
                command.ResultReceivedAtUtc == default)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.ScannerProvenanceInvalid,
                    "Authoritative security scan requires valid SHA-256, non-default scanner timestamps, engine version, identity, and correlation ID.");
            }

            await _store.EnsureInitializedAsync(cancellationToken);

            var joinedExistingTx = _transactionManager.HasActiveTransaction;
            await using var tx = joinedExistingTx
                ? null
                : await _transactionManager.BeginTransactionAsync(cancellationToken);

            var scannerIdentity = command.ScannerIdentity.Trim();
            var scannerName = command.ScannerName.Trim();
            var expectedSha = command.ExpectedFileSha256.Trim().ToLowerInvariant();
            var correlationId = command.ScanReportCorrelationId.Trim();
            var ingestedAtUtc = DateTime.UtcNow;

            AuthoritativeSecurityScanProcedureResult result;

            try
            {
                TrustedSecurityScannerIdentity? trusted = null;
                EvidenceVersion? version = null;
                var promotedCount = 0;
                var revokedCount = 0;

                _concurrency.ExecuteUnderReadLock(() =>
                {
                    trusted = _store.WorkingState.TrustedSecurityScannerIdentities.FirstOrDefault(t =>
                        string.Equals(t.ScannerIdentity, scannerIdentity, StringComparison.Ordinal));
                    version = _store.WorkingState.EvidenceVersions.FirstOrDefault(v => v.Id == command.EvidenceVersionId);
                });

                if (trusted == null ||
                    !trusted.IsActive ||
                    !string.Equals(trusted.ApprovedScannerName, scannerName, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(trusted.BoundDbRole) ||
                    ForbiddenScannerBoundRoles.Contains(trusted.BoundDbRole.Trim()))
                {
                    throw new EvidenceAccessDeniedException(
                        EvidenceErrorCodes.ScannerIdentityUntrusted,
                        $"Scanner identity '{scannerIdentity}' ({scannerName}) is missing, inactive, unapproved, or bound to a forbidden application role.");
                }

                if (version == null)
                {
                    throw new EvidenceNotFoundException(
                        EvidenceErrorCodes.VersionNotFound,
                        $"Evidence version '{command.EvidenceVersionId}' was not found.");
                }

                if (!string.Equals(version.LifecycleStatus, EvidenceLifecycleStatuses.Active, StringComparison.Ordinal))
                {
                    throw new EvidenceConflictException(
                        EvidenceErrorCodes.VersionAlreadySupersededOrRevoked,
                        $"Evidence version '{version.Id}' has lifecycle status '{version.LifecycleStatus}' and cannot receive authoritative scan results.");
                }

                if (!string.Equals(version.Sha256Hash, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    throw new EvidenceValidationException(
                        EvidenceErrorCodes.ScannerHashMismatch,
                        $"Scanner SHA-256 '{expectedSha}' does not match EvidenceVersion '{version.Id}' SHA-256 '{version.Sha256Hash}'.");
                }

                var reportedAtUtc = EnsureUtc(command.ScannerReportedAtUtc);
                var receivedAtUtc = EnsureUtc(command.ResultReceivedAtUtc);

                _concurrency.ExecuteUnderStateMutationLock(() =>
                {
                    if (_store.WorkingState.EvidenceSecurityScanEvents.Any(e =>
                        string.Equals(e.ScannerIdentity, scannerIdentity, StringComparison.Ordinal) &&
                        string.Equals(e.ScanReportCorrelationId, correlationId, StringComparison.Ordinal)))
                    {
                        throw new EvidenceConflictException(
                            EvidenceErrorCodes.ScannerProvenanceInvalid,
                            $"Duplicate scan correlation ID '{correlationId}' for scanner identity '{scannerIdentity}'.");
                    }

                    version.FileSecurityScanStatus = command.ScanStatus;
                    version.ScannerIdentity = scannerIdentity;
                    version.ScannerName = scannerName;
                    version.ScannerEngineVersion = command.EngineVersion.Trim();
                    version.ScannerDefinitionVersion = string.IsNullOrWhiteSpace(command.DefinitionVersion)
                        ? null
                        : command.DefinitionVersion.Trim();
                    version.ScannedFileSha256 = expectedSha;
                    version.ScanReportCorrelationId = correlationId;
                    version.SecurityScannedAtUtc = reportedAtUtc;

                    var scanEvent = new EvidenceSecurityScanEvent
                    {
                        Id = Guid.NewGuid(),
                        EvidenceVersionId = version.Id,
                        ScannerIdentity = scannerIdentity,
                        ScannerName = scannerName,
                        ScannerEngineVersion = version.ScannerEngineVersion,
                        ScannerDefinitionVersion = version.ScannerDefinitionVersion,
                        ScannedAtUtc = reportedAtUtc,
                        ResultReceivedAtUtc = receivedAtUtc,
                        ScannedFileSha256 = expectedSha,
                        ScanResult = command.ScanStatus,
                        ScanReportCorrelationId = correlationId,
                        ScannerNotes = command.Notes,
                        RecordedByDbRole = trusted.BoundDbRole,
                        CreatedAtUtc = ingestedAtUtc
                    };
                    _store.WorkingState.EvidenceSecurityScanEvents.Add(scanEvent);

                    var mappings = _store.WorkingState.EvidenceRequirementMappings
                        .Where(m => m.EvidenceVersionId == version.Id)
                        .ToList();

                    if (string.Equals(command.ScanStatus, FileSecurityScanStatuses.Passed, StringComparison.Ordinal))
                    {
                        foreach (var mapping in mappings)
                        {
                            if (string.Equals(mapping.MappingOperationalStatus, MappingOperationalStatuses.PendingScan, StringComparison.Ordinal))
                            {
                                mapping.MappingOperationalStatus = MappingOperationalStatuses.Active;
                                mapping.IsActive = true;
                                promotedCount++;
                            }
                        }
                    }
                    else
                    {
                        version.LifecycleStatus = EvidenceLifecycleStatuses.Revoked;
                        foreach (var mapping in mappings)
                        {
                            if (mapping.IsActive ||
                                string.Equals(mapping.MappingOperationalStatus, MappingOperationalStatuses.PendingScan, StringComparison.Ordinal) ||
                                string.Equals(mapping.MappingOperationalStatus, MappingOperationalStatuses.Active, StringComparison.Ordinal))
                            {
                                mapping.MappingOperationalStatus = MappingOperationalStatuses.RevokedByRemediation;
                                mapping.IsActive = false;
                                revokedCount++;
                            }
                        }
                    }
                });

                if (tx != null)
                {
                    await tx.CommitAsync(cancellationToken);
                }
                else
                {
                    await _transactionManager.PersistChangesAsync(cancellationToken);
                }

                result = new AuthoritativeSecurityScanProcedureResult(
                    version.Id,
                    version.FileSecurityScanStatus,
                    version.LifecycleStatus,
                    promotedCount,
                    revokedCount,
                    reportedAtUtc,
                    receivedAtUtc,
                    ingestedAtUtc);
            }
            catch
            {
                if (tx != null && !tx.IsCompleted)
                {
                    await tx.RollbackAsync(cancellationToken);
                }
                throw;
            }

            return result;
        }

        public async Task<SubmissionAttachmentSecurityScanProcedureResult> ExecuteAttachmentSecurityScanAsync(
            SubmissionAttachmentSecurityScanCommand command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (command.ScanStatus is not (FileSecurityScanStatuses.Passed or FileSecurityScanStatuses.Failed or FileSecurityScanStatuses.Quarantined))
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.ValidationFailed,
                    $"Authoritative attachment scan status '{command.ScanStatus}' must be Passed, Failed, or Quarantined.");
            }

            if (string.IsNullOrWhiteSpace(command.ScannerIdentity) ||
                string.IsNullOrWhiteSpace(command.ScannerName) ||
                string.IsNullOrWhiteSpace(command.EngineVersion) ||
                string.IsNullOrWhiteSpace(command.ScanReportCorrelationId) ||
                string.IsNullOrWhiteSpace(command.ExpectedFileSha256) ||
                !Sha256Regex.IsMatch(command.ExpectedFileSha256.Trim()) ||
                command.ScannerReportedAtUtc == default ||
                command.ResultReceivedAtUtc == default)
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.ValidationFailed,
                    "Authoritative attachment security scan requires valid SHA-256, non-default timestamps, scanner identity, engine version, and correlation ID.");
            }

            await _store.EnsureInitializedAsync(cancellationToken);

            var joinedExistingTx = _transactionManager.HasActiveTransaction;
            await using var tx = joinedExistingTx
                ? null
                : await _transactionManager.BeginTransactionAsync(cancellationToken);

            var scannerIdentity = command.ScannerIdentity.Trim();
            var scannerName = command.ScannerName.Trim();
            var expectedSha = command.ExpectedFileSha256.Trim().ToLowerInvariant();
            var correlationId = command.ScanReportCorrelationId.Trim();
            var ingestedAtUtc = DateTime.UtcNow;

            try
            {
                TrustedSecurityScannerIdentity? trusted = null;
                UnitSubmissionAttachment? attachment = null;

                _concurrency.ExecuteUnderReadLock(() =>
                {
                    trusted = _store.WorkingState.TrustedSecurityScannerIdentities.FirstOrDefault(t =>
                        string.Equals(t.ScannerIdentity, scannerIdentity, StringComparison.Ordinal));
                    attachment = _store.WorkingState.UnitSubmissionAttachments.FirstOrDefault(a => a.Id == command.AttachmentId);
                });

                if (trusted == null ||
                    !trusted.IsActive ||
                    !string.Equals(trusted.ApprovedScannerName, scannerName, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(trusted.BoundDbRole) ||
                    ForbiddenScannerBoundRoles.Contains(trusted.BoundDbRole.Trim()))
                {
                    throw new SubmissionForbiddenException(
                        SubmissionErrorCodes.ForbiddenRole,
                        $"Scanner identity '{scannerIdentity}' ({scannerName}) is missing, inactive, unapproved, or bound to a forbidden role.");
                }

                if (attachment == null)
                {
                    throw new SubmissionNotFoundException(
                        SubmissionErrorCodes.AttachmentNotFound,
                        $"Submission attachment '{command.AttachmentId}' was not found.");
                }

                if (attachment.IsRemoved)
                {
                    throw new SubmissionConflictException(
                        SubmissionErrorCodes.InvalidStateTransition,
                        $"Removed submission attachment '{attachment.Id}' cannot receive authoritative scan results.");
                }

                if (!string.Equals(attachment.FileSecurityScanStatus, FileSecurityScanStatuses.PendingScan, StringComparison.Ordinal))
                {
                    throw new SubmissionConflictException(
                        SubmissionErrorCodes.InvalidStateTransition,
                        $"Submission attachment '{attachment.Id}' already has terminal scan status '{attachment.FileSecurityScanStatus}'.");
                }

                if (!string.Equals(attachment.Sha256Hash, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    throw new SubmissionValidationException(
                        SubmissionErrorCodes.ValidationFailed,
                        $"Scanner SHA-256 '{expectedSha}' does not match attachment '{attachment.Id}' SHA-256 '{attachment.Sha256Hash}'.");
                }

                var reportedAtUtc = EnsureUtc(command.ScannerReportedAtUtc);
                var receivedAtUtc = EnsureUtc(command.ResultReceivedAtUtc);

                _concurrency.ExecuteUnderStateMutationLock(() =>
                {
                    if (_store.WorkingState.UnitSubmissionAttachmentScanEvents.Any(e =>
                        string.Equals(e.ScanReportCorrelationId, correlationId, StringComparison.Ordinal)))
                    {
                        throw new SubmissionConflictException(
                            SubmissionErrorCodes.IdempotencyConflict,
                            $"Duplicate attachment scan correlation ID '{correlationId}'.");
                    }

                    attachment.FileSecurityScanStatus = command.ScanStatus;
                    attachment.ScannerIdentity = scannerIdentity;
                    attachment.ScannerName = scannerName;
                    attachment.ScannerEngineVersion = command.EngineVersion.Trim();
                    attachment.ScannerDefinitionVersion = string.IsNullOrWhiteSpace(command.DefinitionVersion)
                        ? null
                        : command.DefinitionVersion.Trim();
                    attachment.ScannedFileSha256 = expectedSha;
                    attachment.ScanReportCorrelationId = correlationId;
                    attachment.SecurityScannedAtUtc = reportedAtUtc;
                    attachment.SecurityScanReceivedAtUtc = receivedAtUtc;
                    attachment.SecurityScanNotes = command.Notes;

                    _store.WorkingState.UnitSubmissionAttachmentScanEvents.Add(new UnitSubmissionAttachmentScanEvent
                    {
                        Id = Guid.NewGuid(),
                        AttachmentId = attachment.Id,
                        ScanStatus = command.ScanStatus,
                        ScannerIdentity = scannerIdentity,
                        ScannerName = scannerName,
                        ScannerEngineVersion = attachment.ScannerEngineVersion,
                        ScannerDefinitionVersion = attachment.ScannerDefinitionVersion,
                        ScannedFileSha256 = expectedSha,
                        ScanReportCorrelationId = correlationId,
                        ScannerReportedAtUtc = reportedAtUtc,
                        ResultReceivedAtUtc = receivedAtUtc,
                        EventIngestedAtUtc = ingestedAtUtc,
                        Notes = command.Notes
                    });
                });

                if (tx != null)
                {
                    await tx.CommitAsync(cancellationToken);
                }
                else
                {
                    await _transactionManager.PersistChangesAsync(cancellationToken);
                }

                return new SubmissionAttachmentSecurityScanProcedureResult(
                    attachment.Id,
                    attachment.FileSecurityScanStatus,
                    reportedAtUtc,
                    receivedAtUtc,
                    ingestedAtUtc);
            }
            catch
            {
                if (tx != null && !tx.IsCompleted)
                {
                    await tx.RollbackAsync(cancellationToken);
                }
                throw;
            }
        }

        private static DateTime EnsureUtc(DateTime value)
            => value.Kind switch
            {
                DateTimeKind.Utc => value,
                DateTimeKind.Local => value.ToUniversalTime(),
                _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
            };
    }
}

