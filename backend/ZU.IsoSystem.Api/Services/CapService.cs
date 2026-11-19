using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.Concurrency;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Services
{
    public class CapService : ICapService
    {
        private readonly IsoDbContext _context;

        // Process-level deterministic lock dictionary keyed by SHA-256 derived Int64 lock key
        // to guarantee atomic serialization even when running against in-memory/test providers,
        // complemented by PostgreSQL advisory lock when running on Npgsql relational provider.
        private static readonly ConcurrentDictionary<long, SemaphoreSlim> FindingLocks = new();

        public CapService(IsoDbContext context)
        {
            _context = context;
        }

        protected virtual bool IsRelationalDatabase()
            => _context.IsRealRelationalDatabase;

        protected virtual bool SupportsStorageTransactions()
            => _context.IsJsonStorage || IsRelationalDatabase();

        protected virtual bool HasActiveDatabaseTransaction()
            => _context.HasActiveStorageTransaction;

        protected virtual async Task<IDbContextTransaction> BeginDatabaseTransactionAsync(CancellationToken cancellationToken)
            => (await _context.BeginStorageTransactionAsync(cancellationToken))
                ?? throw new InvalidOperationException("Storage context does not support transactions.");

        protected virtual Task ExecuteAdvisoryXactLockSqlAsync(long lockKey, CancellationToken cancellationToken)
            => _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({lockKey});",
                cancellationToken);

        protected virtual Task<int> PersistChangesAsync(CancellationToken cancellationToken)
            => _context.SaveChangesAsync(cancellationToken);

        protected virtual Task<AuditFindingActionEvent?> FindEventByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken)
            => _context.AuditFindingActionEvents
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.IdempotencyKey == idempotencyKey, cancellationToken);

        protected virtual Task<List<AuditFindingActionEvent>> LoadEventsUpToSequenceAsync(
            Guid findingId,
            int targetSequenceNumber,
            CancellationToken cancellationToken)
            => _context.AuditFindingActionEvents
                .AsNoTracking()
                .Where(e => e.FindingId == findingId && e.SequenceNumber <= targetSequenceNumber)
                .OrderBy(e => e.SequenceNumber)
                .ToListAsync(cancellationToken);

        protected virtual Task<User?> FindActiveUserAsync(Guid userId, CancellationToken cancellationToken)
            => _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);

        protected virtual Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken)
            => _context.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == userId && u.IsActive, cancellationToken);

        protected virtual Task<AuditFinding?> LoadFindingWithUnitAsync(Guid findingId, bool asNoTracking, CancellationToken cancellationToken)
        {
            var query = _context.AuditFindings
                .Include(f => f.Audit)
                    .ThenInclude(a => a.OrganizationalUnit);

            return asNoTracking
                ? query.AsNoTracking().FirstOrDefaultAsync(f => f.Id == findingId, cancellationToken)
                : query.FirstOrDefaultAsync(f => f.Id == findingId, cancellationToken);
        }

        protected virtual Task<List<AuditFindingActionEvent>> LoadFindingEventsAsync(Guid findingId, bool asNoTracking, CancellationToken cancellationToken)
        {
            var query = _context.AuditFindingActionEvents
                .Where(e => e.FindingId == findingId)
                .OrderBy(e => e.SequenceNumber);

            return asNoTracking
                ? query.AsNoTracking().ToListAsync(cancellationToken)
                : query.ToListAsync(cancellationToken);
        }

        protected virtual Task<AuditFindingActionProjection?> LoadProjectionAsync(Guid findingId, CancellationToken cancellationToken)
            => _context.AuditFindingActionProjections
                .FirstOrDefaultAsync(p => p.FindingId == findingId, cancellationToken);

        protected virtual Task<EvidenceVersion?> FindEvidenceVersionAsync(Guid versionId, CancellationToken cancellationToken)
            => _context.EvidenceVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == versionId, cancellationToken);

        /// <summary>
        /// Single authoritative state-machine evaluator used by BOTH live event submission (Stage A)
        /// and deterministic projection rebuild (Stage B).
        /// </summary>
        public static (string NextState, Guid? NextAssignee) ValidateAndComputeTransition(
            string currentState,
            Guid? currentAssignee,
            string eventType,
            JsonElement payloadRoot,
            bool isRebuild = false)
        {
            if (string.IsNullOrWhiteSpace(eventType))
            {
                throw new CapDomainException(
                    isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.UnknownEventType,
                    "نوع حدث خطة الإجراءات التصحيحية مفقود أو فارغ.",
                    422);
            }

            switch (eventType)
            {
                case CapEventTypes.ActionAssigned:
                {
                    if (currentState != CapStates.NotAssigned)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IllegalStateTransition,
                            $"الانتقال غير قانوني: لا يمكن تنفيذ '{eventType}' من الحالة '{currentState}'. الحالة المطلوبة: '{CapStates.NotAssigned}'.",
                            409);
                    }

                    if (!payloadRoot.TryGetProperty("assignedToUserId", out var assignedProp) ||
                        assignedProp.ValueKind != JsonValueKind.String ||
                        !Guid.TryParse(assignedProp.GetString(), out var assignedUserId) ||
                        assignedUserId == Guid.Empty)
                    {
                        throw new CapDomainException(
                            isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.InvalidPayload,
                            "يجب تحديد معرف المستخدم المكلف (assignedToUserId) بشكل صحيح عند تكليف الإجراء التصحيحي.",
                            422);
                    }

                    return (CapStates.Assigned, assignedUserId);
                }

                case CapEventTypes.ActionPlanSubmitted:
                {
                    if (currentState != CapStates.Assigned && currentState != CapStates.PlanRejected)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IllegalStateTransition,
                            $"الانتقال غير قانوني: لا يمكن تنفيذ '{eventType}' من الحالة '{currentState}'. الحالة المطلوبة: '{CapStates.Assigned}' أو '{CapStates.PlanRejected}'.",
                            409);
                    }

                    if (!payloadRoot.TryGetProperty("actionPlanDetails", out var planProp) ||
                        planProp.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(planProp.GetString()))
                    {
                        throw new CapDomainException(
                            isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.InvalidPayload,
                            "يجب تقديم تفاصيل خطة الإجراء التصحيحي (actionPlanDetails).",
                            422);
                    }

                    if (currentAssignee == null || currentAssignee == Guid.Empty)
                    {
                        throw new CapDomainException(
                            isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.IllegalStateTransition,
                            "لا يمكن تقديم خطة إجراء تصحيحي بدون وجود مكلف معتمد.",
                            409);
                    }

                    return (CapStates.PlanSubmitted, currentAssignee);
                }

                case CapEventTypes.ActionPlanRejected:
                {
                    if (currentState != CapStates.PlanSubmitted)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IllegalStateTransition,
                            $"الانتقال غير قانوني: لا يمكن تنفيذ '{eventType}' من الحالة '{currentState}'. الحالة المطلوبة: '{CapStates.PlanSubmitted}'.",
                            409);
                    }

                    if (!payloadRoot.TryGetProperty("reviewNotes", out var notesProp) ||
                        notesProp.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(notesProp.GetString()))
                    {
                        throw new CapDomainException(
                            isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.InvalidPayload,
                            "يجب إدخال ملاحظات المراجعة وأسباب الرفض (reviewNotes) عند رفض الخطة.",
                            422);
                    }

                    return (CapStates.PlanRejected, currentAssignee);
                }

                case CapEventTypes.ActionPlanApproved:
                {
                    if (currentState != CapStates.PlanSubmitted)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IllegalStateTransition,
                            $"الانتقال غير قانوني: لا يمكن تنفيذ '{eventType}' من الحالة '{currentState}'. الحالة المطلوبة: '{CapStates.PlanSubmitted}'.",
                            409);
                    }

                    return (CapStates.PlanApproved, currentAssignee);
                }

                case CapEventTypes.VerificationEvidenceSubmitted:
                {
                    if (currentState != CapStates.PlanApproved && currentState != CapStates.EvidenceRejected)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IllegalStateTransition,
                            $"الانتقال غير قانوني: لا يمكن تنفيذ '{eventType}' من الحالة '{currentState}'. الحالة المطلوبة: '{CapStates.PlanApproved}' أو '{CapStates.EvidenceRejected}'.",
                            409);
                    }

                    if (!payloadRoot.TryGetProperty("evidenceVersionId", out var evProp) ||
                        evProp.ValueKind != JsonValueKind.String ||
                        !Guid.TryParse(evProp.GetString(), out var evVersionId) ||
                        evVersionId == Guid.Empty)
                    {
                        throw new CapDomainException(
                            isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.InvalidPayload,
                            "يجب إرفاق معرف إصدار الدليل المعتمد (evidenceVersionId) عند تقديم دليل التحقق.",
                            422);
                    }

                    return (CapStates.EvidenceSubmitted, currentAssignee);
                }

                case CapEventTypes.VerificationEvidenceRejected:
                {
                    if (currentState != CapStates.EvidenceSubmitted)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IllegalStateTransition,
                            $"الانتقال غير قانوني: لا يمكن تنفيذ '{eventType}' من الحالة '{currentState}'. الحالة المطلوبة: '{CapStates.EvidenceSubmitted}'.",
                            409);
                    }

                    if (!payloadRoot.TryGetProperty("reviewNotes", out var notesProp) ||
                        notesProp.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(notesProp.GetString()))
                    {
                        throw new CapDomainException(
                            isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.InvalidPayload,
                            "يجب إدخال ملاحظات المراجعة وأسباب الرفض (reviewNotes) عند رفض دليل التحقق.",
                            422);
                    }

                    return (CapStates.EvidenceRejected, currentAssignee);
                }

                case CapEventTypes.ActionVerifiedAndClosed:
                {
                    if (currentState != CapStates.EvidenceSubmitted)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IllegalStateTransition,
                            $"الانتقال غير قانوني: لا يمكن تنفيذ '{eventType}' من الحالة '{currentState}'. الحالة المطلوبة: '{CapStates.EvidenceSubmitted}'.",
                            409);
                    }

                    return (CapStates.Closed, currentAssignee);
                }

                default:
                    throw new CapDomainException(
                        isRebuild ? CapErrorCodes.CorruptedHistoricalEvent : CapErrorCodes.UnknownEventType,
                        $"نوع الحدث غير معروف أو غير مدعوم في آلة الحالة: '{eventType}'.",
                        422);
            }
        }

        public async Task<CapEventResultDto> SubmitEventAsync(
            SubmitCapEventRequest request,
            Guid authenticatedActorUserId,
            IReadOnlyCollection<string> actorRoles,
            CancellationToken cancellationToken = default)
        {
            if (request == null)
            {
                throw new CapDomainException(CapErrorCodes.InvalidPayload, "طلب الحدث غير صالح.", 400);
            }

            if (authenticatedActorUserId == Guid.Empty)
            {
                throw new CapDomainException(CapErrorCodes.InvalidActorIdentity, "هوية المستخدم المنفذ غير صالحة أو غير موثقة.", 401);
            }

            if (request.FindingId == Guid.Empty || request.AuditId == Guid.Empty)
            {
                throw new CapDomainException(CapErrorCodes.InvalidPayload, "معرف المخالفة ومعرف التدقيق مطلوبان.", 400);
            }

            var normalizedIdempotencyKey = request.IdempotencyKey?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(normalizedIdempotencyKey) || normalizedIdempotencyKey.Length > 100)
            {
                throw new CapDomainException(
                    CapErrorCodes.InvalidIdempotencyKey,
                    "مفتاح الأصالة (IdempotencyKey) مطلوب ويجب ألا يتجاوز 100 حرف.",
                    400);
            }

            // Verify role authorization per event type before acquiring locks
            AuthorizeEventActor(request.EventType, actorRoles);

            // Deterministic lock per FindingId (using SHA-256 derived Int64 key, never Guid.GetHashCode)
            var lockKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                request.FindingId);
            var semaphore = FindingLocks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));

            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var isRelational = IsRelationalDatabase();
                var supportsTx = SupportsStorageTransactions();
                await using var ownedTransaction = (supportsTx && !HasActiveDatabaseTransaction())
                    ? await BeginDatabaseTransactionAsync(cancellationToken)
                    : null;

                await AcquireDatabaseLockIfRelationalAsync(lockKey, cancellationToken);

                // Verify actor exists and is active within the locked transaction
                var actor = await FindActiveUserAsync(authenticatedActorUserId, cancellationToken);

                if (actor == null)
                {
                    throw new CapDomainException(
                        CapErrorCodes.InvalidActorIdentity,
                        "المستخدم المنفذ غير موجود أو غير نشط في النظام.",
                        401);
                }

                // Verify Finding exists and belongs to the specified AuditId
                var finding = await LoadFindingWithUnitAsync(request.FindingId, asNoTracking: false, cancellationToken);

                if (finding == null)
                {
                    throw new CapDomainException(
                        CapErrorCodes.FindingNotFound,
                        "المخالفة المحددة غير موجودة.",
                        404);
                }

                if (finding.AuditId != request.AuditId)
                {
                    throw new CapDomainException(
                        CapErrorCodes.AuditMismatch,
                        "المخالفة لا تنتمي إلى سجل التدقيق المحدد (Finding-to-Audit mismatch).",
                        409);
                }

                // Authoritative V1 pilot scope enforcement: Health Center only
                const string V1PilotUnitCode = "HEALTH_CENTER";
                if (finding.Audit == null || finding.Audit.OrganizationalUnit == null)
                {
                    throw new CapDomainException(
                        CapErrorCodes.FindingNotFound,
                        "بيانات التدقيق أو الوحدة التنظيمية التابعة للمخالفة غير متوفرة.",
                        404);
                }

                if (!string.Equals(finding.Audit.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    throw new CapDomainException(
                        CapErrorCodes.ScopeViolation,
                        $"نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}). الوحدة التابعة للمخالفة: '{finding.Audit.OrganizationalUnit.Code}'.",
                        403);
                }

                // Serialize canonical payload
                var canonicalPayloadJson = BuildCanonicalPayloadJson(request);
                using var payloadDoc = JsonDocument.Parse(canonicalPayloadJson);

                // Check idempotency key across the entire CAP event store
                var existingByKey = await FindEventByIdempotencyKeyAsync(normalizedIdempotencyKey, cancellationToken);

                if (existingByKey != null)
                {
                    if (existingByKey.FindingId != request.FindingId ||
                        existingByKey.AuditId != request.AuditId ||
                        !string.Equals(existingByKey.EventType, request.EventType, StringComparison.Ordinal) ||
                        existingByKey.ActorUserId != authenticatedActorUserId ||
                        !ArePayloadsCanonicallyEqual(existingByKey.Payload, canonicalPayloadJson))
                    {
                        throw new CapDomainException(
                            CapErrorCodes.IdempotencyConflict,
                            "تم استخدام مفتاح الأصالة (IdempotencyKey) مسبقاً مع بيانات أو مخالفة مختلفة.",
                            409);
                    }

                    var (historicalPrevState, historicalCurrState, historicalAssignee) = await ReconstructHistoricalEventStateAsync(
                        existingByKey.FindingId,
                        existingByKey.SequenceNumber,
                        cancellationToken);

                    if (ownedTransaction != null)
                    {
                        await ownedTransaction.CommitAsync(cancellationToken);
                    }

                    return new CapEventResultDto
                    {
                        EventId = existingByKey.Id,
                        FindingId = existingByKey.FindingId,
                        AuditId = existingByKey.AuditId,
                        SequenceNumber = existingByKey.SequenceNumber,
                        EventType = existingByKey.EventType,
                        PreviousState = historicalPrevState,
                        CurrentState = historicalCurrState,
                        ActorUserId = existingByKey.ActorUserId,
                        AssignedToUserId = historicalAssignee,
                        OccurredAtUtc = existingByKey.OccurredAtUtc,
                        IsIdempotentReplay = true
                    };
                }

                // Load ordered event stream to verify sequence continuity before appending
                var existingEvents = await LoadFindingEventsAsync(request.FindingId, asNoTracking: false, cancellationToken);

                var projection = await LoadProjectionAsync(request.FindingId, cancellationToken);

                // Verify sequence integrity of existing stream and projection synchronization
                for (var i = 0; i < existingEvents.Count; i++)
                {
                    var expectedSeq = i + 1;
                    if (existingEvents[i].SequenceNumber != expectedSeq)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.SequenceGapOrOutOfOrder,
                            $"تم اكتشاف فجوة أو خلل في تسلسل الأحداث عند الحدث رقم {existingEvents[i].SequenceNumber} (المتوقع: {expectedSeq}).",
                            409);
                    }
                }

                var currentState = projection?.CurrentActionState ?? CapStates.NotAssigned;
                var currentAssignee = projection?.AssignedToUserId;
                var latestSeq = projection?.LatestSequenceNumber ?? 0;

                if (existingEvents.Count != latestSeq)
                {
                    throw new CapDomainException(
                        CapErrorCodes.DirectBypassRejected,
                        "عدم تطابق بين سجل الأحداث ومسقط الحالة الحالي (Projection out of sync with Event Store). يجب إعادة بناء المسقط أولاً.",
                        409);
                }

                // If assigning a user, verify the target user exists and is active
                if (request.EventType == CapEventTypes.ActionAssigned && request.AssignedToUserId.HasValue)
                {
                    var assigneeExists = await IsActiveUserAsync(request.AssignedToUserId.Value, cancellationToken);
                    if (!assigneeExists)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.InvalidPayload,
                            "المستخدم المكلف غير موجود أو غير نشط.",
                            422);
                    }
                }

                // If submitting verification evidence, verify the evidence version is valid, active, scanned, and belongs to this audit
                if (request.EventType == CapEventTypes.VerificationEvidenceSubmitted && request.EvidenceVersionId.HasValue)
                {
                    var evVersion = await FindEvidenceVersionAsync(request.EvidenceVersionId.Value, cancellationToken);

                    if (evVersion == null ||
                        evVersion.AuditId != request.AuditId ||
                        evVersion.LifecycleStatus != "Active" ||
                        evVersion.SupersededByVersionId != null ||
                        (evVersion.TechnicalValidationStatus != "Passed" && evVersion.TechnicalValidationStatus != "Validated") ||
                        evVersion.FileSecurityScanStatus != "Passed")
                    {
                        throw new CapDomainException(
                            CapErrorCodes.InvalidPayload,
                            "إصدار الدليل المرفق غير صالح أو غير مفحوص أمنياً أو تم استبداله أو لا ينتمي لهذا التدقيق.",
                            422);
                    }
                }

                // Validate state machine transition using the shared authoritative validator
                var (nextState, nextAssignee) = ValidateAndComputeTransition(
                    currentState,
                    currentAssignee,
                    request.EventType,
                    payloadDoc.RootElement,
                    isRebuild: false);

                var nextSequenceNumber = latestSeq + 1;
                var nowUtc = DateTime.UtcNow;

                // DEF-02-CORR-15: Capture invocation-entry tracking state of existing entities
                // before modifying or adding any CAP entities to the shared DbContext.
                var projectionSnapshot = _context.SupportsEntityTracking
                    ? EntityInvocationSnapshot.Capture(_context, projection)
                    : EntityInvocationSnapshot.UntrackedNoOp;
                var findingSnapshot = _context.SupportsEntityTracking
                    ? EntityInvocationSnapshot.Capture(_context, finding)
                    : EntityInvocationSnapshot.UntrackedNoOp;

                var newEvent = new AuditFindingActionEvent
                {
                    Id = Guid.NewGuid(),
                    FindingId = request.FindingId,
                    AuditId = request.AuditId,
                    SequenceNumber = nextSequenceNumber,
                    EventType = request.EventType,
                    ActorUserId = authenticatedActorUserId,
                    OccurredAtUtc = nowUtc,
                    IdempotencyKey = normalizedIdempotencyKey,
                    Payload = canonicalPayloadJson
                };

                _context.AuditFindingActionEvents.Add(newEvent);

                if (projection == null)
                {
                    projection = new AuditFindingActionProjection
                    {
                        FindingId = request.FindingId,
                        AuditId = request.AuditId,
                        CurrentActionState = nextState,
                        AssignedToUserId = nextAssignee,
                        LatestSequenceNumber = nextSequenceNumber,
                        LastEventId = newEvent.Id,
                        UpdatedAtUtc = nowUtc
                    };
                    _context.AuditFindingActionProjections.Add(projection);
                }
                else
                {
                    projection.CurrentActionState = nextState;
                    projection.AssignedToUserId = nextAssignee;
                    projection.LatestSequenceNumber = nextSequenceNumber;
                    projection.LastEventId = newEvent.Id;
                    projection.UpdatedAtUtc = nowUtc;
                }

                // Synchronize parent AuditFinding status when closed
                if (nextState == CapStates.Closed)
                {
                    finding.Status = "Closed";
                    finding.ClosedByUserId = authenticatedActorUserId;
                    finding.ClosedAtUtc = nowUtc;
                }

                try
                {
                    await PersistChangesAsync(cancellationToken);

                    if (ownedTransaction != null)
                    {
                        await ownedTransaction.CommitAsync(cancellationToken);
                    }
                }
                catch (DbUpdateException ex)
                {
                    // DEF-02-CORR-15: Strictly scoped failure cleanup preserving pre-invocation tracking state.
                    // Never clear the entire DbContext change tracker, which would detach unrelated
                    // entities tracked by caller with pending modifications.
                    try
                    {
                        PerformInvocationFailureCleanup(newEvent, projection, projectionSnapshot, finding, findingSnapshot);
                    }
                    catch (Exception cleanupEx)
                    {
                        // CORR-19: Collect all cleanup failures alongside original persistence exception
                        var allFailures = new List<Exception> { ex };
                        if (cleanupEx is AggregateException aggEx)
                        {
                            allFailures.AddRange(aggEx.Flatten().InnerExceptions);
                        }
                        else
                        {
                            allFailures.Add(cleanupEx);
                        }

                        throw new AggregateException(
                            "CRITICAL: Failed to clean up invocation-tracked entities after database persistence failure.",
                            allFailures);
                    }

                    var isPostgres23505 = CheckIsPostgreSqlUniqueViolation(ex);
                    var classification = CheckCapUniqueConstraintViolation(ex);

                    // DEF-02-CORR-01 & DEF-02-CORR-08:
                    // When running on a relational database (PostgreSQL) within an ambient caller-owned transaction (ownedTransaction == null):
                    // In PostgreSQL, ANY SQLSTATE 23505 unique constraint violation aborts the current transaction (entering SQLSTATE 25P02).
                    // 1. We MUST NEVER silently roll back the caller's ambient transaction.
                    // 2. We MUST NEVER query the aborted transaction.
                    // 3. For EVERY 23505 unique violation (idempotency conflict, sequence collision, or unrecognized unique constraint),
                    //    we MUST make the aborted ambient transaction state explicit by throwing CapErrorCodes.AmbientTransactionAborted.
                    // 4. We MUST preserve the original PostgreSQL exception as the inner exception.
                    // 5. We MUST NOT convert unrelated SQLSTATE values (non-23505) into this error.
                    if (isRelational && ownedTransaction == null && isPostgres23505)
                    {
                        var message = classification switch
                        {
                            CapUniqueViolationType.IdempotencyKeyConflict =>
                                "تعذر استرداد نتيجة مفتاح الأصالة (IdempotencyKey) نظراً لتوقف المعاملة المحيطة (Ambient Transaction Aborted - SQLSTATE 23505/25P02). يجب على مالك المعاملة التراجع عنها (Rollback) وإعادة المحاولة.",
                            CapUniqueViolationType.FindingSequenceCollision =>
                                "حدث تعارض في تسلسل أحداث المخالفة أدى إلى إجهاض المعاملة المحيطة (Ambient Transaction Aborted - SQLSTATE 23505/25P02). يجب على مالك المعاملة التراجع عنها (Rollback) وإعادة المحاولة.",
                            _ =>
                                "حدث تعارض في قيد فريد أدى إلى إجهاض المعاملة المحيطة (Ambient Transaction Aborted - SQLSTATE 23505/25P02). يجب على مالك المعاملة التراجع عنها (Rollback) وإعادة المحاولة."
                        };

                        throw new CapDomainException(
                            CapErrorCodes.AmbientTransactionAborted,
                            message,
                            409,
                            ex);
                    }

                    // For service-owned relational transactions (ownedTransaction != null) or non-relational providers:
                    if (classification == CapUniqueViolationType.IdempotencyKeyConflict)
                    {
                        // 1. If we own the transaction, we must deterministically roll back the aborted transaction
                        //    before executing the recovery query on a clean connection state.
                        if (ownedTransaction != null)
                        {
                            try
                            {
                                await ownedTransaction.RollbackAsync(cancellationToken);
                            }
                            catch (Exception rollbackEx)
                            {
                                throw new CapDomainException(
                                    CapErrorCodes.AmbientTransactionAborted,
                                    "فشل التراجع عن المعاملة بعد تعارض مفتاح الأصالة؛ لا يمكن الاستعلام عن حالة المعاملة المتوقفة.",
                                    409,
                                    new AggregateException(ex, rollbackEx));
                            }
                        }

                        var existingEvent = await FindEventByIdempotencyKeyAsync(normalizedIdempotencyKey, cancellationToken);

                        if (existingEvent != null)
                        {
                            if (existingEvent.FindingId == request.FindingId &&
                                existingEvent.AuditId == request.AuditId &&
                                string.Equals(existingEvent.EventType, request.EventType, StringComparison.Ordinal) &&
                                existingEvent.ActorUserId == authenticatedActorUserId &&
                                ArePayloadsCanonicallyEqual(existingEvent.Payload, canonicalPayloadJson))
                            {
                                var (historicalPrevState, historicalCurrState, historicalAssignee) = await ReconstructHistoricalEventStateAsync(
                                    existingEvent.FindingId,
                                    existingEvent.SequenceNumber,
                                    cancellationToken);

                                return new CapEventResultDto
                                {
                                    EventId = existingEvent.Id,
                                    FindingId = existingEvent.FindingId,
                                    AuditId = existingEvent.AuditId,
                                    SequenceNumber = existingEvent.SequenceNumber,
                                    EventType = existingEvent.EventType,
                                    PreviousState = historicalPrevState,
                                    CurrentState = historicalCurrState,
                                    ActorUserId = existingEvent.ActorUserId,
                                    AssignedToUserId = historicalAssignee,
                                    OccurredAtUtc = existingEvent.OccurredAtUtc,
                                    IsIdempotentReplay = true
                                };
                            }

                            throw new CapDomainException(
                                CapErrorCodes.IdempotencyConflict,
                                "تم استخدام مفتاح الأصالة (IdempotencyKey) مسبقاً مع بيانات أو مخالفة مختلفة.",
                                409,
                                ex);
                        }

                        throw new CapDomainException(
                            CapErrorCodes.IdempotencyConflict,
                            "تم استخدام مفتاح الأصالة (IdempotencyKey) مسبقاً.",
                            409,
                            ex);
                    }
                    else if (classification == CapUniqueViolationType.FindingSequenceCollision)
                    {
                        if (ownedTransaction != null)
                        {
                            try
                            {
                                await ownedTransaction.RollbackAsync(cancellationToken);
                            }
                            catch (Exception rollbackEx)
                            {
                                throw new CapDomainException(
                                    CapErrorCodes.SequenceGapOrOutOfOrder,
                                    "حدث تعارض تسلسل متزامن عند إضافة الحدث وفشل التراجع عن المعاملة.",
                                    409,
                                    new AggregateException(ex, rollbackEx));
                            }
                        }

                        throw new CapDomainException(
                            CapErrorCodes.SequenceGapOrOutOfOrder,
                            "حدث تعارض تسلسل متزامن عند إضافة الحدث. يرجى إعادة المحاولة.",
                            409,
                            ex);
                    }

                    // For any other database exception (unrecognized 23505 on owned transaction, or non-23505):
                    if (ownedTransaction != null)
                    {
                        try
                        {
                            await ownedTransaction.RollbackAsync(cancellationToken);
                        }
                        catch (Exception rollbackEx)
                        {
                            throw new AggregateException(
                                "Database operation failed and transaction rollback also failed.",
                                ex,
                                rollbackEx);
                        }
                    }

                    // Any unrelated database exception or non-23505 error bubbles up unmodified
                    throw;
                }

                return new CapEventResultDto
                {
                    EventId = newEvent.Id,
                    FindingId = newEvent.FindingId,
                    AuditId = newEvent.AuditId,
                    SequenceNumber = newEvent.SequenceNumber,
                    EventType = newEvent.EventType,
                    PreviousState = currentState,
                    CurrentState = nextState,
                    ActorUserId = authenticatedActorUserId,
                    AssignedToUserId = nextAssignee,
                    OccurredAtUtc = nowUtc,
                    IsIdempotentReplay = false
                };
            }
            finally
            {
                semaphore.Release();
            }
        }

        public async Task<CapProjectionDto> RebuildProjectionAsync(
            Guid findingId,
            Guid auditId,
            Guid authenticatedActorUserId,
            IReadOnlyCollection<string> actorRoles,
            CancellationToken cancellationToken = default)
        {
            if (authenticatedActorUserId == Guid.Empty)
            {
                throw new CapDomainException(CapErrorCodes.InvalidActorIdentity, "هوية المستخدم المنفذ غير صالحة.", 401);
            }

            if (actorRoles == null || !actorRoles.Contains("ROLE_QUALITY_MANAGER", StringComparer.OrdinalIgnoreCase))
            {
                throw new CapDomainException(
                    CapErrorCodes.UnauthorizedActor,
                    "إعادة بناء مسقط الإجراءات التصحيحية تتطلب صلاحية مدير الجودة حصراً (ROLE_QUALITY_MANAGER).",
                    403);
            }

            var lockKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);
            var semaphore = FindingLocks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));

            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var isRelational = IsRelationalDatabase();
                var supportsTx = SupportsStorageTransactions();
                await using var ownedTransaction = (supportsTx && !HasActiveDatabaseTransaction())
                    ? await BeginDatabaseTransactionAsync(cancellationToken)
                    : null;

                await AcquireDatabaseLockIfRelationalAsync(lockKey, cancellationToken);

                var finding = await _context.AuditFindings
                    .Include(f => f.Audit)
                        .ThenInclude(a => a.OrganizationalUnit)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(f => f.Id == findingId, cancellationToken);

                if (finding == null)
                {
                    throw new CapDomainException(CapErrorCodes.FindingNotFound, "المخالفة غير موجودة.", 404);
                }

                if (finding.AuditId != auditId)
                {
                    throw new CapDomainException(
                        CapErrorCodes.AuditMismatch,
                        "المخالفة لا تنتمي إلى التدقيق المحدد.",
                        409);
                }

                const string V1PilotUnitCode = "HEALTH_CENTER";
                if (finding.Audit?.OrganizationalUnit == null ||
                    !string.Equals(finding.Audit.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    throw new CapDomainException(
                        CapErrorCodes.ScopeViolation,
                        $"نطاق العمليات في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}).",
                        403);
                }

                var events = await _context.AuditFindingActionEvents
                    .AsNoTracking()
                    .Where(e => e.FindingId == findingId)
                    .OrderBy(e => e.SequenceNumber)
                    .ToListAsync(cancellationToken);

            // 1. Validate contiguous 1..N sequence continuity
            // 2. Validate event identity and cross-audit consistency
            // 3. Validate monotonic or non-corrupted timestamp
            // 4. Validate JSON payload syntax and structure
            // 5. Enforce the exact same authoritative state machine transitions
            var (state, assignedToUserId, latestSeq, lastEventId) = ReconstructProjectionStateFromEvents(auditId, events);

                // Atomically replace or update projection
                var existingProjection = await LoadProjectionAsync(findingId, cancellationToken);

                var nowUtc = DateTime.UtcNow;
                if (existingProjection == null)
                {
                    existingProjection = new AuditFindingActionProjection
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        CurrentActionState = state,
                        AssignedToUserId = assignedToUserId,
                        LatestSequenceNumber = latestSeq,
                        LastEventId = lastEventId,
                        UpdatedAtUtc = nowUtc
                    };
                    _context.AuditFindingActionProjections.Add(existingProjection);
                }
                else
                {
                    existingProjection.AuditId = auditId;
                    existingProjection.CurrentActionState = state;
                    existingProjection.AssignedToUserId = assignedToUserId;
                    existingProjection.LatestSequenceNumber = latestSeq;
                    existingProjection.LastEventId = lastEventId;
                    existingProjection.UpdatedAtUtc = nowUtc;
                }

                await PersistChangesAsync(cancellationToken);

                if (ownedTransaction != null)
                {
                    await ownedTransaction.CommitAsync(cancellationToken);
                }

                return new CapProjectionDto
                {
                    FindingId = existingProjection.FindingId,
                    AuditId = existingProjection.AuditId,
                    CurrentActionState = existingProjection.CurrentActionState,
                    AssignedToUserId = existingProjection.AssignedToUserId,
                    LatestSequenceNumber = existingProjection.LatestSequenceNumber,
                    LastEventId = existingProjection.LastEventId,
                    UpdatedAtUtc = existingProjection.UpdatedAtUtc
                };
            }
            finally
            {
                semaphore.Release();
            }
        }

        /// <summary>
        /// Deterministic full-stream projection state reconstruction and integrity verifier
        /// shared by RebuildProjectionAsync and projection integrity verification.
        /// Mirrors PostgreSQL fn_enforce_cap_projection_integrity and fn_rebuild_finding_action_projection.
        /// </summary>
        public static (string CurrentState, Guid? AssignedToUserId, int LatestSequenceNumber, Guid? LastEventId) ReconstructProjectionStateFromEvents(
            Guid auditId,
            IReadOnlyList<AuditFindingActionEvent> events)
        {
            var state = CapStates.NotAssigned;
            Guid? assignedToUserId = null;
            var latestSeq = 0;
            Guid? lastEventId = null;
            DateTime? previousTimestamp = null;

            if (events == null || events.Count == 0)
            {
                return (state, assignedToUserId, latestSeq, lastEventId);
            }

            for (var i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                var expectedSeq = i + 1;

                // 1. Validate contiguous 1..N sequence continuity
                if (ev.SequenceNumber != expectedSeq)
                {
                    throw new CapDomainException(
                        CapErrorCodes.SequenceGapOrOutOfOrder,
                        $"فشل إعادة بناء المسقط: فجوة في تسلسل الأحداث عند الرقم {ev.SequenceNumber} (المتوقع: {expectedSeq}).",
                        409);
                }

                // 2. Validate event identity and cross-audit consistency
                if (ev.Id == Guid.Empty || ev.AuditId != auditId || ev.ActorUserId == Guid.Empty)
                {
                    throw new CapDomainException(
                        CapErrorCodes.CorruptedHistoricalEvent,
                        $"فشل إعادة بناء المسقط: بيانات هوية تالفة في الحدث رقم {ev.SequenceNumber}.",
                        422);
                }

                if (string.IsNullOrWhiteSpace(ev.IdempotencyKey))
                {
                    throw new CapDomainException(
                        CapErrorCodes.CorruptedHistoricalEvent,
                        $"فشل إعادة بناء المسقط: مفتاح الأصالة مفقود في الحدث رقم {ev.SequenceNumber}.",
                        422);
                }

                // 3. Validate monotonic or non-corrupted timestamp
                if (previousTimestamp.HasValue && ev.OccurredAtUtc < previousTimestamp.Value)
                {
                    throw new CapDomainException(
                        CapErrorCodes.CorruptedHistoricalEvent,
                        $"فشل إعادة بناء المسقط: طابع زمني متراجع غير منطقي في الحدث رقم {ev.SequenceNumber}.",
                        422);
                }
                previousTimestamp = ev.OccurredAtUtc;

                // 4. Validate JSON payload syntax and structure
                if (string.IsNullOrWhiteSpace(ev.Payload))
                {
                    throw new CapDomainException(
                        CapErrorCodes.CorruptedHistoricalEvent,
                        $"فشل إعادة بناء المسقط: حمولة الحدث (Payload) فارغة في الحدث رقم {ev.SequenceNumber}.",
                        422);
                }

                JsonDocument doc;
                try
                {
                    doc = JsonDocument.Parse(ev.Payload);
                }
                catch (JsonException)
                {
                    throw new CapDomainException(
                        CapErrorCodes.CorruptedHistoricalEvent,
                        $"فشل إعادة بناء المسقط: حمولة JSON تالفة في الحدث رقم {ev.SequenceNumber}.",
                        422);
                }

                using (doc)
                {
                    if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.CorruptedHistoricalEvent,
                            $"فشل إعادة بناء المسقط: يجب أن تكون حمولة الحدث كائن JSON في الحدث رقم {ev.SequenceNumber}.",
                            422);
                    }

                    // 5. Enforce the exact same authoritative state machine transitions
                    (state, assignedToUserId) = ValidateAndComputeTransition(
                        state,
                        assignedToUserId,
                        ev.EventType,
                        doc.RootElement,
                        isRebuild: true);
                }

                latestSeq = ev.SequenceNumber;
                lastEventId = ev.Id;
            }

            return (state, assignedToUserId, latestSeq, lastEventId);
        }

        /// <summary>
        /// Validates that a candidate AuditFindingActionProjection matches the authoritative event stream
        /// across every security-relevant projection field (finding_id, audit_id, latest_sequence_number,
        /// last_event_id, current_action_state, and assigned_to_user_id), matching PostgreSQL
        /// fn_enforce_cap_projection_integrity().
        /// </summary>
        public static void ValidateProjectionAgainstEventStream(
            AuditFindingActionProjection candidateProjection,
            Guid expectedFindingId,
            Guid expectedAuditId,
            IReadOnlyList<AuditFindingActionEvent> authoritativeEvents)
        {
            if (candidateProjection == null)
            {
                throw new CapDomainException(CapErrorCodes.DirectBypassRejected, "سجل المسقط مفقود.", 409);
            }

            if (candidateProjection.FindingId != expectedFindingId)
            {
                throw new CapDomainException(CapErrorCodes.FindingNotFound, "معرف المخالفة في المسقط غير متطابق.", 404);
            }

            if (candidateProjection.AuditId != expectedAuditId)
            {
                throw new CapDomainException(CapErrorCodes.AuditMismatch, "معرف التدقيق في المسقط لا يتطابق مع المخالفة.", 409);
            }

            var (expectedState, expectedAssignee, expectedSeq, expectedLastEventId) =
                ReconstructProjectionStateFromEvents(expectedAuditId, authoritativeEvents);

            if (candidateProjection.LatestSequenceNumber == 0)
            {
                if (expectedSeq != 0 ||
                    !string.Equals(candidateProjection.CurrentActionState, CapStates.NotAssigned, StringComparison.Ordinal) ||
                    candidateProjection.LastEventId != null ||
                    candidateProjection.AssignedToUserId != null)
                {
                    throw new CapDomainException(
                        CapErrorCodes.DirectBypassRejected,
                        "مسقط ذو تسلسل صفري غير متطابق مع سجل الأحداث المعتمد.",
                        409);
                }
                return;
            }

            if (candidateProjection.LatestSequenceNumber != expectedSeq)
            {
                throw new CapDomainException(
                    CapErrorCodes.DirectBypassRejected,
                    $"رقم تسلسل المسقط ({candidateProjection.LatestSequenceNumber}) لا يتطابق مع تسلسل سجل الأحداث ({expectedSeq}).",
                    409);
            }

            if (candidateProjection.LastEventId != expectedLastEventId)
            {
                throw new CapDomainException(
                    CapErrorCodes.DirectBypassRejected,
                    "معرف الحدث الأخير في المسقط (last_event_id) لا يتطابق مع الحدث المعتمد.",
                    409);
            }

            if (!string.Equals(candidateProjection.CurrentActionState, expectedState, StringComparison.Ordinal))
            {
                throw new CapDomainException(
                    CapErrorCodes.DirectBypassRejected,
                    $"حالة المسقط ({candidateProjection.CurrentActionState}) لا تتطابق مع الحالة المعتمدة ({expectedState}).",
                    409);
            }

            if (candidateProjection.AssignedToUserId != expectedAssignee)
            {
                throw new CapDomainException(
                    CapErrorCodes.DirectBypassRejected,
                    "المستخدم المكلف في المسقط (assigned_to_user_id) لا يتطابق مع المكلف المعتمد في سلسلة الأحداث.",
                    409);
            }
        }

        public async Task<CapProjectionDto?> GetProjectionAsync(
            Guid findingId,
            Guid auditId,
            CancellationToken cancellationToken = default)
        {
            var proj = await _context.AuditFindingActionProjections
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.FindingId == findingId && p.AuditId == auditId, cancellationToken);

            if (proj == null)
            {
                return null;
            }

            return new CapProjectionDto
            {
                FindingId = proj.FindingId,
                AuditId = proj.AuditId,
                CurrentActionState = proj.CurrentActionState,
                AssignedToUserId = proj.AssignedToUserId,
                LatestSequenceNumber = proj.LatestSequenceNumber,
                LastEventId = proj.LastEventId,
                UpdatedAtUtc = proj.UpdatedAtUtc
            };
        }

        public async Task<List<CapEventItemDto>> GetEventsAsync(
            Guid findingId,
            Guid auditId,
            CancellationToken cancellationToken = default)
        {
            var finding = await LoadFindingWithUnitAsync(findingId, asNoTracking: true, cancellationToken);
            if (finding == null)
            {
                throw new CapDomainException(
                    CapErrorCodes.FindingNotFound,
                    "المخالفة المحددة غير موجودة.",
                    404);
            }

            if (finding.AuditId != auditId)
            {
                throw new CapDomainException(
                    CapErrorCodes.AuditMismatch,
                    "المخالفة لا تنتمي إلى سجل التدقيق المحدد.",
                    409);
            }

            var events = await LoadFindingEventsAsync(findingId, asNoTracking: true, cancellationToken);
            var parsedPayloads = new List<(Guid? AssignedToUserId, string? ActionPlanDetails, Guid? EvidenceVersionId, string? ReviewNotes)>(events.Count);
            var userIds = new HashSet<Guid>();

            foreach (var ev in events)
            {
                userIds.Add(ev.ActorUserId);
                Guid? assignedTo = null;
                string? planDetails = null;
                Guid? evVersionId = null;
                string? reviewNotes = null;

                if (!string.IsNullOrWhiteSpace(ev.Payload))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(ev.Payload);
                        var root = doc.RootElement;
                        if (root.TryGetProperty("assignedToUserId", out var aEl) &&
                            aEl.ValueKind == JsonValueKind.String &&
                            Guid.TryParse(aEl.GetString(), out var parsedAssigned))
                        {
                            assignedTo = parsedAssigned;
                            userIds.Add(parsedAssigned);
                        }
                        if (root.TryGetProperty("actionPlanDetails", out var pEl) && pEl.ValueKind == JsonValueKind.String)
                        {
                            planDetails = pEl.GetString();
                        }
                        if (root.TryGetProperty("evidenceVersionId", out var vEl) &&
                            vEl.ValueKind == JsonValueKind.String &&
                            Guid.TryParse(vEl.GetString(), out var parsedVer))
                        {
                            evVersionId = parsedVer;
                        }
                        if (root.TryGetProperty("reviewNotes", out var rEl) && rEl.ValueKind == JsonValueKind.String)
                        {
                            reviewNotes = rEl.GetString();
                        }
                    }
                    catch (JsonException)
                    {
                        // Tolerate legacy/malformed display read safely
                    }
                }

                parsedPayloads.Add((assignedTo, planDetails, evVersionId, reviewNotes));
            }

            var userNames = userIds.Count > 0
                ? await _context.Users
                    .AsNoTracking()
                    .Where(u => userIds.Contains(u.Id))
                    .ToDictionaryAsync(u => u.Id, u => u.FullNameAr, cancellationToken)
                : new Dictionary<Guid, string>();

            var result = new List<CapEventItemDto>(events.Count);
            for (var i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                var p = parsedPayloads[i];
                result.Add(new CapEventItemDto
                {
                    EventId = ev.Id,
                    FindingId = ev.FindingId,
                    AuditId = ev.AuditId,
                    SequenceNumber = ev.SequenceNumber,
                    EventType = ev.EventType,
                    ActorUserId = ev.ActorUserId,
                    ActorNameAr = userNames.GetValueOrDefault(ev.ActorUserId, "مدير الجودة"),
                    AssignedToUserId = p.AssignedToUserId,
                    AssignedToNameAr = p.AssignedToUserId.HasValue ? userNames.GetValueOrDefault(p.AssignedToUserId.Value) : null,
                    OccurredAtUtc = ev.OccurredAtUtc,
                    ActionPlanDetails = p.ActionPlanDetails,
                    EvidenceVersionId = p.EvidenceVersionId,
                    ReviewNotes = p.ReviewNotes,
                    IdempotencyKey = ev.IdempotencyKey
                });
            }

            return result;
        }

        private static void AuthorizeEventActor(string eventType, IReadOnlyCollection<string> actorRoles)
        {
            if (actorRoles == null || actorRoles.Count == 0)
            {
                throw new CapDomainException(
                    CapErrorCodes.UnauthorizedActor,
                    "لا يمتلك المستخدم أي صلاحيات لتنفيذ عمليات الإجراءات التصحيحية.",
                    403);
            }

            var isQualityManager = actorRoles.Contains("ROLE_QUALITY_MANAGER", StringComparer.OrdinalIgnoreCase);

            switch (eventType)
            {
                case CapEventTypes.ActionAssigned:
                case CapEventTypes.ActionPlanSubmitted:
                case CapEventTypes.ActionPlanRejected:
                case CapEventTypes.ActionPlanApproved:
                case CapEventTypes.VerificationEvidenceSubmitted:
                case CapEventTypes.VerificationEvidenceRejected:
                case CapEventTypes.ActionVerifiedAndClosed:
                    if (!isQualityManager)
                    {
                        throw new CapDomainException(
                            CapErrorCodes.UnauthorizedActor,
                            $"العمليات التشغيلية للإجراءات التصحيحية في النسخة V1 مقصورة على مدير الجودة حصراً (ROLE_QUALITY_MANAGER).",
                            403);
                    }
                    break;

                default:
                    throw new CapDomainException(
                        CapErrorCodes.UnknownEventType,
                        $"نوع الحدث غير معروف: '{eventType}'.",
                        422);
            }
        }

        private static string BuildCanonicalPayloadJson(SubmitCapEventRequest request)
        {
            var dict = new SortedDictionary<string, object?>(StringComparer.Ordinal);

            if (request.AssignedToUserId.HasValue && request.AssignedToUserId.Value != Guid.Empty)
            {
                dict["assignedToUserId"] = request.AssignedToUserId.Value.ToString("D");
            }

            if (!string.IsNullOrWhiteSpace(request.ActionPlanDetails))
            {
                dict["actionPlanDetails"] = request.ActionPlanDetails.Trim();
            }

            if (request.EvidenceVersionId.HasValue && request.EvidenceVersionId.Value != Guid.Empty)
            {
                dict["evidenceVersionId"] = request.EvidenceVersionId.Value.ToString("D");
            }

            if (!string.IsNullOrWhiteSpace(request.ReviewNotes))
            {
                dict["reviewNotes"] = request.ReviewNotes.Trim();
            }

            return JsonSerializer.Serialize(dict);
        }

        private static bool ArePayloadsCanonicallyEqual(string payloadA, string payloadB)
        {
            if (string.Equals(payloadA, payloadB, StringComparison.Ordinal))
            {
                return true;
            }

            try
            {
                using var docA = JsonDocument.Parse(payloadA);
                using var docB = JsonDocument.Parse(payloadB);
                var propsA = docA.RootElement.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
                var propsB = docB.RootElement.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).ToList();

                if (propsA.Count != propsB.Count)
                {
                    return false;
                }

                for (var i = 0; i < propsA.Count; i++)
                {
                    if (!string.Equals(propsA[i].Name, propsB[i].Name, StringComparison.Ordinal) ||
                        !string.Equals(propsA[i].Value.ToString(), propsB[i].Value.ToString(), StringComparison.Ordinal))
                    {
                        return false;
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public enum CapUniqueViolationType
        {
            None = 0,
            IdempotencyKeyConflict = 1,
            FindingSequenceCollision = 2
        }

        public sealed class EntityInvocationSnapshot
        {
            private readonly bool _wasTracked;
            private readonly EntityState _entryState;
            private readonly PropertyValues? _entryCurrentValues;
            private readonly PropertyValues? _entryOriginalValues;
            private readonly Dictionary<string, bool>? _entryModifiedFlags;

            private EntityInvocationSnapshot(
                bool wasTracked,
                EntityState entryState,
                PropertyValues? entryCurrentValues,
                PropertyValues? entryOriginalValues,
                Dictionary<string, bool>? entryModifiedFlags)
            {
                _wasTracked = wasTracked;
                _entryState = entryState;
                _entryCurrentValues = entryCurrentValues;
                _entryOriginalValues = entryOriginalValues;
                _entryModifiedFlags = entryModifiedFlags;
            }

            public static readonly EntityInvocationSnapshot UntrackedNoOp =
                new(false, EntityState.Detached, null, null, null);

            public static EntityInvocationSnapshot Capture(DbContext context, object? entity)
            {
                if (entity == null)
                {
                    return new EntityInvocationSnapshot(false, EntityState.Detached, null, null, null);
                }

                // DEF-02-CORR-17: Fail-closed snapshot capture.
                // Do NOT catch arbitrary exceptions here. If snapshot capture fails unexpectedly,
                // propagate the failure immediately before modifying any CAP entity.
                // Never assume the entity was Detached upon unexpected capture failure.
                var entry = context.Entry(entity);
                if (entry == null || entry.State == EntityState.Detached)
                {
                    return new EntityInvocationSnapshot(false, EntityState.Detached, null, null, null);
                }

                var modifiedFlags = new Dictionary<string, bool>();
                foreach (var prop in entry.Properties)
                {
                    modifiedFlags[prop.Metadata.Name] = prop.IsModified;
                }

                return new EntityInvocationSnapshot(
                    wasTracked: true,
                    entryState: entry.State,
                    entryCurrentValues: entry.CurrentValues.Clone(),
                    entryOriginalValues: entry.OriginalValues.Clone(),
                    entryModifiedFlags: modifiedFlags);
            }

            public void Restore(DbContext context, object? entity)
            {
                if (entity == null) return;

                if (!_wasTracked)
                {
                    // Entity was not tracked at invocation entry; if it was added or attached, detach it!
                    var entry = context.Entry(entity);
                    if (entry != null && entry.State != EntityState.Detached)
                    {
                        entry.State = EntityState.Detached;
                    }
                    return;
                }

                var currentEntry = context.Entry(entity);
                if (currentEntry == null || currentEntry.State == EntityState.Detached)
                {
                    // DEF-02-CORR-17: Fail-closed restore.
                    // If the entity was tracked at entry but is now unexpectedly detached,
                    // throw an explicit cleanup exception instead of silently returning.
                    throw new InvalidOperationException(
                        $"Cannot restore invocation-entry state for entity of type '{entity.GetType().Name}': the entity was tracked at invocation entry but is unexpectedly detached.");
                }

                // 1. Restore OriginalValues
                if (_entryOriginalValues != null)
                {
                    currentEntry.OriginalValues.SetValues(_entryOriginalValues);
                }

                // 2. Restore CurrentValues
                if (_entryCurrentValues != null)
                {
                    currentEntry.CurrentValues.SetValues(_entryCurrentValues);
                }

                // 3. Restore EntityState
                currentEntry.State = _entryState;

                // 4. Restore per-property IsModified flags (when state was Modified)
                if (_entryState == EntityState.Modified && _entryModifiedFlags != null)
                {
                    foreach (var prop in currentEntry.Properties)
                    {
                        if (_entryModifiedFlags.TryGetValue(prop.Metadata.Name, out var wasModified))
                        {
                            prop.IsModified = wasModified;
                        }
                    }
                }
            }
        }

        protected virtual void PerformInvocationFailureCleanup(
            AuditFindingActionEvent? newEvent,
            AuditFindingActionProjection? projection,
            EntityInvocationSnapshot projectionSnapshot,
            AuditFinding? finding,
            EntityInvocationSnapshot findingSnapshot)
        {
            if (!_context.SupportsEntityTracking)
            {
                return;
            }

            CleanupInvocationTrackedEntities(newEvent, projection, projectionSnapshot, finding, findingSnapshot);
        }

        private void CleanupInvocationTrackedEntities(
            AuditFindingActionEvent? newEvent,
            AuditFindingActionProjection? projection,
            EntityInvocationSnapshot projectionSnapshot,
            AuditFinding? finding,
            EntityInvocationSnapshot findingSnapshot)
        {
            var cleanupExceptions = new List<Exception>();

            // 1. Attempt newEvent detachment independently
            if (newEvent != null)
            {
                try
                {
                    var evEntry = _context.Entry(newEvent);
                    if (evEntry != null && evEntry.State != EntityState.Detached)
                    {
                        evEntry.State = EntityState.Detached;
                    }
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }
            }

            // 2. Attempt projection restoration independently, even if event detachment failed
            if (projection != null)
            {
                try
                {
                    projectionSnapshot.Restore(_context, projection);
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }
            }

            // 3. Attempt finding restoration independently, even if earlier operations failed
            if (finding != null)
            {
                try
                {
                    findingSnapshot.Restore(_context, finding);
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }
            }

            // 4. If any cleanup failures occurred, surface all of them together
            if (cleanupExceptions.Count > 0)
            {
                throw new AggregateException(
                    "One or more errors occurred during invocation failure cleanup of tracked entities.",
                    cleanupExceptions);
            }
        }

        protected virtual bool CheckIsPostgreSqlUniqueViolation(DbUpdateException ex)
        {
            return IsPostgreSqlUniqueViolation(ex);
        }

        protected virtual CapUniqueViolationType CheckCapUniqueConstraintViolation(DbUpdateException ex)
        {
            return ClassifyCapUniqueConstraintViolation(ex);
        }

        private static Npgsql.PostgresException? FindPostgresException(Exception? ex)
        {
            var current = ex;
            while (current != null)
            {
                if (current is Npgsql.PostgresException pgEx)
                {
                    return pgEx;
                }
                current = current.InnerException;
            }
            return null;
        }

        public static bool IsPostgreSqlUniqueViolation(DbUpdateException ex)
        {
            if (ex == null) return false;

            if (ex is ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonStorageConstraintException jsEx)
            {
                return string.Equals(jsEx.SqlState, "23505", StringComparison.OrdinalIgnoreCase);
            }

            // Production classification: ONLY an actual Npgsql.PostgresException in the exception chain with SqlState == "23505"
            var pgEx = FindPostgresException(ex);
            if (pgEx != null)
            {
                return string.Equals(pgEx.SqlState, "23505", StringComparison.OrdinalIgnoreCase);
            }

            // In production: Never accept Exception.Data, message text, or constraint names
            return false;
        }

        public static CapUniqueViolationType ClassifyCapUniqueConstraintViolation(DbUpdateException ex)
        {
            if (ex == null) return CapUniqueViolationType.None;

            if (ex is ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonStorageConstraintException jsEx)
            {
                if (!string.Equals(jsEx.SqlState, "23505", StringComparison.OrdinalIgnoreCase))
                {
                    return CapUniqueViolationType.None;
                }

                return ClassifyConstraintName(jsEx.ConstraintName);
            }

            // Production classification: ONLY an actual Npgsql.PostgresException with SqlState == "23505"
            var pgEx = FindPostgresException(ex);
            if (pgEx != null)
            {
                if (!string.Equals(pgEx.SqlState, "23505", StringComparison.OrdinalIgnoreCase))
                {
                    return CapUniqueViolationType.None;
                }

                return ClassifyConstraintName(pgEx.ConstraintName);
            }

            // In production: Never accept Exception.Data, message text, or constraint names
            return CapUniqueViolationType.None;
        }

        private static CapUniqueViolationType ClassifyConstraintName(string? constraintName)
        {
            if (string.IsNullOrEmpty(constraintName))
            {
                return CapUniqueViolationType.None;
            }

            // CORR-20: Strict case-sensitive PostgreSQL constraint mapping using StringComparison.Ordinal.
            // PostgreSQL quoted identifiers are case-sensitive. Only exact lowercase names receive domain classification.
            // Any other name, including uppercase or mixed-case quoted variants, must return None.
            if (string.Equals(constraintName, "idx_cap_events_idempotency", StringComparison.Ordinal))
            {
                return CapUniqueViolationType.IdempotencyKeyConflict;
            }

            if (string.Equals(constraintName, "uq_cap_event_finding_sequence", StringComparison.Ordinal))
            {
                return CapUniqueViolationType.FindingSequenceCollision;
            }

            return CapUniqueViolationType.None;
        }

        private async Task<(string PreviousState, string CurrentState, Guid? AssignedToUserId)> ReconstructHistoricalEventStateAsync(
            Guid findingId,
            int targetSequenceNumber,
            CancellationToken cancellationToken)
        {
            if (targetSequenceNumber < 1)
            {
                throw new CapDomainException(
                    CapErrorCodes.SequenceGapOrOutOfOrder,
                    $"رقم تسلسل الحدث غير صالح ({targetSequenceNumber}).",
                    409);
            }

            var events = await LoadEventsUpToSequenceAsync(findingId, targetSequenceNumber, cancellationToken);

            return ReconstructHistoricalEventStateFromEvents(events, targetSequenceNumber);
        }

        public static (string PreviousState, string CurrentState, Guid? AssignedToUserId) ReconstructHistoricalEventStateFromEvents(
            IReadOnlyList<AuditFindingActionEvent> events,
            int targetSequenceNumber)
        {
            if (targetSequenceNumber < 1)
            {
                throw new CapDomainException(
                    CapErrorCodes.SequenceGapOrOutOfOrder,
                    $"رقم تسلسل الحدث غير صالح ({targetSequenceNumber}).",
                    409);
            }

            if (events == null || events.Count != targetSequenceNumber)
            {
                throw new CapDomainException(
                    CapErrorCodes.SequenceGapOrOutOfOrder,
                    $"تعذر استرجاع التسلسل التاريخي للأحداث حتى التسلسل {targetSequenceNumber}. عدد الأحداث المتوفرة: {events?.Count ?? 0}.",
                    409);
            }

            var state = CapStates.NotAssigned;
            Guid? assignedToUserId = null;
            string previousState = CapStates.NotAssigned;

            for (var i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                var expectedSeq = i + 1;
                if (ev.SequenceNumber != expectedSeq)
                {
                    throw new CapDomainException(
                        CapErrorCodes.SequenceGapOrOutOfOrder,
                        $"فجوة في التسلسل التاريخي للأحداث عند التسلسل {ev.SequenceNumber} (المتوقع {expectedSeq}).",
                        409);
                }

                previousState = state;

                using var payloadDoc = JsonDocument.Parse(ev.Payload);
                (state, assignedToUserId) = ValidateAndComputeTransition(
                    state,
                    assignedToUserId,
                    ev.EventType,
                    payloadDoc.RootElement,
                    isRebuild: true);
            }

            return (previousState, state, assignedToUserId);
        }

        protected virtual async Task AcquireDatabaseLockIfRelationalAsync(long lockKey, CancellationToken cancellationToken)
        {
            if (IsRelationalDatabase())
            {
                if (!HasActiveDatabaseTransaction())
                {
                    throw new InvalidOperationException(
                        "CRITICAL CONCURRENCY VIOLATION: Cannot acquire transaction-scoped PostgreSQL advisory lock (pg_advisory_xact_lock) without an active database transaction.");
                }

                await ExecuteAdvisoryXactLockSqlAsync(lockKey, cancellationToken);
            }
        }
    }
}

