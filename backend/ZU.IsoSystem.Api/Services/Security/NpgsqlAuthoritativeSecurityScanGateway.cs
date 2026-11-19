using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.Configuration;

namespace ZU.IsoSystem.Api.Services.Security
{
    /// <summary>
    /// Invokes <c>public.fn_record_authoritative_security_scan</c> inside an explicit transaction
    /// over a dedicated scanner database connection bound to <c>zu_iso_scanner_service</c>.
    /// Refuses execution if scanner credentials are missing, match the ordinary application role,
    /// or use forbidden application/default identities.
    /// </summary>
    public sealed class NpgsqlAuthoritativeSecurityScanGateway : IAuthoritativeSecurityScanGateway, ISubmissionAttachmentSecurityScanGateway
    {
        private static readonly HashSet<string> ForbiddenScannerUsernames = new(StringComparer.OrdinalIgnoreCase)
        {
            "zu_iso_user",
            "zu_iso_test_user",
            "postgres",
            "public"
        };

        private readonly SecurityScannerDatabaseSettings _settings;
        private readonly ILogger<NpgsqlAuthoritativeSecurityScanGateway> _logger;
        private readonly Func<string, DbConnection> _connectionFactory;

        public NpgsqlAuthoritativeSecurityScanGateway(
            IOptions<SecurityScannerDatabaseSettings> settings,
            ILogger<NpgsqlAuthoritativeSecurityScanGateway> logger)
            : this(settings, logger, cs => new NpgsqlConnection(cs))
        {
        }

        internal NpgsqlAuthoritativeSecurityScanGateway(
            IOptions<SecurityScannerDatabaseSettings> settings,
            ILogger<NpgsqlAuthoritativeSecurityScanGateway> logger,
            Func<string, DbConnection> connectionFactory)
        {
            _settings = settings?.Value ?? throw new ArgumentNullException(nameof(settings));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
        }

        public async Task<AuthoritativeSecurityScanProcedureResult> ExecuteAuthoritativeSecurityScanAsync(
            AuthoritativeSecurityScanCommand command,
            CancellationToken cancellationToken = default)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));

            if (command.ScannerReportedAtUtc == default || command.ResultReceivedAtUtc == default)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.ScannerProvenanceInvalid,
                    "طوابع الوقت المبلّغة من الماسح ووقت استلام النتيجة إلزامية ولا يمكن تمرير قيم افتراضية فارغة.");
            }

            var scannerConnStr = ValidateAndGetScannerConnectionString();
            var requiredRole = string.IsNullOrWhiteSpace(_settings.RequiredCapabilityRole)
                ? "zu_iso_scanner_service"
                : _settings.RequiredCapabilityRole.Trim();

            await using var conn = _connectionFactory(scannerConnStr);
            await conn.OpenAsync(cancellationToken);

            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                await VerifyScannerDatabaseSessionRoleAsync(conn, tx, requiredRole, cancellationToken);

                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandTimeout = Math.Clamp(_settings.CommandTimeoutSeconds, 5, 120);
                cmd.CommandType = CommandType.Text;
                cmd.CommandText = @"
SELECT version_id,
       resulting_scan_status,
       resulting_lifecycle_status,
       promoted_mapping_count,
       revoked_mapping_count,
       scanner_reported_at_utc,
       result_received_at_utc,
       event_ingested_at_utc
FROM public.fn_record_authoritative_security_scan(
    @p_evidence_version_id,
    @p_scan_status,
    @p_scanner_identity,
    @p_scanner_name,
    @p_scanner_engine_version,
    @p_scanner_definition_version,
    @p_expected_file_sha256,
    @p_scan_report_correlation_id,
    @p_scanned_at_utc,
    @p_result_received_at_utc,
    @p_notes
);";

                AddParameter(cmd, "@p_evidence_version_id", DbType.Guid, command.EvidenceVersionId);
                AddParameter(cmd, "@p_scan_status", DbType.String, command.ScanStatus);
                AddParameter(cmd, "@p_scanner_identity", DbType.String, command.ScannerIdentity);
                AddParameter(cmd, "@p_scanner_name", DbType.String, command.ScannerName);
                AddParameter(cmd, "@p_scanner_engine_version", DbType.String, command.EngineVersion);
                AddParameter(cmd, "@p_scanner_definition_version", DbType.String, (object?)command.DefinitionVersion ?? DBNull.Value);
                AddFixedCharParameter(cmd, "@p_expected_file_sha256", command.ExpectedFileSha256);
                AddParameter(cmd, "@p_scan_report_correlation_id", DbType.String, command.ScanReportCorrelationId);
                AddTimestampTzParameter(cmd, "@p_scanned_at_utc", command.ScannerReportedAtUtc);
                AddTimestampTzParameter(cmd, "@p_result_received_at_utc", command.ResultReceivedAtUtc);
                AddParameter(cmd, "@p_notes", DbType.String, (object?)command.Notes ?? DBNull.Value);

                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken))
                {
                    throw new EvidenceConflictException(
                        EvidenceErrorCodes.VersionNotFound,
                        "لم يُرجِع الإجراء المعتمد fn_record_authoritative_security_scan أي نتيجة لنسخة الدليل.");
                }

                var result = new AuthoritativeSecurityScanProcedureResult(
                    VersionId: reader.GetGuid(0),
                    ResultingScanStatus: reader.GetString(1),
                    ResultingLifecycleStatus: reader.GetString(2),
                    PromotedMappingCount: reader.GetInt32(3),
                    RevokedMappingCount: reader.GetInt32(4),
                    ScannerReportedAtUtc: reader.GetDateTime(5),
                    ResultReceivedAtUtc: reader.GetDateTime(6),
                    EventIngestedAtUtc: reader.GetDateTime(7));

                await reader.CloseAsync();
                await tx.CommitAsync(cancellationToken);

                _logger.LogInformation(
                    "Authoritative security scan procedure committed for version '{VersionId}' -> ScanStatus={ScanStatus}, Lifecycle={LifecycleStatus}, Promoted={Promoted}, Revoked={Revoked}.",
                    result.VersionId,
                    result.ResultingScanStatus,
                    result.ResultingLifecycleStatus,
                    result.PromotedMappingCount,
                    result.RevokedMappingCount);

                return result;
            }
            catch (PostgresException pgEx)
            {
                await tx.RollbackAsync(cancellationToken);
                throw MapPostgresException(pgEx);
            }
            catch (EvidenceException)
            {
                await tx.RollbackAsync(cancellationToken);
                throw;
            }
            catch
            {
                await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public async Task<SubmissionAttachmentSecurityScanProcedureResult> ExecuteAttachmentSecurityScanAsync(
            SubmissionAttachmentSecurityScanCommand command,
            CancellationToken cancellationToken = default)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));

            if (command.ScannerReportedAtUtc == default || command.ResultReceivedAtUtc == default)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.ScannerProvenanceInvalid,
                    "طوابع الوقت المبلّغة من الماسح ووقت استلام النتيجة إلزامية ولا يمكن تمرير قيم افتراضية فارغة.");
            }

            var scannerConnStr = ValidateAndGetScannerConnectionString();
            var requiredRole = string.IsNullOrWhiteSpace(_settings.RequiredCapabilityRole)
                ? "zu_iso_scanner_service"
                : _settings.RequiredCapabilityRole.Trim();

            await using var conn = _connectionFactory(scannerConnStr);
            await conn.OpenAsync(cancellationToken);

            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                await VerifyScannerDatabaseSessionRoleAsync(conn, tx, requiredRole, cancellationToken);

                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandTimeout = Math.Clamp(_settings.CommandTimeoutSeconds, 5, 120);
                cmd.CommandType = CommandType.Text;
                cmd.CommandText = @"
SELECT attachment_id,
       resulting_scan_status,
       scanner_reported_at_utc,
       result_received_at_utc,
       event_ingested_at_utc
FROM public.fn_record_submission_attachment_security_scan(
    @p_attachment_id,
    @p_scan_status,
    @p_scanner_identity,
    @p_scanner_name,
    @p_scanner_engine_version,
    @p_scanner_definition_version,
    @p_expected_file_sha256,
    @p_scan_report_correlation_id,
    @p_scanned_at_utc,
    @p_result_received_at_utc,
    @p_notes
);";

                AddParameter(cmd, "@p_attachment_id", DbType.Guid, command.AttachmentId);
                AddParameter(cmd, "@p_scan_status", DbType.String, command.ScanStatus);
                AddParameter(cmd, "@p_scanner_identity", DbType.String, command.ScannerIdentity);
                AddParameter(cmd, "@p_scanner_name", DbType.String, command.ScannerName);
                AddParameter(cmd, "@p_scanner_engine_version", DbType.String, command.EngineVersion);
                AddParameter(cmd, "@p_scanner_definition_version", DbType.String, (object?)command.DefinitionVersion ?? DBNull.Value);
                AddFixedCharParameter(cmd, "@p_expected_file_sha256", command.ExpectedFileSha256);
                AddParameter(cmd, "@p_scan_report_correlation_id", DbType.String, command.ScanReportCorrelationId);
                AddTimestampTzParameter(cmd, "@p_scanned_at_utc", command.ScannerReportedAtUtc);
                AddTimestampTzParameter(cmd, "@p_result_received_at_utc", command.ResultReceivedAtUtc);
                AddParameter(cmd, "@p_notes", DbType.String, (object?)command.Notes ?? DBNull.Value);

                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken))
                {
                    throw new EvidenceConflictException(
                        EvidenceErrorCodes.VersionNotFound,
                        "لم يُرجِع الإجراء المعتمد fn_record_submission_attachment_security_scan أي نتيجة للمرفق.");
                }

                var result = new SubmissionAttachmentSecurityScanProcedureResult(
                    AttachmentId: reader.GetGuid(0),
                    ResultingScanStatus: reader.GetString(1),
                    ScannerReportedAtUtc: reader.GetDateTime(2),
                    ResultReceivedAtUtc: reader.GetDateTime(3),
                    EventIngestedAtUtc: reader.GetDateTime(4));

                await reader.CloseAsync();
                await tx.CommitAsync(cancellationToken);

                _logger.LogInformation(
                    "Authoritative submission attachment security scan committed for attachment '{AttachmentId}' -> ScanStatus={ScanStatus}.",
                    result.AttachmentId,
                    result.ResultingScanStatus);

                return result;
            }
            catch (PostgresException pgEx)
            {
                await tx.RollbackAsync(cancellationToken);
                throw MapPostgresException(pgEx);
            }
            catch (EvidenceException)
            {
                await tx.RollbackAsync(cancellationToken);
                throw;
            }
            catch
            {
                await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }

        private string ValidateAndGetScannerConnectionString()
        {
            if (string.IsNullOrWhiteSpace(_settings.ConnectionString))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScannerConnectionNotConfigured,
                    "سلسلة الاتصال المخصصة لخدمة الماسح الأمني غير مهيأة (ISO_SCANNER_DATABASE_CONNECTION_STRING / ConnectionStrings:SecurityScannerDatabase). يُحظر تنفيذ تعديلات الفحص الأمني عبر اتصال التطبيق الاعتيادي.");
            }

            NpgsqlConnectionStringBuilder scannerBuilder;
            try
            {
                scannerBuilder = new NpgsqlConnectionStringBuilder(_settings.ConnectionString);
            }
            catch (Exception ex)
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScannerConnectionNotConfigured,
                    $"سلسلة اتصال الماسح الأمني غير صالحة: {ex.Message}");
            }

            var scannerUsername = (scannerBuilder.Username ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(scannerUsername) || ForbiddenScannerUsernames.Contains(scannerUsername))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScannerAuthorizationRequired,
                    $"هوية قاعدة بيانات الماسح '{scannerUsername}' مرفوضة: يجب استخدام حساب خدمة مخصص غير حساب التطبيق الاعتيادي أو postgres.");
            }

            if (!string.IsNullOrWhiteSpace(_settings.OrdinaryApplicationConnectionString))
            {
                var appBuilder = new NpgsqlConnectionStringBuilder(_settings.OrdinaryApplicationConnectionString);
                var appUsername = (appBuilder.Username ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(appUsername) &&
                    string.Equals(scannerUsername, appUsername, StringComparison.OrdinalIgnoreCase))
                {
                    throw new EvidenceAccessDeniedException(
                        EvidenceErrorCodes.ScannerAuthorizationRequired,
                        $"انتهاك عزل الصلاحيات: حساب اتصال الماسح '{scannerUsername}' مطابق لحساب التطبيق الاعتيادي.");
                }
            }

            return scannerBuilder.ConnectionString;
        }

        private static async Task VerifyScannerDatabaseSessionRoleAsync(
            DbConnection conn,
            DbTransaction tx,
            string requiredRole,
            CancellationToken cancellationToken)
        {
            await using var checkCmd = conn.CreateCommand();
            checkCmd.Transaction = tx;
            checkCmd.CommandType = CommandType.Text;
            checkCmd.CommandText = @"
SELECT session_user::text,
       CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @p_req_role)
            THEN pg_has_role(session_user, @p_req_role, 'MEMBER')
            ELSE FALSE END,
       CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user')
            THEN pg_has_role(session_user, 'zu_iso_test_user', 'MEMBER')
            ELSE FALSE END,
       CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user')
            THEN pg_has_role(session_user, 'zu_iso_user', 'MEMBER')
            ELSE FALSE END;";
            AddParameter(checkCmd, "@p_req_role", DbType.String, requiredRole);

            await using var reader = await checkCmd.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScannerAuthorizationRequired,
                    "تعذر التحقق من هوية جلسة الماسح الأمني في قاعدة البيانات.");
            }

            var sessionRole = reader.GetString(0);
            var hasScannerRole = reader.GetBoolean(1);
            var isTestUser = !reader.IsDBNull(2) && reader.GetBoolean(2);
            var isAppUser = !reader.IsDBNull(3) && reader.GetBoolean(3);

            if (!hasScannerRole || isTestUser || isAppUser || ForbiddenScannerUsernames.Contains(sessionRole))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScannerAuthorizationRequired,
                    $"دور جلسة قاعدة البيانات '{sessionRole}' غير مخول لتنفيذ المسح الأمني المعتمد أو متداخل مع أدوار التطبيق الاعتيادية.");
            }
        }

        private static void AddParameter(DbCommand cmd, string name, DbType dbType, object value)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.DbType = dbType;
            p.Value = value;
            cmd.Parameters.Add(p);
        }

        private static void AddFixedCharParameter(DbCommand cmd, string name, string value)
        {
            if (cmd is NpgsqlCommand npgCmd)
            {
                npgCmd.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Char, 64) { Value = value });
                return;
            }

            AddParameter(cmd, name, DbType.StringFixedLength, value);
        }

        private static void AddTimestampTzParameter(DbCommand cmd, string name, DateTime value)
        {
            var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
            if (cmd is NpgsqlCommand npgCmd)
            {
                npgCmd.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.TimestampTz) { Value = utc });
                return;
            }

            AddParameter(cmd, name, DbType.DateTime, utc);
        }

        private static EvidenceException MapPostgresException(PostgresException pgEx)
        {
            var msg = pgEx.MessageText ?? pgEx.Message;

            if (msg.Contains("EVIDENCE_VERSION_NOT_FOUND", StringComparison.Ordinal) ||
                msg.Contains("P2B_ATTACHMENT_NOT_FOUND", StringComparison.Ordinal))
                return new EvidenceNotFoundException(EvidenceErrorCodes.VersionNotFound, msg);

            if (msg.Contains("EVIDENCE_SCANNER_HASH_MISMATCH", StringComparison.Ordinal) ||
                msg.Contains("P2B_SCANNER_HASH_MISMATCH", StringComparison.Ordinal))
                return new EvidenceConflictException(EvidenceErrorCodes.ScannerHashMismatch, msg);

            if (msg.Contains("EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION", StringComparison.Ordinal) ||
                msg.Contains("P2B_ATTACHMENT_SCAN_IMMUTABLE", StringComparison.Ordinal) ||
                msg.Contains("P2B_ATTACHMENT_REMOVED", StringComparison.Ordinal))
                return new EvidenceConflictException(EvidenceErrorCodes.ImmutableVersionStateModification, msg);

            if (msg.Contains("EVIDENCE_INVALID_SCAN_STATUS", StringComparison.Ordinal) ||
                msg.Contains("P2B_INVALID_SCAN_STATUS", StringComparison.Ordinal))
                return new EvidenceValidationException(EvidenceErrorCodes.InvalidSecurityScanStatus, msg);

            if (msg.Contains("EVIDENCE_SCANNER_PROVENANCE_INVALID", StringComparison.Ordinal) ||
                msg.Contains("P2B_SCANNER_PROVENANCE_INVALID", StringComparison.Ordinal))
                return new EvidenceValidationException(EvidenceErrorCodes.ScannerProvenanceInvalid, msg);

            if (msg.Contains("EVIDENCE_SCANNER_IDENTITY_UNTRUSTED", StringComparison.Ordinal) ||
                msg.Contains("EVIDENCE_SCANNER_ROLE_MISMATCH", StringComparison.Ordinal) ||
                msg.Contains("P2B_SCANNER_IDENTITY_UNTRUSTED", StringComparison.Ordinal) ||
                msg.Contains("P2B_SCANNER_ROLE_MISMATCH", StringComparison.Ordinal))
                return new EvidenceAccessDeniedException(EvidenceErrorCodes.ScannerIdentityUntrusted, msg);

            if (msg.Contains("EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED", StringComparison.Ordinal) ||
                msg.Contains("P2B_SCANNER_AUTHORIZATION_REQUIRED", StringComparison.Ordinal) ||
                pgEx.SqlState == PostgresErrorCodes.InsufficientPrivilege)
                return new EvidenceAccessDeniedException(EvidenceErrorCodes.ScannerAuthorizationRequired, msg);

            if (pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
                return new EvidenceConflictException(EvidenceErrorCodes.ScannerProvenanceInvalid, msg);

            return new EvidenceConflictException(EvidenceErrorCodes.ScannerProvenanceInvalid, msg);
        }
    }
}
