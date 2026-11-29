using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Services
{
    public class AuditService : IAuditService
    {
        private readonly IsoDbContext _db;
        private readonly IInstitutionalCompliancePolicy _compliancePolicy;
        private readonly InstitutionalAuthorizationSettings? _authSettings;

        public AuditService(
            IsoDbContext db,
            IInstitutionalCompliancePolicy? compliancePolicy = null,
            IOptions<InstitutionalAuthorizationSettings>? authOptions = null)
        {
            _db = db;
            _compliancePolicy = compliancePolicy ?? new InstitutionalCompliancePolicy();
            _authSettings = authOptions?.Value;
        }

        public async Task<List<AuditItemDto>> GetAuditsAsync(AuditFilterDto? filter = null)
        {
            var query = _db.Audits
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Include(a => a.LeadAuditorUser)
                .Include(a => a.AuditCycle)
                .AsQueryable();

            if (filter != null)
            {
                // 1. Mandatory Server Authorization Predicate (Base Authorized Set)
                if (filter.EnforceOwnershipScope)
                {
                    query = query.Where(a => 
                        (filter.AuthorizedLeadAuditorUserId.HasValue && a.LeadAuditorUserId == filter.AuthorizedLeadAuditorUserId.Value) ||
                        (filter.AuthorizedUnitId.HasValue && a.OrganizationalUnitId == filter.AuthorizedUnitId.Value)
                    );
                }

                // 2. User-Supplied Conjunction Filters (Narrowing Only)
                if (!string.IsNullOrWhiteSpace(filter.Status))
                {
                    query = query.Where(a => a.CurrentStatus == filter.Status);
                }
                if (filter.UnitId.HasValue)
                {
                    query = query.Where(a => a.OrganizationalUnitId == filter.UnitId.Value);
                }
                if (filter.StandardId.HasValue)
                {
                    query = query.Where(a => a.IsoStandardId == filter.StandardId.Value);
                }
            }

            var audits = await query
                .OrderByDescending(a => a.CreatedAtUtc)
                .ToListAsync();

            return audits.Select(a => MapToItemDto(a, false)).ToList();
        }

        public async Task<AuditDetailDto?> GetAuditByIdAsync(Guid id)
        {
            var a = await _db.Audits
                .Include(x => x.OrganizationalUnit)
                .Include(x => x.IsoStandard)
                .Include(x => x.LeadAuditorUser)
                .Include(x => x.AuditCycle)
                .Include(x => x.ScopeSnapshot)
                .Include(x => x.OfficialReport)
                .Include(x => x.Transitions)
                    .ThenInclude(t => t.TriggeredByUser)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (a == null) return null;

            var dto = new AuditDetailDto
            {
                Id = a.Id,
                AuditCycleId = a.AuditCycleId,
                AuditCycleCode = a.AuditCycle?.Code,
                OrganizationalUnitId = a.OrganizationalUnitId,
                OrganizationalUnitCode = a.OrganizationalUnit.Code,
                OrganizationalUnitNameAr = a.OrganizationalUnit.NameAr,
                OrganizationalUnitNameEn = a.OrganizationalUnit.NameEn,
                UnitType = a.OrganizationalUnit.UnitType,
                IsoStandardId = a.IsoStandardId,
                StandardCode = a.IsoStandard.Code,
                StandardTitleAr = a.IsoStandard.TitleAr,
                CurrentStatus = a.CurrentStatus,
                StartDate = a.StartDate,
                EndDate = a.EndDate,
                LeadAuditorUserId = a.LeadAuditorUserId,
                LeadAuditorNameAr = a.LeadAuditorUser?.FullNameAr,
                LeadAuditorEmail = a.LeadAuditorUser?.Email,
                ClosureSummary = a.ClosureSummary,
                FinalComplianceRating = a.FinalComplianceRating,
                ClosedAtUtc = a.ClosedAtUtc,
                CreatedAtUtc = a.CreatedAtUtc,
                IsScopeRatified = a.ScopeSnapshot != null,
                ScopeRatifiedAtUtc = a.ScopeSnapshot?.RatifiedAtUtc,
                ScopeSnapshotSha256 = a.ScopeSnapshot?.ScopeSnapshotSha256,
                IsOfficialReportFinalized = string.Equals(a.OfficialReport?.ReportStatus, "Finalized", StringComparison.OrdinalIgnoreCase),
                OfficialReportNumber = a.OfficialReport?.ReportNumber,
                Transitions = a.Transitions
                    .OrderBy(t => t.TransitionedAtUtc)
                    .Select(t => new AuditTransitionHistoryDto
                    {
                        Id = t.Id,
                        FromStatus = t.FromStatus,
                        ToStatus = t.ToStatus,
                        TriggeredByNameAr = t.TriggeredByUser?.FullNameAr ?? "مدير الجودة",
                        TransitionedAtUtc = t.TransitionedAtUtc,
                        Reason = t.Reason,
                        IdempotencyKey = t.IdempotencyKey
                    }).ToList()
            };

            return dto;
        }

        public async Task<AuditItemDto> CreateAuditAsync(CreateAuditRequest request, Guid currentUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, currentUserId);
            // 1. Validate Target Unit
            var unit = await _db.OrganizationalUnits.FindAsync(request.OrganizationalUnitId);
            if (unit == null || !unit.IsActive)
            {
                throw new ArgumentException("الوحدة التنظيمية المحددة غير موجودة أو معطلة");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(unit))
            {
                throw new AuditScopeException($"الوحدة التنظيمية المحددة ('{unit.Code}') ليست ضمن الكيانات التشغيلية المعتمدة في النظام.");
            }

            // 2. Validate ISO Standard
            var standard = await _db.IsoStandards.FindAsync(request.IsoStandardId);
            if (standard == null || !standard.IsActive)
            {
                throw new ArgumentException("المعيار المرجعي المحدد غير موجود أو غير نشط");
            }

            // 3. Validate Date Range
            if (request.EndDate.Date < request.StartDate.Date)
            {
                throw new ArgumentException("تاريخ نهاية التدقيق لا يمكن أن يسبق تاريخ البدء");
            }

            // 4. Optional Lead Auditor metadata (V1 QM-exclusive governance does not require Lead Auditor or ROLE_LEAD_AUDITOR)
            User? leadAuditor = null;
            if (request.LeadAuditorUserId.HasValue)
            {
                if (request.LeadAuditorUserId.Value == Guid.Empty)
                {
                    throw new ArgumentException("معرف المستخدم الاختياري المحدد غير صالح.");
                }

                leadAuditor = await _db.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == request.LeadAuditorUserId.Value && u.IsActive);

                if (leadAuditor == null)
                {
                    throw new ArgumentException("المستخدم المحدد غير موجود أو حسابه غير نشط.");
                }
            }

            // 5. Idempotency Key Handling
            var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? $"CREATE_AUDIT_{request.OrganizationalUnitId}_{request.IsoStandardId}_{request.StartDate:yyyyMMdd}_{request.EndDate:yyyyMMdd}"
                : request.IdempotencyKey.Trim();

            // First check: query existing transition by idempotency key
            var existingTransition = await _db.WorkflowTransitions
                .Include(t => t.Audit)
                    .ThenInclude(a => a.OrganizationalUnit)
                .Include(t => t.Audit)
                    .ThenInclude(a => a.IsoStandard)
                .Include(t => t.Audit)
                    .ThenInclude(a => a.LeadAuditorUser)
                .Include(t => t.Audit)
                    .ThenInclude(a => a.AuditCycle)
                .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey);

            if (existingTransition != null)
            {
                // Validate that the replayed request matches the original audit payload
                ValidatePayloadMatch(request, existingTransition);

                // Idempotent Return: Return already existing audit without creating duplicate
                return MapToItemDto(existingTransition.Audit, isReplay: true);
            }

            // 6. Active Audit Cycle Assignment
            Guid? cycleId = request.AuditCycleId;
            if (cycleId.HasValue)
            {
                var suppliedCycle = cycleId.Value == Guid.Empty
                    ? null
                    : await _db.AuditCycles.FindAsync(cycleId.Value);
                if (suppliedCycle == null || !suppliedCycle.IsActive)
                {
                    throw new ArgumentException("دورة التدقيق المحددة غير موجودة أو غير نشطة ولا يمكن جدولة تدقيق عليها.");
                }
            }
            else
            {
                var activeCycle = await _db.AuditCycles
                    .Where(c => c.IsActive)
                    .OrderByDescending(c => c.StartDate)
                    .FirstOrDefaultAsync();
                cycleId = activeCycle?.Id;
            }

            // 7. Initial Status Logic (Ready if Lead Auditor is assigned, otherwise Draft)
            var initialStatus = request.LeadAuditorUserId.HasValue ? "Ready" : "Draft";

            // 7b. Stage 1 V2 Institutional Checklist Binding (Create-Time)
            var allChecklists = await _db.InstitutionalChecklists
                .AsNoTracking()
                .Select(c => new { c.Id, c.IsActive })
                .ToListAsync();

            Guid? boundChecklistId = null;
            if (allChecklists.Count > 0)
            {
                var activeChecklists = allChecklists.Where(c => c.IsActive).ToList();
                if (activeChecklists.Count == 0)
                {
                    throw new TransitionValidationException(
                        "NO_ACTIVE_INSTITUTIONAL_CHECKLIST",
                        "توجد قوائم تدقيق مؤسسية مسجلة ولكن لا توجد قائمة نشطة لربط عملية التدقيق الجديدة بها.");
                }
                if (activeChecklists.Count > 1)
                {
                    throw new TransitionValidationException(
                        "MULTIPLE_ACTIVE_CHECKLISTS",
                        "توجد أكثر من قائمة تدقيق مؤسسية نشطة في الوقت نفسه؛ يجب وجود قائمة نشطة واحدة فقط.");
                }
                boundChecklistId = activeChecklists[0].Id;
            }

            // 8. Create Audit Record
            var audit = new Audit
            {
                Id = Guid.NewGuid(),
                AuditCycleId = cycleId,
                OrganizationalUnitId = request.OrganizationalUnitId,
                IsoStandardId = request.IsoStandardId,
                InstitutionalChecklistId = boundChecklistId,
                CurrentStatus = initialStatus,
                StartDate = request.StartDate.Date,
                EndDate = request.EndDate.Date,
                LeadAuditorUserId = request.LeadAuditorUserId,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.Audits.Add(audit);

            // 9. Record Initial State Transition (Append-Only Log with Canonical Payload & Fingerprint)
            var normalizedScope = (request.ScopeDescription ?? string.Empty).Trim();
            var fingerprint = ComputeRequestFingerprint(request);
            var metadataObj = new
            {
                scope = normalizedScope,
                request_fingerprint = fingerprint,
                canonical_payload = new
                {
                    unitId = request.OrganizationalUnitId,
                    standardId = request.IsoStandardId,
                    cycleId = cycleId,
                    startDate = request.StartDate.Date.ToString("yyyy-MM-dd"),
                    endDate = request.EndDate.Date.ToString("yyyy-MM-dd"),
                    leadAuditorId = request.LeadAuditorUserId,
                    scope = normalizedScope
                }
            };

            var transition = new WorkflowTransition
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                FromStatus = "None",
                ToStatus = initialStatus,
                TriggeredByUserId = currentUserId,
                TransitionedAtUtc = DateTime.UtcNow,
                Reason = "جدولة عملية تدقيق إداري جديدة واعتماد نطاق التدقيق",
                IdempotencyKey = idempotencyKey,
                Metadata = JsonSerializer.Serialize(metadataObj)
            };

            _db.WorkflowTransitions.Add(transition);

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (
                ex is ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonStorageConstraintException jsEx && jsEx.SqlState == "23505" && jsEx.ConstraintName == "uq_transition_idempotency")
            {
                if (_db.SupportsEntityTracking)
                {
                    // Detach dependent WorkflowTransition before principal Audit to avoid EF Core required-relationship severance InvalidOperationException
                    _db.Entry(transition).State = EntityState.Detached;
                    _db.Entry(audit).State = EntityState.Detached;
                }

                // Query the winning concurrent record
                var winningTransition = await _db.WorkflowTransitions
                    .Include(t => t.Audit)
                        .ThenInclude(a => a.OrganizationalUnit)
                    .Include(t => t.Audit)
                        .ThenInclude(a => a.IsoStandard)
                    .Include(t => t.Audit)
                        .ThenInclude(a => a.LeadAuditorUser)
                    .Include(t => t.Audit)
                        .ThenInclude(a => a.AuditCycle)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey);

                if (winningTransition == null)
                {
                    throw;
                }

                // Strictly validate that the competing concurrent request matches the winner
                ValidatePayloadMatch(request, winningTransition);

                return MapToItemDto(winningTransition.Audit, isReplay: true);
            }

            // Map and return
            audit.OrganizationalUnit = unit;
            audit.IsoStandard = standard;
            audit.LeadAuditorUser = leadAuditor;

            return MapToItemDto(audit, isReplay: false);
        }

        public async Task<AuditDetailDto> AssignLeadAuditorAsync(Guid auditId, AssignLeadAuditorRequest request, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            // V1 Final Operating Model: Lead Auditor operational assignment is retired.
            // Official audit management is exclusively under Quality Manager governance.
            throw new TransitionValidationException(
                "LEAD_AUDITOR_ASSIGNMENT_RETIRED",
                "تعيين المدقق الرئيس لم يعد متاحاً كإجراء تشغيلي في النسخة V1، حيث تقع إدارة عمليات التدقيق بالكامل تحت المسؤولية الحصرية لمدير الجودة.");
        }

        private static string ComputeRequestFingerprint(CreateAuditRequest request)
        {
            var canonical = string.Join("|",
                request.OrganizationalUnitId.ToString("D").ToLowerInvariant(),
                request.IsoStandardId.ToString("D").ToLowerInvariant(),
                request.AuditCycleId?.ToString("D").ToLowerInvariant() ?? string.Empty,
                request.StartDate.Date.ToString("yyyy-MM-dd"),
                request.EndDate.Date.ToString("yyyy-MM-dd"),
                request.LeadAuditorUserId?.ToString("D").ToLowerInvariant() ?? string.Empty,
                (request.ScopeDescription ?? string.Empty).Trim()
            );

            using var sha = SHA256.Create();
            var hashBytes = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        private static void ValidatePayloadMatch(CreateAuditRequest request, WorkflowTransition existingTransition)
        {
            var existingAudit = existingTransition.Audit;
            if (existingAudit == null)
            {
                throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا بدون سجل تدقيق مرتبط.");
            }

            // 1. OrganizationalUnitId
            if (existingAudit.OrganizationalUnitId != request.OrganizationalUnitId)
            {
                throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا لوحدة تنظيمية مختلفة.");
            }

            // 2. IsoStandardId
            if (existingAudit.IsoStandardId != request.IsoStandardId)
            {
                throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا لمعيار ISO مختلف.");
            }

            // 3. StartDate
            if (existingAudit.StartDate.Date != request.StartDate.Date)
            {
                throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا لتاريخ بدء مختلف.");
            }

            // 4. EndDate
            if (existingAudit.EndDate.Date != request.EndDate.Date)
            {
                throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا لتاريخ نهاية مختلف.");
            }

            // 5. LeadAuditorUserId
            if (existingAudit.LeadAuditorUserId != request.LeadAuditorUserId)
            {
                throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا لمدقق رئيس مختلف.");
            }

            // 6. AuditCycleId (if specified in incoming request)
            if (request.AuditCycleId.HasValue && existingAudit.AuditCycleId != request.AuditCycleId.Value)
            {
                throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا لدورة تدقيق مختلفة.");
            }

            // 7. ScopeDescription & Request Fingerprint from Metadata
            var incomingScope = (request.ScopeDescription ?? string.Empty).Trim();
            var incomingFingerprint = ComputeRequestFingerprint(request);

            if (!string.IsNullOrWhiteSpace(existingTransition.Metadata))
            {
                try
                {
                    using var doc = JsonDocument.Parse(existingTransition.Metadata);
                    var root = doc.RootElement;

                    // Check fingerprint if present
                    if (root.TryGetProperty("request_fingerprint", out var fpProp))
                    {
                        var storedFingerprint = fpProp.GetString();
                        if (!string.IsNullOrEmpty(storedFingerprint) && !string.Equals(storedFingerprint, incomingFingerprint, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا ببيانات تدقيق غير متطابقة.");
                        }
                    }

                    // Check scope property
                    string storedScope = string.Empty;
                    if (root.TryGetProperty("scope", out var scopeProp) && scopeProp.ValueKind == JsonValueKind.String)
                    {
                        storedScope = (scopeProp.GetString() ?? string.Empty).Trim();
                    }

                    if (!string.Equals(storedScope, incomingScope, StringComparison.Ordinal))
                    {
                        throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا بنطاق تدقيق مختلف.");
                    }
                }
                catch (JsonException)
                {
                    if (!string.IsNullOrEmpty(incomingScope))
                    {
                        throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا بنطاق تدقيق مختلف.");
                    }
                }
            }
            else
            {
                // Transition has no metadata: original request had no scope
                if (!string.IsNullOrEmpty(incomingScope))
                {
                    throw new IdempotencyConflictException("مفتاح الأصالة مستخدم مسبقًا بدون نطاق تدقيق بينما يحتوي الطلب الحالي على نطاق.");
                }
            }
        }

        private static AuditItemDto MapToItemDto(Audit a, bool isReplay = false)
        {
            var dto = isReplay ? new IdempotentAuditItemDto { IsReplay = true } : new AuditItemDto();
            dto.Id = a.Id;
            dto.AuditCycleId = a.AuditCycleId;
            dto.AuditCycleCode = a.AuditCycle?.Code;
            dto.OrganizationalUnitId = a.OrganizationalUnitId;
            dto.OrganizationalUnitCode = a.OrganizationalUnit?.Code ?? string.Empty;
            dto.OrganizationalUnitNameAr = a.OrganizationalUnit?.NameAr ?? string.Empty;
            dto.OrganizationalUnitNameEn = a.OrganizationalUnit?.NameEn ?? string.Empty;
            dto.UnitType = a.OrganizationalUnit?.UnitType ?? string.Empty;
            dto.IsoStandardId = a.IsoStandardId;
            dto.StandardCode = a.IsoStandard?.Code ?? string.Empty;
            dto.StandardTitleAr = a.IsoStandard?.TitleAr ?? string.Empty;
            dto.CurrentStatus = a.CurrentStatus;
            dto.StartDate = a.StartDate;
            dto.EndDate = a.EndDate;
            dto.LeadAuditorUserId = a.LeadAuditorUserId;
            dto.LeadAuditorNameAr = a.LeadAuditorUser?.FullNameAr;
            dto.LeadAuditorEmail = a.LeadAuditorUser?.Email;
            dto.ClosureSummary = a.ClosureSummary;
            dto.FinalComplianceRating = a.FinalComplianceRating;
            dto.ClosedAtUtc = a.ClosedAtUtc;
            dto.CreatedAtUtc = a.CreatedAtUtc;
            return dto;
        }

        public async Task<TransitionResult> TransitionAuditAsync(Guid auditId, TransitionAuditRequest request, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            // 1. Sanitize & Normalize Inputs
            var toStatus = (request.ToStatus ?? string.Empty).Trim();
            var normalizedReason = (request.Reason ?? string.Empty).Trim();
            var idempotencyKey = (request.IdempotencyKey ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 100)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.InvalidIdempotencyKey,
                    "مفتاح الأصالة (Idempotency Key) غير صالح أو يتجاوز الحد الأقصى المسموح (100 حرف).");
            }

            // 2. Validate ToStatus against the 9 PostgreSQL check constraint statuses
            var validStatuses = new HashSet<string>(StringComparer.Ordinal)
            {
                "Draft", "Ready", "EvidenceCollection", "Assessment", "QualityReview",
                "CapPlanRequired", "CorrectiveActions", "ReadyForClosure", "Closed"
            };

            if (!validStatuses.Contains(toStatus))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.UnsupportedTargetStatus,
                    $"الحالة المستهدفة '{toStatus}' غير مدعومة في نظام التدقيق.");
            }

            // Compute canonical length-prefixed SHA-256 fingerprint
            var incomingFingerprint = ComputeTransitionFingerprint(auditId, toStatus, normalizedReason, callerUserId);

            // 3. Pre-lock idempotency check
            var existingTransition = await _db.WorkflowTransitions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey);

            if (existingTransition != null)
            {
                return await HandleExistingTransitionAsync(auditId, incomingFingerprint, existingTransition);
            }

            // 4. Begin atomic database transaction (if real relational provider)
            await using var tx = await _db.BeginStorageTransactionAsync();
            try
            {
                // 5. Acquire exclusive row-level lock (FOR UPDATE) via ADO.NET when running on relational provider
                Guid? lockedAuditId = null;
                string? currentStatus = null;
                Guid? leadAuditorUserId = null;
                DateTime? startDate = null;
                DateTime? endDate = null;

                if (_db.IsRealRelationalDatabase)
                {
                    var conn = _db.Database.GetDbConnection();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                        cmd.CommandText = "SELECT id, current_status, lead_auditor_user_id, start_date, end_date FROM audits WHERE id = @id FOR UPDATE;";
                        var pId = cmd.CreateParameter();
                        pId.ParameterName = "@id";
                        pId.Value = auditId;
                        cmd.Parameters.Add(pId);

                        using var reader = await cmd.ExecuteReaderAsync();
                        if (await reader.ReadAsync())
                        {
                            lockedAuditId = reader.GetGuid(0);
                            currentStatus = reader.GetString(1);
                            leadAuditorUserId = reader.IsDBNull(2) ? null : reader.GetGuid(2);
                            startDate = reader.GetDateTime(3);
                            endDate = reader.GetDateTime(4);
                        }
                    }
                }
                else
                {
                    var inMemAudit = await _db.Audits.AsNoTracking().FirstOrDefaultAsync(a => a.Id == auditId);
                    if (inMemAudit != null)
                    {
                        lockedAuditId = inMemAudit.Id;
                        currentStatus = inMemAudit.CurrentStatus;
                        leadAuditorUserId = inMemAudit.LeadAuditorUserId;
                        startDate = inMemAudit.StartDate;
                        endDate = inMemAudit.EndDate;
                    }
                }

                if (!lockedAuditId.HasValue)
                {
                    throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
                }

                // 6. Post-lock idempotency re-check (in case a concurrent request committed while waiting for lock)
                var postLockTransition = await _db.WorkflowTransitions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey);

                if (postLockTransition != null)
                {
                    if (tx != null) await tx.RollbackAsync();
                    return await HandleExistingTransitionAsync(auditId, incomingFingerprint, postLockTransition);
                }

                // 7. Validate State Machine Transitions & Invariants
                await ValidateTransitionRulesAsync(auditId, currentStatus!, toStatus, leadAuditorUserId, startDate, endDate, normalizedReason, request.ClosureSummary, request.FinalComplianceRating);

                // 8. Update Audit Status
                var audit = await _db.Audits.FindAsync(auditId);
                if (audit == null)
                {
                    throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
                }

                audit.CurrentStatus = toStatus;
                if (string.Equals(toStatus, "QualityReview", StringComparison.OrdinalIgnoreCase))
                {
                    await EnsureFrozenScopeSnapshotAsync(auditId, audit.IsoStandardId, callerUserId, normalizedReason);
                }

                if (string.Equals(toStatus, "Closed", StringComparison.OrdinalIgnoreCase))
                {
                    var effectiveSummary = !string.IsNullOrWhiteSpace(request.ClosureSummary)
                        ? request.ClosureSummary.Trim()
                        : normalizedReason;
                    var rating = NormalizeComplianceRating(request.FinalComplianceRating);
                    audit.ClosureSummary = effectiveSummary;
                    audit.FinalComplianceRating = rating;
                    audit.ClosedAtUtc = DateTime.UtcNow;
                    audit.ClosedByUserId = callerUserId;
                }

                // 9. Insert WorkflowTransition record
                var metadataObj = new
                {
                    request_fingerprint = incomingFingerprint,
                    canonical_payload = new
                    {
                        audit_id = auditId,
                        to_status = toStatus,
                        reason = normalizedReason,
                        actor_id = callerUserId
                    }
                };

                var transition = new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    FromStatus = currentStatus!,
                    ToStatus = toStatus,
                    TriggeredByUserId = callerUserId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = normalizedReason,
                    IdempotencyKey = idempotencyKey,
                    Metadata = JsonSerializer.Serialize(metadataObj)
                };

                _db.WorkflowTransitions.Add(transition);

                if (string.Equals(toStatus, "EvidenceCollection", StringComparison.Ordinal) &&
                    audit.OrganizationalUnit != null &&
                    EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
                {
                    var hasExistingRequest = await _db.UnitSubmissionRequests
                        .AnyAsync(r => r.AuditId == auditId);

                    if (!hasExistingRequest)
                    {
                        var reqNow = DateTime.UtcNow;
                        var autoRequestId = Guid.NewGuid();
                        var unitDisplay = string.IsNullOrWhiteSpace(audit.OrganizationalUnit.NameAr)
                            ? audit.OrganizationalUnit.Code
                            : audit.OrganizationalUnit.NameAr;

                        _db.UnitSubmissionRequests.Add(new UnitSubmissionRequest
                        {
                            Id = autoRequestId,
                            AuditId = audit.Id,
                            OrganizationalUnitId = audit.OrganizationalUnitId,
                            UnitCode = audit.OrganizationalUnit.Code,
                            Title = $"طلب تسليم حزمة الأدلة والتقرير — {unitDisplay}",
                            Description = "تم فتح مرحلة جمع الأدلة لعملية التدقيق؛ يرجى تعبئة بيانات التقرير وإرفاق ملفات الأدلة المطلوبة ثم إرسال الحزمة لمدير الجودة.",
                            RequiredReportFieldsJson = "[\"الملخص التنفيذي\",\"الأنشطة والإجراءات المنفذة\"]",
                            RequiredEvidenceDescriptionsJson = "[\"تقرير التدقيق الداخلي أو ملف الأدلة المعتمد\"]",
                            Status = "Requested",
                            DueDate = audit.EndDate.Date,
                            CreatedByUserId = callerUserId,
                            CreatedAtUtc = reqNow,
                            UpdatedAtUtc = reqNow,
                            LatestRevisionId = null,
                            LatestRevisionNumber = 0,
                            IdempotencyKey = $"auto-evcol-{audit.Id:N}",
                            VersionToken = 1
                        });

                        _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
                        {
                            Id = Guid.NewGuid(),
                            SubmissionRequestId = autoRequestId,
                            EventType = "RequestCreated",
                            FromStatus = null,
                            ToStatus = "Requested",
                            RevisionNumber = 0,
                            ActorUserId = callerUserId,
                            ActorRole = QualityManagerAuthorizationGuard.QualityManagerRole,
                            CommentText = "إنشاء طلب تسليم تلقائي عند بدء مرحلة جمع الأدلة",
                            CreatedAtUtc = reqNow
                        });
                    }
                }

                await _db.SaveChangesAsync();
                if (tx != null) await tx.CommitAsync();

                // 10. Fetch and return complete updated detail
                var detailDto = await GetAuditByIdAsync(auditId);
                return new TransitionResult
                {
                    Audit = detailDto!,
                    IsReplay = false
                };
            }
            catch (DbUpdateException ex) when (
                ex is ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonStorageConstraintException jsEx && jsEx.SqlState == "23505" && jsEx.ConstraintName == "uq_transition_idempotency")
            {
                if (tx != null) await tx.RollbackAsync();

                var winningTransition = await _db.WorkflowTransitions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey);

                if (winningTransition == null)
                {
                    throw;
                }

                return await HandleExistingTransitionAsync(auditId, incomingFingerprint, winningTransition);
            }
            catch
            {
                try
                {
                    if (tx != null) await tx.RollbackAsync();
                }
                catch
                {
                    // Suppress secondary rollback errors
                }
                throw;
            }
        }

        public static string ComputeTransitionFingerprint(Guid auditId, string toStatus, string normalizedReason, Guid actorId)
        {
            var auditIdStr = auditId.ToString("D").ToLowerInvariant();
            var toStatusStr = toStatus.Trim();
            var reasonStr = (normalizedReason ?? string.Empty).Trim();
            var actorIdStr = actorId.ToString("D").ToLowerInvariant();

            // Unambiguous canonical length-prefixed encoding:
            var canonical = $"{auditIdStr.Length}:{auditIdStr}|{toStatusStr.Length}:{toStatusStr}|{reasonStr.Length}:{reasonStr}|{actorIdStr.Length}:{actorIdStr}";

            using var sha = SHA256.Create();
            var hashBytes = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        private async Task<TransitionResult> HandleExistingTransitionAsync(Guid auditId, string incomingFingerprint, WorkflowTransition existingTransition)
        {
            // Check if key was reused across different audits
            if (existingTransition.AuditId != auditId)
            {
                throw new TransitionIdempotencyException(
                    AuditTransitionErrorCodes.IdempotencyKeyReusedAcrossEntities,
                    "مفتاح الأصالة مستخدم مسبقًا لعملية تدقيق مختلفة.");
            }

            // Extract fingerprint from metadata
            string? storedFingerprint = null;
            if (!string.IsNullOrWhiteSpace(existingTransition.Metadata))
            {
                try
                {
                    using var doc = JsonDocument.Parse(existingTransition.Metadata);
                    if (doc.RootElement.TryGetProperty("request_fingerprint", out var fpProp))
                    {
                        storedFingerprint = fpProp.GetString();
                    }
                }
                catch (JsonException) { }
            }

            if (storedFingerprint != null)
            {
                if (!string.Equals(storedFingerprint, incomingFingerprint, StringComparison.OrdinalIgnoreCase))
                {
                    throw new TransitionIdempotencyException(
                        AuditTransitionErrorCodes.IdempotencyKeyPayloadMismatch,
                        "مفتاح الأصالة مستخدم مسبقًا بمعاملات انتقال غير متطابقة.");
                }
            }
            else
            {
                // Fallback check on individual fields if metadata lacks fingerprint
                var fallbackFingerprint = ComputeTransitionFingerprint(
                    existingTransition.AuditId,
                    existingTransition.ToStatus,
                    existingTransition.Reason,
                    existingTransition.TriggeredByUserId);

                if (!string.Equals(fallbackFingerprint, incomingFingerprint, StringComparison.OrdinalIgnoreCase))
                {
                    throw new TransitionIdempotencyException(
                        AuditTransitionErrorCodes.IdempotencyKeyPayloadMismatch,
                        "مفتاح الأصالة مستخدم مسبقًا بمعاملات انتقال غير متطابقة.");
                }
            }

            var detail = await GetAuditByIdAsync(auditId);
            return new TransitionResult
            {
                Audit = detail!,
                IsReplay = true
            };
        }

        private string NormalizeComplianceRating(string? rawRating)
        {
            return _compliancePolicy.ValidateOrResolveClosureRating(rawRating);
        }

        private async Task ValidateTransitionRulesAsync(
            Guid auditId,
            string currentStatus,
            string toStatus,
            Guid? leadAuditorUserId,
            DateTime? startDate,
            DateTime? endDate,
            string? normalizedReason = null,
            string? closureSummary = null,
            string? finalComplianceRating = null)
        {
            var auditUnit = await _db.Audits
                .Where(a => a.Id == auditId)
                .Select(a => new
                {
                    UnitId = a.OrganizationalUnitId,
                    UnitCode = a.OrganizationalUnit.Code,
                    UnitType = a.OrganizationalUnit.UnitType,
                    UnitIsActive = a.OrganizationalUnit.IsActive
                })
                .FirstOrDefaultAsync();

            if (auditUnit == null || !auditUnit.UnitIsActive ||
                ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(auditUnit.UnitCode, auditUnit.UnitType) == null)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.ScopeViolation,
                    $"الوحدة التنظيمية المرتبطة بالتدقيق ('{auditUnit?.UnitCode ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            }

            // Closed audit cannot transition anywhere
            if (string.Equals(currentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.AuditAlreadyClosed,
                    "لا يمكن تعديل حالة تدقيق تم إغلاقه نهائياً.");
            }

            // T-01: Draft -> Ready (V1 QM-exclusive governance: no Lead Auditor prerequisite)
            if (string.Equals(currentStatus, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(toStatus, "Ready", StringComparison.OrdinalIgnoreCase))
                {
                    // Scheduling dates invariant
                    if (startDate.HasValue && endDate.HasValue && endDate.Value.Date < startDate.Value.Date)
                    {
                        throw new TransitionValidationException(
                            AuditTransitionErrorCodes.InvalidAuditScheduleDates,
                            "تاريخ نهاية التدقيق لا يمكن أن يسبق تاريخ البدء.");
                    }

                    return;
                }

                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.InvalidTransitionSequence,
                    $"لا يمكن الانتقال من مسودة التدقيق (Draft) إلى '{toStatus}' مباشرة؛ الانتقال المسموح به هو 'Ready' فقط.");
            }

            // T-02: Ready -> EvidenceCollection (V1 QM-exclusive governance: no Lead Auditor prerequisite)
            if (string.Equals(currentStatus, "Ready", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(toStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase))
                {
                    // Scheduling dates invariant
                    if (startDate.HasValue && endDate.HasValue && endDate.Value.Date < startDate.Value.Date)
                    {
                        throw new TransitionValidationException(
                            AuditTransitionErrorCodes.InvalidAuditScheduleDates,
                            "تاريخ نهاية التدقيق لا يمكن أن يسبق تاريخ البدء.");
                    }

                    return;
                }

                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.InvalidTransitionSequence,
                    $"لا يمكن الانتقال من حالة الجاهزية (Ready) إلى '{toStatus}' مباشرة؛ الانتقال المسموح به هو 'EvidenceCollection' فقط.");
            }

            // T-03: EvidenceCollection -> Assessment (V1 enabled when active scanned evidence or classified scope exists; no Lead Auditor prerequisite)
            if (string.Equals(currentStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "Assessment", StringComparison.OrdinalIgnoreCase))
            {
                var hasBlockingFailedActiveMapping = await _db.EvidenceRequirementMappings
                    .AsNoTracking()
                    .AnyAsync(m =>
                        m.AuditId == auditId &&
                        m.IsActive &&
                        m.MappingOperationalStatus == "Active" &&
                        m.EvidenceVersion.LifecycleStatus == "Active" &&
                        m.EvidenceVersion.SupersededByVersionId == null &&
                        (m.EvidenceVersion.FileSecurityScanStatus == "Failed" ||
                         m.EvidenceVersion.FileSecurityScanStatus == "Quarantined"));

                if (hasBlockingFailedActiveMapping)
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.QualityReviewIncomplete,
                        "توجد ارتباطات أدلة نشطة ذات فحص أمني مرفوض أو محجور (Failed/Quarantined)؛ يجب استبدالها أو إلغاؤها قبل الانتقال للتقييم.");
                }

                var hasReadyEvidenceOrScope =
                    await _db.EvidenceRequirementMappings.AnyAsync(m =>
                        m.AuditId == auditId &&
                        m.IsActive &&
                        m.MappingOperationalStatus == "Active" &&
                        m.EvidenceVersion.LifecycleStatus == "Active" &&
                        m.EvidenceVersion.SupersededByVersionId == null &&
                        m.EvidenceVersion.FileSecurityScanStatus == "Passed") ||
                    await _db.AuditScopeClassifications.AnyAsync(s =>
                        s.AuditId == auditId &&
                        (s.ApplicabilityStatus == "Applicable" || s.ApplicabilityStatus == "NotApplicable"));

                if (!hasReadyEvidenceOrScope)
                {
                    throw new TransitionDisabledException(
                        AuditTransitionErrorCodes.TransitionBlockedPendingModule,
                        "الانتقال إلى التقييم يتطلب وجود دليل نشط ومجتاز للفحص الأمني (Passed) أو تصنيف نطاق للمتطلبات.");
                }

                return;
            }

            // T-04: Assessment -> QualityReview
            if (string.Equals(currentStatus, "Assessment", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "QualityReview", StringComparison.OrdinalIgnoreCase))
            {
                var hasT04ScopeContext = await _db.AuditScopeClassifications.AnyAsync(s => s.AuditId == auditId) ||
                                         await _db.CatalogRatifications.AnyAsync() ||
                                         await _db.AuditScopeExemptions.AnyAsync(e => e.AuditId == auditId);

                if (!hasT04ScopeContext)
                {
                    throw new TransitionDisabledException(
                        AuditTransitionErrorCodes.TransitionBlockedPendingModule,
                        "الانتقال إلى مراجعة الجودة معطل بانتظار بناء منظومة تسجيل الملاحظات وإعداد مسودات التقارير.");
                }

                await ValidateT04ScopeCoverageAsync(auditId);
                return;
            }

            // T-05: QualityReview -> Assessment
            if (string.Equals(currentStatus, "QualityReview", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "Assessment", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.TransitionDisabledSemanticAmbiguity,
                    "إرجاع التدقيق إلى التقييم معطل لغموض دلالته بين تعديل التقرير وإعادة التقييم الميداني وغياب سجل المسودات.");
            }

            // T-06: QualityReview -> CapPlanRequired
            if (string.Equals(currentStatus, "QualityReview", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "CapPlanRequired", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.TransitionBlockedPendingModule,
                    "الانتقال إلى طلب خطة تصحيحية معطل بانتظار بناء منظومة إدارة عدم المطابقة ومسار خطط الـ CAP.");
            }

            // T-07: QualityReview -> ReadyForClosure (V1 enabled after quality review prerequisites)
            if (string.Equals(currentStatus, "QualityReview", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "ReadyForClosure", StringComparison.OrdinalIgnoreCase))
            {
                var hasScope = await _db.AuditScopeClassifications.AnyAsync(s => s.AuditId == auditId);
                var hasMappings = await _db.EvidenceRequirementMappings.AnyAsync(m =>
                    m.AuditId == auditId &&
                    m.IsActive &&
                    m.MappingOperationalStatus == "Active" &&
                    m.EvidenceVersion.FileSecurityScanStatus == "Passed");
                var hasQrTransition = await _db.WorkflowTransitions.AnyAsync(t => t.AuditId == auditId && t.ToStatus == "QualityReview");

                if (!hasScope && !hasMappings && !hasQrTransition)
                {
                    throw new TransitionDisabledException(
                        AuditTransitionErrorCodes.TransitionBlockedPendingModule,
                        "الانتقال إلى الجاهزية للإغلاق يتطلب استكمال مرحلة التقييم ومراجعة الجودة أولاً.");
                }

                // Quality review gate: no active un-evaluated mappings remain in NotEvaluated or PendingScan/Failed state
                var hasPendingOrBlockedActiveMapping = await _db.EvidenceRequirementMappings
                    .AsNoTracking()
                    .AnyAsync(m =>
                        m.AuditId == auditId &&
                        m.IsActive &&
                        m.MappingOperationalStatus == "Active" &&
                        (m.SufficiencyStatus == "NotEvaluated" ||
                         m.EvidenceVersion.LifecycleStatus != "Active" ||
                         m.EvidenceVersion.FileSecurityScanStatus != "Passed"));

                if (hasPendingOrBlockedActiveMapping)
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.QualityReviewIncomplete,
                        "توجد ارتباطات أدلة نشطة غير مقيّمة الكفاية (NotEvaluated) أو غير مجتازة للفحص الأمني؛ يجب استكمال مراجعتها قبل الجاهزية للإغلاق.");
                }

                if (hasScope)
                {
                    await ValidateScopeCoverageCoreAsync(auditId, requireAssessmentStatus: false);
                }

                return;
            }

            // T-08: CapPlanRequired -> CorrectiveActions
            if (string.Equals(currentStatus, "CapPlanRequired", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "CorrectiveActions", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.TransitionBlockedPendingModule,
                    "الانتقال إلى تنفيذ الإجراءات التصحيحية معطل بانتظار اعتماد خطة الـ CAP.");
            }

            // T-09: CorrectiveActions -> ReadyForClosure
            if (string.Equals(currentStatus, "CorrectiveActions", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "ReadyForClosure", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.TransitionBlockedPendingModule,
                    "الانتقال إلى الجاهزية للإغلاق معطل بانتظار التحقق من فاعلية الإجراءات التصحيحية.");
            }

            // T-10: ReadyForClosure -> Closed (V1 QM authoritative closure with summary & rating)
            if (string.Equals(currentStatus, "ReadyForClosure", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(toStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                var effectiveSummary = !string.IsNullOrWhiteSpace(closureSummary) ? closureSummary.Trim() : (normalizedReason ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(effectiveSummary))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.TransitionBlockedPendingInstitutionalDecision,
                        "يجب تقديم ملخص الإغلاق النهائي (ClosureSummary أو Reason) لإتمام إغلاق التدقيق.");
                }

                _ = NormalizeComplianceRating(finalComplianceRating);
                var verifiedGate = await AuditAuthorizationGatePolicy.EnsureAuthorizedForFormalCompletionAsync(
                    _db,
                    auditId,
                    "إغلاق عملية التدقيق رسمياً",
                    "close a formal audit",
                    _authSettings);

                var finalizedReportSnapshot = await _db.OfficialAuditReports
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.AuditId == auditId && r.ReportStatus == "Finalized");
                if (finalizedReportSnapshot != null)
                {
                    if (finalizedReportSnapshot.AuthorizationGateId.HasValue && finalizedReportSnapshot.AuthorizationGateId.Value != verifiedGate.Id ||
                        (!string.IsNullOrWhiteSpace(finalizedReportSnapshot.AuthorizationStatusSnapshot) &&
                         !string.Equals(finalizedReportSnapshot.AuthorizationStatusSnapshot, verifiedGate.AuthorizationStatus, StringComparison.Ordinal)) ||
                        (!string.IsNullOrWhiteSpace(finalizedReportSnapshot.AuthorizationRefSnapshot) &&
                         !string.Equals(finalizedReportSnapshot.AuthorizationRefSnapshot, verifiedGate.ProgrammeReferenceCode, StringComparison.Ordinal)) ||
                        (!string.IsNullOrWhiteSpace(finalizedReportSnapshot.AuthorizationCycleSnapshot) &&
                         !string.Equals(finalizedReportSnapshot.AuthorizationCycleSnapshot, verifiedGate.CycleLabel, StringComparison.Ordinal)) ||
                        (!string.IsNullOrWhiteSpace(finalizedReportSnapshot.AuthorizationUnitSnapshot) &&
                         !string.Equals(finalizedReportSnapshot.AuthorizationUnitSnapshot, verifiedGate.ApplicableUnitCode, StringComparison.Ordinal)) ||
                        (!string.IsNullOrWhiteSpace(finalizedReportSnapshot.AuthorizationProvenanceSnapshot) &&
                         !string.Equals(finalizedReportSnapshot.AuthorizationProvenanceSnapshot, verifiedGate.ProvenanceStatus, StringComparison.Ordinal)))
                    {
                        throw new TransitionValidationException(
                            AuditTransitionErrorCodes.AuditAuthorizationRequired,
                            "تم رصد تعارض بين لقطة التفويض المثبتة في التقرير الرسمي وسجل بوابة التفويض الحالي؛ يتعذر إغلاق التدقيق.");
                    }
                }
                return;
            }

            // Catch-all invalid transition
            throw new TransitionDisabledException(
                AuditTransitionErrorCodes.InvalidTransitionSequence,
                $"الانتقال من حالة '{currentStatus}' إلى حالة '{toStatus}' غير صالح أو غير مسموح به في مسار التدقيق الحالي.");
        }

        public async Task<TransitionResult> ExecuteT04AssessmentToQualityReviewAsync(Guid auditId, TransitionAuditRequest request, Guid callerUserId)
        {
            request.ToStatus = "QualityReview";
            await ValidateT04ScopeCoverageAsync(auditId);
            return await TransitionAuditAsync(auditId, request, callerUserId);
        }

        /// <summary>
        /// Stage C — Authoritative T04 Scope, Catalog, Applicability, Evidence & Finding Validation
        /// Validates all requirements for transitioning an Audit from Assessment -> QualityReview.
        /// Never uses HashSet equality in a way that silently hides duplicate records.
        /// </summary>
        public Task ValidateT04ScopeCoverageAsync(Guid auditId)
            => ValidateScopeCoverageCoreAsync(auditId, requireAssessmentStatus: true);

        private async Task ValidateScopeCoverageCoreAsync(Guid auditId, bool requireAssessmentStatus)
        {
            var audit = await _db.Audits
                .Include(a => a.IsoStandard)
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (requireAssessmentStatus && !string.Equals(audit.CurrentStatus, "Assessment", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.InvalidTransitionSequence,
                    $"لا يمكن تنفيذ بوابة T-04 إلا من حالة 'Assessment' (الحالة الحالية: '{audit.CurrentStatus}').");
            }

            // 1. Validate standard/version identity and active standard status
            if (audit.IsoStandard == null || !audit.IsoStandard.IsActive || audit.IsoStandardId == Guid.Empty)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.CatalogEmptyOrMissing,
                    "المعيار المرجعي المرتبط بالتدقيق غير موجود أو غير نشط.");
            }

            // 2. Validate frozen catalog ratification snapshot for the standard
            var ratification = await _db.CatalogRatifications
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.IsoStandardId == audit.IsoStandardId);

            if (ratification == null ||
                !string.Equals(ratification.RatificationStatus, "Ratified", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(ratification.RatificationDecreeRef) ||
                string.Equals(ratification.RatificationDecreeRef.Trim(), "PENDING", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(ratification.CatalogSha256Fingerprint))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.CatalogNotRatified,
                    "لا يمكن الانتقال إلى مراجعة الجودة (T-04): كتالوج المتطلبات للمعيار المرجعي غير مصدق رسمياً أو بدون بصمة نزاهة (CatalogRatification).");
            }

            // 3. Load all catalog requirements belonging to the audit's ISO standard
            var catalogRequirements = await _db.IsoRequirements
                .AsNoTracking()
                .Include(r => r.IsoClause)
                .Where(r => r.IsoClause.IsoStandardId == audit.IsoStandardId)
                .ToListAsync();

            if (catalogRequirements.Count == 0)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.CatalogEmptyOrMissing,
                    "كتالوج المتطلبات للمعيار المرجعي فارغ أو مفقود.");
            }

            // Check catalog integrity: no null/empty requirement codes or duplicate catalog requirement codes
            var seenCatalogIds = new HashSet<Guid>();
            var seenCatalogCodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var req in catalogRequirements)
            {
                if (req.Id == Guid.Empty || string.IsNullOrWhiteSpace(req.RequirementCode))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.NullOrInvalidRequirementIdentifier,
                        "يحتوي كتالوج المعيار على متطلب بمعرف أو رمز فارغ/غير صالح.");
                }

                var trimmedCode = req.RequirementCode.Trim();
                if (!seenCatalogIds.Add(req.Id) || !seenCatalogCodes.Add(trimmedCode))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.DuplicateScopeClassification,
                        $"كتالوج المعيار يحتوي على تكرار غير قانوني للمتطلب '{trimmedCode}'.");
                }
            }

            // Verify canonical SHA-256 fingerprint of the catalog matches the ratified snapshot
            var computedFingerprint = ComputeCatalogFingerprint(audit.IsoStandard, catalogRequirements);
            if (!string.Equals(computedFingerprint, ratification.CatalogSha256Fingerprint.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.CatalogFingerprintMismatch,
                    "بصمة كتالوج المتطلبات الحالية لا تطابق البصمة المجمدة المعتمدة في قرار التصديق (Catalog Fingerprint Mismatch).");
            }

            // 4. Load scope classifications for this audit and validate WITHOUT hiding duplicates via HashSet
            var classifications = await _db.AuditScopeClassifications
                .AsNoTracking()
                .Where(c => c.AuditId == auditId)
                .ToListAsync();

            var seenClassifiedReqIds = new HashSet<Guid>();
            var seenClassifiedCodes = new HashSet<string>(StringComparer.Ordinal);
            var catalogById = catalogRequirements.ToDictionary(r => r.Id);

            foreach (var cls in classifications)
            {
                // Reject null/empty requirement IDs or requirement codes
                if (cls.IsoRequirementId == Guid.Empty || string.IsNullOrWhiteSpace(cls.RequirementCode))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.NullOrInvalidRequirementIdentifier,
                        "يوجد سجل تصنيف نطاق يحتوي على معرف متطلب أو رمز متطلب فارغ (Null/Empty Requirement Identifier).");
                }

                var code = cls.RequirementCode.Trim();

                // Detect duplicate requirement classifications explicitly BEFORE any set comparison
                if (!seenClassifiedReqIds.Add(cls.IsoRequirementId) || !seenClassifiedCodes.Add(code))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.DuplicateScopeClassification,
                        $"تم اكتشاف تكرار في تصنيف النطاق للمتطلب '{code}' ({cls.IsoRequirementId}).");
                }

                // Detect unexpected / cross-standard / inconsistent requirement classifications
                if (!catalogById.TryGetValue(cls.IsoRequirementId, out var catalogReq) ||
                    !string.Equals(catalogReq.RequirementCode.Trim(), code, StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.UnexpectedRequirementClassification,
                        $"تصنيف النطاق يتضمن متطلباً غير متوقع أو غير متطابق مع كتالوج المعيار المعتمد: '{code}'.");
                }

                // Validate applicability value
                var status = (cls.ApplicabilityStatus ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(status))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.UnknownOrEmptyApplicability,
                        $"قيمة تصنيف القابلية للتطبيق فارغة للمتطلب '{code}'.");
                }

                if (string.Equals(status, "NotClassified", StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.RequirementNotClassified,
                        $"المتطلب '{code}' لا يزال في حالة غير مصنف (NotClassified).");
                }

                if (!string.Equals(status, "Applicable", StringComparison.Ordinal) &&
                    !string.Equals(status, "NotApplicable", StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.UnknownOrEmptyApplicability,
                        $"قيمة تصنيف القابلية للتطبيق غير معروفة ('{status}') للمتطلب '{code}'. القيم المسموحة: Applicable أو NotApplicable.");
                }

                if (string.Equals(status, "NotApplicable", StringComparison.Ordinal) &&
                    !IsMeaningfulJustification(cls.NonApplicabilityJustification))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.MissingNonApplicabilityJustification,
                        $"يجب تقديم مبرر موضوعي موثق (لا يقل عن 5 أحرف ذات معنى) لعدم القابلية للتطبيق للمتطلب '{code}'.");
                }
            }

            // 5. Verify no catalog requirement is missing from classifications (exact 1-to-1 bijection)
            if (classifications.Count != catalogRequirements.Count)
            {
                var missingCodes = catalogRequirements
                    .Where(r => !seenClassifiedReqIds.Contains(r.Id))
                    .Select(r => r.RequirementCode)
                    .OrderBy(c => c, StringComparer.Ordinal)
                    .ToList();

                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.MissingRequirementClassification,
                    $"تغطية تصنيف النطاق غير مكتملة. المتطلبات المفقودة: {string.Join(", ", missingCodes)}.");
            }

            // 6. Validate all Findings associated with this audit belong to valid catalog requirements
            var findings = await _db.AuditFindings
                .AsNoTracking()
                .Where(f => f.AuditId == auditId)
                .ToListAsync();

            var validChecklistQuestionIds = findings.Any(f => f.ChecklistQuestionId.HasValue)
                ? (await _db.InstitutionalChecklistQuestions
                    .AsNoTracking()
                    .Select(q => q.Id)
                    .ToListAsync()).ToHashSet()
                : new HashSet<Guid>();

            foreach (var finding in findings)
            {
                if (finding.IsoRequirementId.HasValue)
                {
                    if (finding.IsoRequirementId.Value == Guid.Empty || !catalogById.ContainsKey(finding.IsoRequirementId.Value))
                    {
                        throw new TransitionValidationException(
                            AuditTransitionErrorCodes.InvalidFindingRelationship,
                            $"المخالفة المسجلة برقم '{finding.Id}' مرتبطة بمتطلب غير صالح أو خارج كتالوج المعيار.");
                    }
                }
                else if (!finding.ChecklistQuestionId.HasValue || !validChecklistQuestionIds.Contains(finding.ChecklistQuestionId.Value))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.InvalidFindingRelationship,
                        $"المخالفة المسجلة برقم '{finding.Id}' غير مرتبطة بمتطلب معياري أو بسؤال قائمة تدقيق معتمد.");
                }
            }

            // 7. Partition Applicable vs NotApplicable requirements
            var applicableClassifications = classifications
                .Where(c => string.Equals(c.ApplicabilityStatus.Trim(), "Applicable", StringComparison.Ordinal))
                .ToList();

            // 8. Handle authentic zero-applicability case (0 Applicable requirements)
            if (applicableClassifications.Count == 0)
            {
                var exemption = await _db.AuditScopeExemptions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.AuditId == auditId);

                if (exemption == null ||
                    string.IsNullOrWhiteSpace(exemption.DecreeReference) ||
                    string.Equals(exemption.DecreeReference.Trim(), "PENDING", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(exemption.Justification) ||
                    exemption.AuthorizedByUserId == Guid.Empty)
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.ZeroApplicabilityMissingExemption,
                        "لا يمكن اعتماد نطاق تدقيق بصفر متطلبات قابلة للتطبيق (Zero-Applicability) دون وجود قرار استثناء رسمي موثق (AuditScopeExemption).");
                }

                // Authentic exemption verified; do not return early from TransitionAuditAsync — allow transition to proceed and record WorkflowTransition.
                return;
            }

            // 9. Load evidence mappings and versions for this audit to verify coverage of every Applicable requirement
            var mappings = await _db.EvidenceRequirementMappings
                .AsNoTracking()
                .Include(m => m.EvidenceVersion)
                .Where(m => m.AuditId == auditId)
                .ToListAsync();

            foreach (var appCls in applicableClassifications)
            {
                var reqId = appCls.IsoRequirementId;
                var reqCode = appCls.RequirementCode.Trim();

                // Check if requirement has at least one active, valid, scanned, technically validated, sufficient evidence mapping
                var hasValidSufficientEvidence = mappings.Any(m =>
                    m.IsoRequirementId == reqId &&
                    m.IsActive &&
                    string.Equals(m.MappingOperationalStatus, "Active", StringComparison.Ordinal) &&
                    string.Equals(m.SufficiencyStatus, "Sufficient", StringComparison.Ordinal) &&
                    m.EvidenceVersion != null &&
                    m.EvidenceVersion.AuditId == auditId &&
                    string.Equals(m.EvidenceVersion.LifecycleStatus, "Active", StringComparison.Ordinal) &&
                    m.EvidenceVersion.SupersededByVersionId == null &&
                    string.Equals(m.EvidenceVersion.FileSecurityScanStatus, "Passed", StringComparison.Ordinal) &&
                    (string.Equals(m.EvidenceVersion.TechnicalValidationStatus, "Passed", StringComparison.Ordinal) ||
                     string.Equals(m.EvidenceVersion.TechnicalValidationStatus, "Validated", StringComparison.Ordinal)));

                // Check if requirement has a formal non-conformance finding recorded in this audit
                var hasFormalFinding = findings.Any(f =>
                    f.AuditId == auditId &&
                    f.IsoRequirementId == reqId &&
                    (string.Equals(f.FindingType, "MajorNonConformance", StringComparison.Ordinal) ||
                     string.Equals(f.FindingType, "MinorNonConformance", StringComparison.Ordinal) ||
                     string.Equals(f.FindingType, "NonConformance", StringComparison.Ordinal)));

                if (!hasValidSufficientEvidence && !hasFormalFinding)
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.ApplicableRequirementUncovered,
                        $"المتطلب القابل للتطبيق '{reqCode}' غير مغطى بدليل نشط ومفحوص وكافٍ ولا بمخالفة عدم مطابقة رسمية.");
                }
            }
        }

        public async Task<List<AuditTransitionHistoryDto>> GetAuditTransitionsAsync(Guid auditId)
        {
            var exists = await _db.Audits.AsNoTracking().AnyAsync(a => a.Id == auditId);
            if (!exists)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            var transitions = await _db.WorkflowTransitions
                .Include(t => t.TriggeredByUser)
                .AsNoTracking()
                .Where(t => t.AuditId == auditId)
                .OrderBy(t => t.TransitionedAtUtc)
                .ToListAsync();

            return transitions.Select(t => new AuditTransitionHistoryDto
            {
                Id = t.Id,
                FromStatus = t.FromStatus,
                ToStatus = t.ToStatus,
                TriggeredByNameAr = t.TriggeredByUser?.FullNameAr ?? "مدير الجودة",
                TransitionedAtUtc = t.TransitionedAtUtc,
                Reason = t.Reason,
                IdempotencyKey = t.IdempotencyKey
            }).ToList();
        }

        public async Task<List<AuditFindingItemDto>> GetAuditFindingsAsync(Guid auditId)
        {
            var exists = await _db.Audits.AsNoTracking().AnyAsync(a => a.Id == auditId);
            if (!exists)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            var findings = await _db.AuditFindings
                .Include(f => f.IsoRequirement)
                    .ThenInclude(r => r!.IsoClause)
                .Include(f => f.ChecklistQuestion)
                    .ThenInclude(q => q!.Domain)
                .Include(f => f.LoggedByUser)
                .AsNoTracking()
                .Where(f => f.AuditId == auditId)
                .OrderByDescending(f => f.LoggedAtUtc)
                .ToListAsync();

            return findings.Select(f => new AuditFindingItemDto
            {
                Id = f.Id,
                AuditId = f.AuditId,
                IsoRequirementId = f.IsoRequirementId,
                ChecklistQuestionId = f.ChecklistQuestionId,
                ChecklistQuestionCode = f.ChecklistQuestion?.QuestionCode,
                RequirementCode = f.IsoRequirement?.RequirementCode ?? f.ChecklistQuestion?.QuestionCode ?? string.Empty,
                ClauseNumber = f.IsoRequirement?.IsoClause?.ClauseNumber ?? f.ChecklistQuestion?.Domain?.DomainCode ?? string.Empty,
                FindingType = f.FindingType,
                Description = f.Description,
                Status = f.Status,
                LoggedByUserId = f.LoggedByUserId,
                LoggedByNameAr = f.LoggedByUser?.FullNameAr ?? "مدير الجودة",
                LoggedAtUtc = f.LoggedAtUtc,
                ResponseDueDate = f.ResponseDueDate,
                CorrectiveActionResponse = f.CorrectiveActionResponse
            }).ToList();
        }

        public async Task<AuditFindingItemDto> LogAuditFindingAsync(Guid auditId, LogAuditFindingRequest request, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new AuditScopeException($"الوحدة التنظيمية المرتبطة بالتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            }

            if (string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditNotEditable,
                    "لا يمكن تسجيل أو تعديل الملاحظات بعد الإغلاق النهائي للتدقيق.");
            }

            var allowedFindingTypes = new HashSet<string>(StringComparer.Ordinal)
            {
                "MajorNonConformance", "MinorNonConformance", "NonConformance", "Observation", "OpportunityForImprovement"
            };
            var cleanType = (request.FindingType ?? string.Empty).Trim();
            if (!allowedFindingTypes.Contains(cleanType))
            {
                throw new ArgumentException($"نوع الملاحظة '{cleanType}' غير مدعوم.");
            }

            if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length < 10)
            {
                throw new ArgumentException("وصف الملاحظة يجب أن يكون 10 أحرف على الأقل.");
            }

            IsoRequirement? requirement = null;
            if (request.IsoRequirementId.HasValue && request.IsoRequirementId.Value != Guid.Empty)
            {
                requirement = await _db.IsoRequirements
                    .Include(r => r.IsoClause)
                    .FirstOrDefaultAsync(r => r.Id == request.IsoRequirementId.Value);

                if (requirement == null || requirement.IsoClause.IsoStandardId != audit.IsoStandardId)
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.InvalidFindingRelationship,
                        "متطلب الأيزو المحدد غير صالح أو لا ينتمي إلى معيار هذا التدقيق.");
                }
            }

            InstitutionalChecklistQuestion? checklistQuestion = null;
            if (request.ChecklistQuestionId.HasValue && request.ChecklistQuestionId.Value != Guid.Empty)
            {
                checklistQuestion = await _db.InstitutionalChecklistQuestions
                    .Include(q => q.Domain)
                    .FirstOrDefaultAsync(q => q.Id == request.ChecklistQuestionId.Value);

                if (checklistQuestion == null)
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.InvalidFindingRelationship,
                        "سؤال قائمة التدقيق المؤسسية المحدد غير موجود.");
                }
            }

            if (requirement == null && checklistQuestion == null)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.InvalidFindingRelationship,
                    "يجب ربط الملاحظة بمتطلب معياري صالح أو بسؤال قائمة تدقيق مؤسسية.");
            }

            if (requirement != null && checklistQuestion != null)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.InvalidFindingRelationship,
                    "لا يمكن إسناد الملاحظة إلى بند مواصفة ISO وسؤال قائمة التحقق المؤسسية معاً في آنٍ واحد؛ يرجى اختيار مصدر واحد حصراً (ISO أو قائمة التحقق).");
            }

            var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            var finding = new AuditFinding
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                IsoRequirementId = requirement?.Id,
                ChecklistQuestionId = checklistQuestion?.Id,
                FindingType = cleanType,
                Description = request.Description.Trim(),
                Status = "Open",
                LoggedByUserId = callerUserId,
                LoggedAtUtc = DateTime.UtcNow,
                ResponseDueDate = DateTime.SpecifyKind((request.ResponseDueDate ?? DateTime.UtcNow.AddDays(30)).Date, DateTimeKind.Utc),
                CorrectiveActionResponse = string.IsNullOrWhiteSpace(request.CorrectiveActionResponse)
                    ? null
                    : request.CorrectiveActionResponse.Trim()
            };

            _db.AuditFindings.Add(finding);
            if (checklistQuestion != null)
            {
                _db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    QuestionId = checklistQuestion.Id,
                    AuditFindingId = finding.Id,
                    LinkedByUserId = callerUserId,
                    LinkedAtUtc = DateTime.UtcNow
                });
            }
            await _db.SaveChangesAsync();

            return new AuditFindingItemDto
            {
                Id = finding.Id,
                AuditId = finding.AuditId,
                IsoRequirementId = finding.IsoRequirementId,
                ChecklistQuestionId = finding.ChecklistQuestionId,
                ChecklistQuestionCode = checklistQuestion?.QuestionCode,
                RequirementCode = requirement?.RequirementCode ?? checklistQuestion?.QuestionCode ?? string.Empty,
                ClauseNumber = requirement?.IsoClause.ClauseNumber ?? checklistQuestion?.Domain.DomainCode ?? string.Empty,
                FindingType = finding.FindingType,
                Description = finding.Description,
                Status = finding.Status,
                LoggedByUserId = finding.LoggedByUserId,
                LoggedByNameAr = actor?.FullNameAr ?? "مدير الجودة",
                LoggedAtUtc = finding.LoggedAtUtc,
                ResponseDueDate = finding.ResponseDueDate,
                CorrectiveActionResponse = finding.CorrectiveActionResponse
            };
        }

        public async Task<IsoStandardCatalogDto?> GetStandardCatalogAsync(Guid standardId)
        {
            var standard = await _db.IsoStandards
                .Include(s => s.Clauses)
                    .ThenInclude(c => c.Requirements)
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == standardId);

            if (standard == null)
            {
                return null;
            }

            var allRequirements = standard.Clauses
                .SelectMany(c => c.Requirements)
                .OrderBy(r => r.RequirementCode, StringComparer.Ordinal)
                .ToList();

            var computedFingerprint = ComputeCatalogFingerprint(standard, allRequirements);

            var ratification = await _db.CatalogRatifications
                .Include(r => r.RatifiedByUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.IsoStandardId == standardId);

            return new IsoStandardCatalogDto
            {
                StandardId = standard.Id,
                Code = standard.Code,
                TitleAr = standard.TitleAr,
                TitleEn = standard.TitleEn,
                VersionYear = standard.VersionYear,
                CatalogSha256Fingerprint = computedFingerprint,
                ClausesCount = standard.Clauses.Count,
                RequirementsCount = allRequirements.Count,
                Ratification = ratification == null
                    ? null
                    : new CatalogRatificationDto
                    {
                        Id = ratification.Id,
                        RatificationStatus = ratification.RatificationStatus,
                        RatificationDecreeRef = ratification.RatificationDecreeRef,
                        CatalogSha256Fingerprint = ratification.CatalogSha256Fingerprint,
                        MatchesCurrentCatalog = string.Equals(ratification.CatalogSha256Fingerprint, computedFingerprint, StringComparison.OrdinalIgnoreCase),
                        RatifiedByUserId = ratification.RatifiedByUserId,
                        RatifiedByNameAr = ratification.RatifiedByUser?.FullNameAr ?? "مدير الجودة",
                        RatifiedAtUtc = ratification.RatifiedAtUtc
                    },
                Clauses = standard.Clauses
                    .OrderBy(c => c.ClauseNumber, StringComparer.Ordinal)
                    .Select(c => new IsoClauseCatalogDto
                    {
                        ClauseId = c.Id,
                        ClauseNumber = c.ClauseNumber,
                        TitleAr = c.TitleAr,
                        TitleEn = c.TitleEn,
                        ParentClauseId = c.ParentClauseId,
                        Requirements = c.Requirements
                            .OrderBy(r => r.RequirementCode, StringComparer.Ordinal)
                            .Select(r => new IsoRequirementCatalogDto
                            {
                                RequirementId = r.Id,
                                ClauseId = c.Id,
                                ClauseNumber = c.ClauseNumber,
                                RequirementCode = r.RequirementCode,
                                DescriptionAr = r.DescriptionAr,
                                DescriptionEn = r.DescriptionEn,
                                IsMandatory = r.IsMandatory,
                                DefaultEvidenceGuidance = r.DefaultEvidenceGuidance
                            }).ToList()
                    }).ToList()
            };
        }

        public async Task<CatalogRatificationDto> RatifyStandardCatalogAsync(Guid standardId, RatifyStandardCatalogRequest request, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var cleanDecree = (request.RatificationDecreeRef ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanDecree) || string.Equals(cleanDecree, "PENDING", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("مرجع قرار الاعتماد المؤسسي للكتالوج المعياري إلزامي ويجب أن يكون حقيقياً.");
            }

            var standard = await _db.IsoStandards
                .Include(s => s.Clauses)
                    .ThenInclude(c => c.Requirements)
                .FirstOrDefaultAsync(s => s.Id == standardId);

            if (standard == null)
            {
                throw new KeyNotFoundException("المعيار المرجعي غير موجود.");
            }

            var reqs = standard.Clauses.SelectMany(c => c.Requirements).ToList();
            if (reqs.Count == 0)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.CatalogEmptyOrMissing,
                    "كتالوج متطلبات المعيار فارغ ولا يمكن اعتماده.");
            }

            var fingerprint = ComputeCatalogFingerprint(standard, reqs);
            var existing = await _db.CatalogRatifications.FirstOrDefaultAsync(r => r.IsoStandardId == standardId);
            if (existing == null)
            {
                existing = new CatalogRatification
                {
                    Id = Guid.NewGuid(),
                    IsoStandardId = standardId,
                    RatificationStatus = "Ratified",
                    RatificationDecreeRef = cleanDecree,
                    CatalogSha256Fingerprint = fingerprint,
                    RatifiedByUserId = callerUserId,
                    RatifiedAtUtc = DateTime.UtcNow
                };
                _db.CatalogRatifications.Add(existing);
            }
            else if (string.Equals(existing.RatificationStatus, "Revoked", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    "CATALOG_RATIFICATION_REVOKED",
                    "سجل اعتماد هذا الكتالوج ملغى مسبقاً ولا يمكن إعادة تعديله في مكانه.");
            }
            else if (string.Equals(existing.RatificationStatus, "Ratified", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    "CATALOG_ALREADY_RATIFIED",
                    "كتالوج المعيار معتمد رسمياً ومجمّد مسبقاً؛ لا يمكن تعديل قرار الاعتماد أو بصمته.");
            }
            else
            {
                existing.RatificationStatus = "Ratified";
                existing.RatificationDecreeRef = cleanDecree;
                existing.CatalogSha256Fingerprint = fingerprint;
                existing.RatifiedByUserId = callerUserId;
                existing.RatifiedAtUtc = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync();
            var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            return new CatalogRatificationDto
            {
                Id = existing.Id,
                RatificationStatus = existing.RatificationStatus,
                RatificationDecreeRef = existing.RatificationDecreeRef,
                CatalogSha256Fingerprint = existing.CatalogSha256Fingerprint,
                MatchesCurrentCatalog = true,
                RatifiedByUserId = existing.RatifiedByUserId,
                RatifiedByNameAr = actor?.FullNameAr ?? "مدير الجودة",
                RatifiedAtUtc = existing.RatifiedAtUtc
            };
        }

        public async Task<AuditScopeDto> GetAuditScopeAsync(Guid auditId)
        {
            var audit = await _db.Audits
                .Include(a => a.IsoStandard)
                    .ThenInclude(s => s.Clauses)
                        .ThenInclude(c => c.Requirements)
                .Include(a => a.ScopeSnapshot)
                    .ThenInclude(ss => ss!.RatifiedByUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            var requirements = audit.IsoStandard.Clauses
                .SelectMany(c => c.Requirements)
                .OrderBy(r => r.IsoClause.ClauseNumber, StringComparer.Ordinal)
                .ThenBy(r => r.RequirementCode, StringComparer.Ordinal)
                .ToList();

            var classifications = await _db.AuditScopeClassifications
                .Include(c => c.ClassifiedByUser)
                .AsNoTracking()
                .Where(c => c.AuditId == auditId)
                .ToListAsync();

            var clsByReqId = classifications.ToDictionary(c => c.IsoRequirementId);
            var catalogFingerprint = requirements.Count > 0
                ? ComputeCatalogFingerprint(audit.IsoStandard, requirements)
                : string.Empty;

            var ratification = await _db.CatalogRatifications
                .Include(r => r.RatifiedByUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.IsoStandardId == audit.IsoStandardId);

            var exemption = await _db.AuditScopeExemptions
                .Include(e => e.AuthorizedByUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.AuditId == auditId);

            var items = new List<AuditScopeClassificationItemDto>();
            var missingCodes = new List<string>();
            int applicableCount = 0;
            int notApplicableCount = 0;
            int classifiedCount = 0;

            foreach (var req in requirements)
            {
                clsByReqId.TryGetValue(req.Id, out var cls);
                var status = cls?.ApplicabilityStatus ?? "NotClassified";
                if (string.Equals(status, "Applicable", StringComparison.Ordinal))
                {
                    applicableCount++;
                    classifiedCount++;
                }
                else if (string.Equals(status, "NotApplicable", StringComparison.Ordinal))
                {
                    notApplicableCount++;
                    classifiedCount++;
                }
                else
                {
                    missingCodes.Add(req.RequirementCode);
                }

                items.Add(new AuditScopeClassificationItemDto
                {
                    ClassificationId = cls?.Id,
                    IsoRequirementId = req.Id,
                    ClauseNumber = req.IsoClause?.ClauseNumber ?? string.Empty,
                    ClauseTitleAr = req.IsoClause?.TitleAr ?? string.Empty,
                    RequirementCode = req.RequirementCode,
                    DescriptionAr = req.DescriptionAr,
                    DescriptionEn = req.DescriptionEn,
                    IsMandatory = req.IsMandatory,
                    ApplicabilityStatus = status,
                    NonApplicabilityJustification = cls?.NonApplicabilityJustification,
                    ClassifiedByUserId = cls?.ClassifiedByUserId,
                    ClassifiedByNameAr = cls?.ClassifiedByUser?.FullNameAr,
                    ClassifiedAtUtc = cls?.ClassifiedAtUtc
                });
            }

            var isScopeLocked = audit.ScopeSnapshot != null ||
                                string.Equals(audit.CurrentStatus, "QualityReview", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(audit.CurrentStatus, "ReadyForClosure", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase);

            return new AuditScopeDto
            {
                AuditId = audit.Id,
                IsoStandardId = audit.IsoStandardId,
                StandardCode = audit.IsoStandard.Code,
                CurrentStatus = audit.CurrentStatus,
                IsScopeLocked = isScopeLocked,
                IsScopeRatified = audit.ScopeSnapshot != null,
                IsComplete = requirements.Count > 0 && missingCodes.Count == 0,
                TotalRequirementsCount = requirements.Count,
                ClassifiedCount = classifiedCount,
                ApplicableCount = applicableCount,
                NotApplicableCount = notApplicableCount,
                UnclassifiedCount = missingCodes.Count,
                MissingRequirementCodes = missingCodes,
                CatalogRatification = ratification == null ? null : new CatalogRatificationDto
                {
                    Id = ratification.Id,
                    RatificationStatus = ratification.RatificationStatus,
                    RatificationDecreeRef = ratification.RatificationDecreeRef,
                    CatalogSha256Fingerprint = ratification.CatalogSha256Fingerprint,
                    MatchesCurrentCatalog = string.Equals(ratification.CatalogSha256Fingerprint, catalogFingerprint, StringComparison.OrdinalIgnoreCase),
                    RatifiedByUserId = ratification.RatifiedByUserId,
                    RatifiedByNameAr = ratification.RatifiedByUser?.FullNameAr ?? "مدير الجودة",
                    RatifiedAtUtc = ratification.RatifiedAtUtc
                },
                Exemption = exemption == null ? null : new AuditScopeExemptionDto
                {
                    Id = exemption.Id,
                    AuditId = exemption.AuditId,
                    DecreeReference = exemption.DecreeReference,
                    Justification = exemption.Justification,
                    AuthorizedByUserId = exemption.AuthorizedByUserId,
                    AuthorizedByNameAr = exemption.AuthorizedByUser?.FullNameAr ?? "مدير الجودة",
                    AuthorizedAtUtc = exemption.AuthorizedAtUtc
                },
                Snapshot = audit.ScopeSnapshot == null ? null : new AuditScopeSnapshotDto
                {
                    Id = audit.ScopeSnapshot.Id,
                    AuditId = audit.ScopeSnapshot.AuditId,
                    CatalogSha256Fingerprint = audit.ScopeSnapshot.CatalogSha256Fingerprint,
                    ScopeSnapshotSha256 = audit.ScopeSnapshot.ScopeSnapshotSha256,
                    TotalRequirementsCount = audit.ScopeSnapshot.TotalRequirementsCount,
                    ApplicableCount = audit.ScopeSnapshot.ApplicableCount,
                    NotApplicableCount = audit.ScopeSnapshot.NotApplicableCount,
                    RatificationNotes = audit.ScopeSnapshot.RatificationNotes,
                    RatifiedByUserId = audit.ScopeSnapshot.RatifiedByUserId,
                    RatifiedByNameAr = audit.ScopeSnapshot.RatifiedByUser?.FullNameAr ?? "مدير الجودة",
                    RatifiedAtUtc = audit.ScopeSnapshot.RatifiedAtUtc,
                    SnapshotPayloadJson = audit.ScopeSnapshot.SnapshotPayloadJson
                },
                Classifications = items
            };
        }

        public async Task<AuditScopeDto> UpsertAuditScopeClassificationsAsync(Guid auditId, UpsertAuditScopeRequest request, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            if (request?.Classifications == null || request.Classifications.Count == 0)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.MissingRequirementClassification,
                    "يجب تزويد تصنيف واحد على الأقل لتحديث نطاق التدقيق.");
            }

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.ScopeSnapshot)
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new AuditScopeException($"الوحدة التنظيمية المرتبطة بالتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            }

            EnsureAuditScopeMutable(audit);

            var standardRequirements = await _db.IsoRequirements
                .Include(r => r.IsoClause)
                .Where(r => r.IsoClause.IsoStandardId == audit.IsoStandardId)
                .ToListAsync();

            var reqMap = standardRequirements.ToDictionary(r => r.Id);
            var existing = await _db.AuditScopeClassifications
                .Where(c => c.AuditId == auditId)
                .ToListAsync();
            var existingByReqId = existing.ToDictionary(c => c.IsoRequirementId);
            var seenInBatch = new HashSet<Guid>();
            var now = DateTime.UtcNow;

            foreach (var entry in request.Classifications)
            {
                if (entry.IsoRequirementId == Guid.Empty || !reqMap.TryGetValue(entry.IsoRequirementId, out var catalogReq))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.UnexpectedRequirementClassification,
                        $"المتطلب '{entry.IsoRequirementId}' غير موجود ضمن كتالوج المعيار المعتمد لهذا التدقيق.");
                }

                if (!seenInBatch.Add(entry.IsoRequirementId))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.DuplicateScopeClassification,
                        $"يوجد تكرار للمتطلب '{catalogReq.RequirementCode}' ضمن طلب تحديث النطاق.");
                }

                var status = (entry.ApplicabilityStatus ?? string.Empty).Trim();
                if (!string.Equals(status, "Applicable", StringComparison.Ordinal) &&
                    !string.Equals(status, "NotApplicable", StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.UnknownOrEmptyApplicability,
                        $"حالة الانطباق '{status}' غير صالحة للمتطلب '{catalogReq.RequirementCode}'. القيم المسموحة: Applicable أو NotApplicable.");
                }

                var cleanJustification = string.IsNullOrWhiteSpace(entry.NonApplicabilityJustification)
                    ? null
                    : entry.NonApplicabilityJustification.Trim();

                if (string.Equals(status, "NotApplicable", StringComparison.Ordinal) &&
                    !IsMeaningfulJustification(cleanJustification))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.MissingNonApplicabilityJustification,
                        $"يجب تقديم مبرر موضوعي موثق (5 أحرف على الأقل ذات معنى) لعدم القابلية للتطبيق للمتطلب '{catalogReq.RequirementCode}'.");
                }

                if (existingByReqId.TryGetValue(entry.IsoRequirementId, out var cls))
                {
                    cls.RequirementCode = catalogReq.RequirementCode.Trim();
                    cls.ApplicabilityStatus = status;
                    cls.NonApplicabilityJustification = string.Equals(status, "NotApplicable", StringComparison.Ordinal) ? cleanJustification : null;
                    cls.ClassifiedByUserId = callerUserId;
                    cls.ClassifiedAtUtc = now;
                }
                else
                {
                    _db.AuditScopeClassifications.Add(new AuditScopeClassification
                    {
                        Id = Guid.NewGuid(),
                        AuditId = auditId,
                        IsoRequirementId = catalogReq.Id,
                        RequirementCode = catalogReq.RequirementCode.Trim(),
                        ApplicabilityStatus = status,
                        NonApplicabilityJustification = string.Equals(status, "NotApplicable", StringComparison.Ordinal) ? cleanJustification : null,
                        ClassifiedByUserId = callerUserId,
                        ClassifiedAtUtc = now
                    });
                }
            }

            await _db.SaveChangesAsync();
            return await GetAuditScopeAsync(auditId);
        }

        public async Task<AuditScopeExemptionDto> AuthorizeScopeExemptionAsync(Guid auditId, AuthorizeScopeExemptionRequest request, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var cleanDecree = (request.DecreeReference ?? string.Empty).Trim();
            var cleanJustification = (request.Justification ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanDecree) ||
                string.Equals(cleanDecree, "PENDING", StringComparison.OrdinalIgnoreCase) ||
                !IsMeaningfulJustification(cleanJustification) ||
                cleanJustification.Length < 10)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.ScopeExemptionInvalid,
                    "مرجع القرار الرسمي ومبرر استثناء النطاق (10 أحرف على الأقل) إلزاميان.");
            }

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.ScopeSnapshot)
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new AuditScopeException($"الوحدة التنظيمية المرتبطة بالتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            }

            EnsureAuditScopeMutable(audit);

            var existing = await _db.AuditScopeExemptions.FirstOrDefaultAsync(e => e.AuditId == auditId);
            if (existing == null)
            {
                existing = new AuditScopeExemption
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    DecreeReference = cleanDecree,
                    Justification = cleanJustification,
                    AuthorizedByUserId = callerUserId,
                    AuthorizedAtUtc = DateTime.UtcNow
                };
                _db.AuditScopeExemptions.Add(existing);
            }
            else
            {
                existing.DecreeReference = cleanDecree;
                existing.Justification = cleanJustification;
                existing.AuthorizedByUserId = callerUserId;
                existing.AuthorizedAtUtc = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync();
            var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);

            return new AuditScopeExemptionDto
            {
                Id = existing.Id,
                AuditId = existing.AuditId,
                DecreeReference = existing.DecreeReference,
                Justification = existing.Justification,
                AuthorizedByUserId = existing.AuthorizedByUserId,
                AuthorizedByNameAr = actor?.FullNameAr ?? "مدير الجودة",
                AuthorizedAtUtc = existing.AuthorizedAtUtc
            };
        }

        public async Task<AuditScopeSnapshotDto> RatifyAuditScopeAsync(Guid auditId, RatifyAuditScopeRequest? request, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.ScopeSnapshot)
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new AuditScopeException($"الوحدة التنظيمية المرتبطة بالتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            }

            if (audit.ScopeSnapshot != null)
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.ScopeAlreadyRatifiedOrLocked,
                    "نطاق التدقيق معتمد ومجمد مسبقاً ولا يمكن إعادة اعتماده أو تعديله.");
            }

            EnsureAuditScopeMutable(audit);

            var snapshot = await EnsureFrozenScopeSnapshotAsync(auditId, audit.IsoStandardId, callerUserId, request?.RatificationNotes);
            await _db.SaveChangesAsync();

            var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            return new AuditScopeSnapshotDto
            {
                Id = snapshot.Id,
                AuditId = snapshot.AuditId,
                CatalogSha256Fingerprint = snapshot.CatalogSha256Fingerprint,
                ScopeSnapshotSha256 = snapshot.ScopeSnapshotSha256,
                TotalRequirementsCount = snapshot.TotalRequirementsCount,
                ApplicableCount = snapshot.ApplicableCount,
                NotApplicableCount = snapshot.NotApplicableCount,
                RatificationNotes = snapshot.RatificationNotes,
                RatifiedByUserId = snapshot.RatifiedByUserId,
                RatifiedByNameAr = actor?.FullNameAr ?? "مدير الجودة",
                RatifiedAtUtc = snapshot.RatifiedAtUtc,
                SnapshotPayloadJson = snapshot.SnapshotPayloadJson
            };
        }

        private async Task<AuditScopeSnapshot> EnsureFrozenScopeSnapshotAsync(Guid auditId, Guid isoStandardId, Guid callerUserId, string? notes)
        {
            var existing = await _db.AuditScopeSnapshots.FirstOrDefaultAsync(s => s.AuditId == auditId);
            if (existing != null)
            {
                return existing;
            }

            var standard = await _db.IsoStandards.AsNoTracking().FirstOrDefaultAsync(s => s.Id == isoStandardId)
                ?? throw new TransitionValidationException(AuditTransitionErrorCodes.CatalogEmptyOrMissing, "المعيار المرجعي غير موجود.");

            var catalogRequirements = (await _db.IsoRequirements
                .Include(r => r.IsoClause)
                .AsNoTracking()
                .Where(r => r.IsoClause.IsoStandardId == isoStandardId)
                .ToListAsync())
                .OrderBy(r => r.RequirementCode, StringComparer.Ordinal)
                .ToList();

            if (catalogRequirements.Count == 0)
            {
                throw new TransitionValidationException(AuditTransitionErrorCodes.CatalogEmptyOrMissing, "كتالوج المعيار فارغ.");
            }

            var catalogFingerprint = ComputeCatalogFingerprint(standard, catalogRequirements);
            var ratification = await _db.CatalogRatifications
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.IsoStandardId == isoStandardId);

            if (ratification == null ||
                !string.Equals(ratification.RatificationStatus, "Ratified", StringComparison.Ordinal) ||
                string.Equals(ratification.RatificationDecreeRef, "PENDING", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.CatalogNotRatified,
                    "كتالوج المعيار المرجعي غير معتمد رسمياً؛ يجب اعتماد الكتالوج قبل تجميد نطاق التدقيق.");
            }

            if (!string.Equals(ratification.CatalogSha256Fingerprint, catalogFingerprint, StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.CatalogFingerprintMismatch,
                    "بصمة كتالوج المعيار لا تطابق الاعتماد الرسمي.");
            }

            var classifications = await _db.AuditScopeClassifications
                .AsNoTracking()
                .Where(c => c.AuditId == auditId)
                .ToListAsync();

            var clsByReqId = classifications.ToDictionary(c => c.IsoRequirementId);
            var missing = catalogRequirements.Where(r => !clsByReqId.ContainsKey(r.Id)).Select(r => r.RequirementCode).ToList();
            if (missing.Count > 0)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.MissingRequirementClassification,
                    $"لا يمكن اعتماد وتجميد النطاق قبل تصنيف جميع متطلبات المعيار. المتطلبات المتبقية: {string.Join(", ", missing)}.");
            }

            int appCount = 0;
            int naCount = 0;
            var snapshotItems = new List<object>();

            foreach (var req in catalogRequirements)
            {
                var cls = clsByReqId[req.Id];
                var status = (cls.ApplicabilityStatus ?? string.Empty).Trim();
                if (string.Equals(status, "Applicable", StringComparison.Ordinal))
                {
                    appCount++;
                }
                else if (string.Equals(status, "NotApplicable", StringComparison.Ordinal))
                {
                    if (!IsMeaningfulJustification(cls.NonApplicabilityJustification))
                    {
                        throw new TransitionValidationException(
                            AuditTransitionErrorCodes.MissingNonApplicabilityJustification,
                            $"يجب تقديم مبرر موضوعي موثق للمتطلب المستبعد '{req.RequirementCode}'.");
                    }
                    naCount++;
                }
                else
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.RequirementNotClassified,
                        $"المتطلب '{req.RequirementCode}' لم يُصنف بعد (Applicable / NotApplicable).");
                }

                snapshotItems.Add(new
                {
                    requirementId = req.Id,
                    requirementCode = req.RequirementCode,
                    clauseNumber = req.IsoClause?.ClauseNumber ?? string.Empty,
                    applicabilityStatus = status,
                    nonApplicabilityJustification = cls.NonApplicabilityJustification
                });
            }

            AuditScopeExemption? verifiedExemption = null;
            if (appCount == 0)
            {
                var exemption = await _db.AuditScopeExemptions.AsNoTracking().FirstOrDefaultAsync(e => e.AuditId == auditId);
                if (exemption == null ||
                    string.IsNullOrWhiteSpace(exemption.DecreeReference) ||
                    string.Equals(exemption.DecreeReference.Trim(), "PENDING", StringComparison.OrdinalIgnoreCase) ||
                    !IsMeaningfulJustification(exemption.Justification))
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.ZeroApplicabilityMissingExemption,
                        "لا يمكن اعتماد نطاق بصفر متطلبات قابلة للتطبيق دون قرار استثناء رسمي موثق (AuditScopeExemption).");
                }
                verifiedExemption = exemption;
            }

            var payloadJson = verifiedExemption == null
                ? JsonSerializer.Serialize(snapshotItems)
                : JsonSerializer.Serialize(new
                {
                    requirements = snapshotItems,
                    zeroApplicabilityExemption = new
                    {
                        exemptionId = verifiedExemption.Id,
                        decreeReference = verifiedExemption.DecreeReference.Trim(),
                        justification = verifiedExemption.Justification.Trim(),
                        authorizedByUserId = verifiedExemption.AuthorizedByUserId,
                        authorizedAtUtc = verifiedExemption.AuthorizedAtUtc
                    }
                });
            var scopeHashBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{auditId:D}|{catalogFingerprint}|{payloadJson}"));
            var scopeSha = Convert.ToHexString(scopeHashBytes).ToLowerInvariant();

            var snapshot = new AuditScopeSnapshot
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                IsoStandardId = isoStandardId,
                CatalogSha256Fingerprint = catalogFingerprint,
                ScopeSnapshotSha256 = scopeSha,
                TotalRequirementsCount = catalogRequirements.Count,
                ApplicableCount = appCount,
                NotApplicableCount = naCount,
                SnapshotPayloadJson = payloadJson,
                RatificationNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                RatifiedByUserId = callerUserId,
                RatifiedAtUtc = DateTime.UtcNow
            };

            _db.AuditScopeSnapshots.Add(snapshot);
            return snapshot;
        }

        private static void EnsureAuditScopeMutable(Audit audit)
        {
            if (audit.ScopeSnapshot != null)
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.ScopeAlreadyRatifiedOrLocked,
                    "نطاق التدقيق معتمد ومجمد ولا يمكن تعديله بعد الاعتماد أو حفظ اللقطة المرجعية.");
            }

            if (string.Equals(audit.CurrentStatus, "QualityReview", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(audit.CurrentStatus, "ReadyForClosure", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionDisabledException(
                    AuditTransitionErrorCodes.ScopeAlreadyRatifiedOrLocked,
                    $"لا يمكن تعديل نطاق التدقيق في الحالة الحالية '{audit.CurrentStatus}'.");
            }
        }

        private static bool IsMeaningfulJustification(string? justification)
        {
            if (string.IsNullOrWhiteSpace(justification))
            {
                return false;
            }

            var trimmed = justification.Trim();
            if (trimmed.Length < 5)
            {
                return false;
            }

            if (string.Equals(trimmed, "PENDING", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "N/A", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "NONE", StringComparison.OrdinalIgnoreCase) ||
                trimmed.All(c => c == '-' || c == '.' || c == '_'))
            {
                return false;
            }

            return true;
        }

        public static string ComputeCatalogFingerprint(IsoStandard standard, IEnumerable<IsoRequirement> requirements)
        {
            var ordered = requirements
                .OrderBy(r => r.RequirementCode?.Trim() ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(r => r.Id)
                .Select(r => $"{r.Id:D}:{r.RequirementCode?.Trim()}:{r.IsMandatory}");

            var canonical = $"{standard.Id:D}|{standard.Code?.Trim()}|{standard.VersionYear}|{string.Join(";", ordered)}";
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }

    public class IdempotentAuditItemDto : AuditItemDto
    {
        public bool IsReplay { get; set; }
    }

    public class IdempotencyConflictException : Exception
    {
        public IdempotencyConflictException(string message) : base(message)
        {
        }
    }
}
