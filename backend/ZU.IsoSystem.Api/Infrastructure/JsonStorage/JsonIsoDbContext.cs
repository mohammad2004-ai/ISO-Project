using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    internal interface IJsonDbSetMarker
    {
        Type ElementType { get; }
        IQueryable CreateSnapshotQueryable(JsonIsoStateSnapshot snapshot);
    }

    /// <summary>
    /// Native JSON-backed drop-in implementation of IsoDbContext.
    /// Executes zero PostgreSQL or EF Core relational runtime code while preserving
    /// full LINQ / async query compatibility, transactional WAL saves, and read-committed isolation.
    /// </summary>
    public sealed class JsonIsoDbContext : IsoDbContext
    {
        private readonly IJsonStore _store;
        private readonly IJsonConcurrencyManager _concurrency;
        private readonly IJsonTransactionManager _transactionManager;
        private readonly ILogger<JsonIsoDbContext>? _logger;
        private readonly List<Action> _pendingMutations = new();
        private readonly List<object> _pendingAddedEntities = new();
        private IJsonTransactionSession? _ownedSession;

        private readonly JsonDbSet<EvidenceSecurityScanEvent> _evidenceSecurityScanEvents;
        private readonly JsonDbSet<TrustedSecurityScannerIdentity> _trustedSecurityScannerIdentities;
        private readonly JsonDbSet<OrganizationalUnit> _organizationalUnits;
        private readonly JsonDbSet<User> _users;
        private readonly JsonDbSet<UserRoleAssignment> _userRoleAssignments;
        private readonly JsonDbSet<QualityOfficerAppointment> _qualityOfficerAppointments;
        private readonly JsonDbSet<IsoStandard> _isoStandards;
        private readonly JsonDbSet<IsoClause> _isoClauses;
        private readonly JsonDbSet<IsoRequirement> _isoRequirements;
        private readonly JsonDbSet<AuditCycle> _auditCycles;
        private readonly JsonDbSet<Audit> _audits;
        private readonly JsonDbSet<WorkflowTransition> _workflowTransitions;
        private readonly JsonDbSet<EvidenceDocument> _evidenceDocuments;
        private readonly JsonDbSet<EvidenceVersion> _evidenceVersions;
        private readonly JsonDbSet<EvidenceRequirementMapping> _evidenceRequirementMappings;
        private readonly JsonDbSet<AuditFinding> _auditFindings;
        private readonly JsonDbSet<AuditScopeClassification> _auditScopeClassifications;
        private readonly JsonDbSet<AuditScopeExemption> _auditScopeExemptions;
        private readonly JsonDbSet<AuditScopeSnapshot> _auditScopeSnapshots;
        private readonly JsonDbSet<CatalogRatification> _catalogRatifications;
        private readonly JsonDbSet<AuditFindingActionEvent> _auditFindingActionEvents;
        private readonly JsonDbSet<AuditFindingActionProjection> _auditFindingActionProjections;
        private readonly JsonDbSet<QualityPolicy> _qualityPolicies;
        private readonly JsonDbSet<QualityPolicyVersion> _qualityPolicyVersions;
        private readonly JsonDbSet<QualityPolicyRequirementLink> _qualityPolicyRequirementLinks;
        private readonly JsonDbSet<QualityPolicyAuditLink> _qualityPolicyAuditLinks;
        private readonly JsonDbSet<OfficialAuditReport> _officialAuditReports;
        private readonly JsonDbSet<AiAnalysisRun> _aiAnalysisRuns;
        private readonly JsonDbSet<AiAnalysisRunEvidenceVersion> _aiAnalysisRunEvidenceVersions;
        private readonly JsonDbSet<AiFindingDraft> _aiFindingDrafts;
        private readonly JsonDbSet<AiAgentTrace> _aiAgentTraces;
        private readonly JsonDbSet<AiDraftReviewDecision> _aiDraftReviewDecisions;
        private readonly JsonDbSet<InstitutionalChecklist> _institutionalChecklists;
        private readonly JsonDbSet<InstitutionalAuditDomain> _institutionalAuditDomains;
        private readonly JsonDbSet<InstitutionalChecklistQuestion> _institutionalChecklistQuestions;
        private readonly JsonDbSet<InstitutionalRequiredEvidenceItem> _institutionalRequiredEvidenceItems;
        private readonly JsonDbSet<InstitutionalQuestionRequiredEvidence> _institutionalQuestionRequiredEvidences;
        private readonly JsonDbSet<AuditChecklistAssessment> _auditChecklistAssessments;
        private readonly JsonDbSet<AuditChecklistEvidenceSlotObservation> _auditChecklistEvidenceSlotObservations;
        private readonly JsonDbSet<AuditChecklistEvidenceLink> _auditChecklistEvidenceLinks;
        private readonly JsonDbSet<AuditChecklistFindingLink> _auditChecklistFindingLinks;
        private readonly JsonDbSet<InstitutionalHistoricalRecord> _institutionalHistoricalRecords;
        private readonly JsonDbSet<AuditAuthorizationGate> _auditAuthorizationGates;
        private readonly JsonDbSet<AuditAuthorizationGateEvent> _auditAuthorizationGateEvents;
        private readonly JsonDbSet<InstitutionalCycleConfig> _institutionalCycleConfigs;
        private readonly JsonDbSet<OfficialAuditReportRecommendation> _officialAuditReportRecommendations;
        private readonly JsonDbSet<UnitSubmissionRequest> _unitSubmissionRequests;
        private readonly JsonDbSet<UnitSubmissionRevision> _unitSubmissionRevisions;
        private readonly JsonDbSet<UnitSubmissionAttachment> _unitSubmissionAttachments;
        private readonly JsonDbSet<UnitSubmissionAttachmentScanEvent> _unitSubmissionAttachmentScanEvents;
        private readonly JsonDbSet<UnitSubmissionEvent> _unitSubmissionEvents;
        private readonly JsonDbSet<HealthCenterRepAssignment> _healthCenterRepAssignments;

        public JsonIsoDbContext(
            IJsonStore store,
            IJsonConcurrencyManager concurrency,
            IJsonTransactionManager transactionManager,
            ILogger<JsonIsoDbContext>? logger = null)
            : base(new DbContextOptionsBuilder<IsoDbContext>().Options)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _concurrency = concurrency ?? throw new ArgumentNullException(nameof(concurrency));
            _transactionManager = transactionManager ?? throw new ArgumentNullException(nameof(transactionManager));
            _logger = logger;

            _evidenceSecurityScanEvents = CreateSet<EvidenceSecurityScanEvent>();
            _trustedSecurityScannerIdentities = CreateSet<TrustedSecurityScannerIdentity>();
            _organizationalUnits = CreateSet<OrganizationalUnit>();
            _users = CreateSet<User>();
            _userRoleAssignments = CreateSet<UserRoleAssignment>();
            _qualityOfficerAppointments = CreateSet<QualityOfficerAppointment>();
            _isoStandards = CreateSet<IsoStandard>();
            _isoClauses = CreateSet<IsoClause>();
            _isoRequirements = CreateSet<IsoRequirement>();
            _auditCycles = CreateSet<AuditCycle>();
            _audits = CreateSet<Audit>();
            _workflowTransitions = CreateSet<WorkflowTransition>();
            _evidenceDocuments = CreateSet<EvidenceDocument>();
            _evidenceVersions = CreateSet<EvidenceVersion>();
            _evidenceRequirementMappings = CreateSet<EvidenceRequirementMapping>();
            _auditFindings = CreateSet<AuditFinding>();
            _auditScopeClassifications = CreateSet<AuditScopeClassification>();
            _auditScopeExemptions = CreateSet<AuditScopeExemption>();
            _auditScopeSnapshots = CreateSet<AuditScopeSnapshot>();
            _catalogRatifications = CreateSet<CatalogRatification>();
            _auditFindingActionEvents = CreateSet<AuditFindingActionEvent>();
            _auditFindingActionProjections = CreateSet<AuditFindingActionProjection>();
            _qualityPolicies = CreateSet<QualityPolicy>();
            _qualityPolicyVersions = CreateSet<QualityPolicyVersion>();
            _qualityPolicyRequirementLinks = CreateSet<QualityPolicyRequirementLink>();
            _qualityPolicyAuditLinks = CreateSet<QualityPolicyAuditLink>();
            _officialAuditReports = CreateSet<OfficialAuditReport>();
            _aiAnalysisRuns = CreateSet<AiAnalysisRun>();
            _aiAnalysisRunEvidenceVersions = CreateSet<AiAnalysisRunEvidenceVersion>();
            _aiFindingDrafts = CreateSet<AiFindingDraft>();
            _aiAgentTraces = CreateSet<AiAgentTrace>();
            _aiDraftReviewDecisions = CreateSet<AiDraftReviewDecision>();
            _institutionalChecklists = CreateSet<InstitutionalChecklist>();
            _institutionalAuditDomains = CreateSet<InstitutionalAuditDomain>();
            _institutionalChecklistQuestions = CreateSet<InstitutionalChecklistQuestion>();
            _institutionalRequiredEvidenceItems = CreateSet<InstitutionalRequiredEvidenceItem>();
            _institutionalQuestionRequiredEvidences = CreateSet<InstitutionalQuestionRequiredEvidence>();
            _auditChecklistAssessments = CreateSet<AuditChecklistAssessment>();
            _auditChecklistEvidenceSlotObservations = CreateSet<AuditChecklistEvidenceSlotObservation>();
            _auditChecklistEvidenceLinks = CreateSet<AuditChecklistEvidenceLink>();
            _auditChecklistFindingLinks = CreateSet<AuditChecklistFindingLink>();
            _institutionalHistoricalRecords = CreateSet<InstitutionalHistoricalRecord>();
            _auditAuthorizationGates = CreateSet<AuditAuthorizationGate>();
            _auditAuthorizationGateEvents = CreateSet<AuditAuthorizationGateEvent>();
            _institutionalCycleConfigs = CreateSet<InstitutionalCycleConfig>();
            _officialAuditReportRecommendations = CreateSet<OfficialAuditReportRecommendation>();
            _unitSubmissionRequests = CreateSet<UnitSubmissionRequest>();
            _unitSubmissionRevisions = CreateSet<UnitSubmissionRevision>();
            _unitSubmissionAttachments = CreateSet<UnitSubmissionAttachment>();
            _unitSubmissionAttachmentScanEvents = CreateSet<UnitSubmissionAttachmentScanEvent>();
            _unitSubmissionEvents = CreateSet<UnitSubmissionEvent>();
            _healthCenterRepAssignments = CreateSet<HealthCenterRepAssignment>();
        }

        private JsonDbSet<T> CreateSet<T>() where T : class
            => new(this, _store, _concurrency, _transactionManager);

        /// <summary>
        /// Optional test hook invoked immediately before persisting changes.
        /// </summary>
        public Func<CancellationToken, Task>? OnBeforePersistAsync { get; set; }

        public IJsonStore JsonStore => _store;
        public IJsonConcurrencyManager JsonConcurrency => _concurrency;
        public IJsonTransactionManager JsonTransactionManager => _transactionManager;

        internal bool IsOwningActiveTransaction =>
            _transactionManager.HasActiveTransaction &&
            _ownedSession != null &&
            !_ownedSession.IsCompleted &&
            ReferenceEquals(_ownedSession, _transactionManager.CurrentTransaction);

        internal JsonIsoStateSnapshot GetEffectiveSnapshotForReads()
        {
            if (_transactionManager.HasActiveTransaction && !IsOwningActiveTransaction)
            {
                return _store.CommittedState;
            }

            return _store.WorkingState;
        }

        internal void StageOrApplyMutation(Action mutation, object? addedEntity = null)
        {
            if (IsOwningActiveTransaction)
            {
                _concurrency.ExecuteUnderStateMutationLock(mutation);
                return;
            }

            lock (_pendingMutations)
            {
                _pendingMutations.Add(mutation);
                if (addedEntity != null)
                {
                    _pendingAddedEntities.Add(addedEntity);
                }
            }
        }

        internal TEntity? FindPendingAdded<TEntity>(Func<TEntity, bool> match) where TEntity : class
        {
            lock (_pendingMutations)
            {
                return _pendingAddedEntities.OfType<TEntity>().FirstOrDefault(match);
            }
        }

        public override bool IsRealRelationalDatabase => false;
        public override bool IsJsonStorage => true;
        public override bool SupportsTransactions => true;
        public override bool SupportsEntityTracking => false;
        public override bool HasActiveStorageTransaction => IsOwningActiveTransaction;

        public override async Task<IDbContextTransaction?> BeginStorageTransactionAsync(CancellationToken cancellationToken = default)
        {
            var session = await _transactionManager.BeginTransactionAsync(cancellationToken);
            _ownedSession = session;
            return session;
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            // Intentionally no relational or EF provider configured.
        }

        private Action DrainPendingMutationsAction()
        {
            List<Action> batch;
            lock (_pendingMutations)
            {
                batch = _pendingMutations.ToList();
                _pendingMutations.Clear();
                _pendingAddedEntities.Clear();
            }

            return () =>
            {
                foreach (var act in batch)
                {
                    act();
                }
            };
        }

        public override int SaveChanges()
        {
            if (OnBeforePersistAsync != null)
            {
                OnBeforePersistAsync(CancellationToken.None).GetAwaiter().GetResult();
            }

            _transactionManager.PersistPendingChanges(DrainPendingMutationsAction(), IsOwningActiveTransaction);
            return 1;
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess) => SaveChanges();

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (OnBeforePersistAsync != null)
            {
                await OnBeforePersistAsync(cancellationToken);
            }

            await _transactionManager.PersistPendingChangesAsync(DrainPendingMutationsAction(), IsOwningActiveTransaction, cancellationToken);
            return 1;
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
            => SaveChangesAsync(cancellationToken);

        public override DbSet<EvidenceSecurityScanEvent> EvidenceSecurityScanEvents => _evidenceSecurityScanEvents;
        public override DbSet<TrustedSecurityScannerIdentity> TrustedSecurityScannerIdentities => _trustedSecurityScannerIdentities;
        public override DbSet<OrganizationalUnit> OrganizationalUnits => _organizationalUnits;
        public override DbSet<User> Users => _users;
        public override DbSet<UserRoleAssignment> UserRoleAssignments => _userRoleAssignments;
        public override DbSet<QualityOfficerAppointment> QualityOfficerAppointments => _qualityOfficerAppointments;
        public override DbSet<IsoStandard> IsoStandards => _isoStandards;
        public override DbSet<IsoClause> IsoClauses => _isoClauses;
        public override DbSet<IsoRequirement> IsoRequirements => _isoRequirements;
        public override DbSet<AuditCycle> AuditCycles => _auditCycles;
        public override DbSet<Audit> Audits => _audits;
        public override DbSet<WorkflowTransition> WorkflowTransitions => _workflowTransitions;
        public override DbSet<EvidenceDocument> EvidenceDocuments => _evidenceDocuments;
        public override DbSet<EvidenceVersion> EvidenceVersions => _evidenceVersions;
        public override DbSet<EvidenceRequirementMapping> EvidenceRequirementMappings => _evidenceRequirementMappings;
        public override DbSet<AuditFinding> AuditFindings => _auditFindings;
        public override DbSet<AuditScopeClassification> AuditScopeClassifications => _auditScopeClassifications;
        public override DbSet<AuditScopeExemption> AuditScopeExemptions => _auditScopeExemptions;
        public override DbSet<AuditScopeSnapshot> AuditScopeSnapshots => _auditScopeSnapshots;
        public override DbSet<CatalogRatification> CatalogRatifications => _catalogRatifications;
        public override DbSet<AuditFindingActionEvent> AuditFindingActionEvents => _auditFindingActionEvents;
        public override DbSet<AuditFindingActionProjection> AuditFindingActionProjections => _auditFindingActionProjections;
        public override DbSet<QualityPolicy> QualityPolicies => _qualityPolicies;
        public override DbSet<QualityPolicyVersion> QualityPolicyVersions => _qualityPolicyVersions;
        public override DbSet<QualityPolicyRequirementLink> QualityPolicyRequirementLinks => _qualityPolicyRequirementLinks;
        public override DbSet<QualityPolicyAuditLink> QualityPolicyAuditLinks => _qualityPolicyAuditLinks;
        public override DbSet<OfficialAuditReport> OfficialAuditReports => _officialAuditReports;
        public override DbSet<AiAnalysisRun> AiAnalysisRuns => _aiAnalysisRuns;
        public override DbSet<AiAnalysisRunEvidenceVersion> AiAnalysisRunEvidenceVersions => _aiAnalysisRunEvidenceVersions;
        public override DbSet<AiFindingDraft> AiFindingDrafts => _aiFindingDrafts;
        public override DbSet<AiAgentTrace> AiAgentTraces => _aiAgentTraces;
        public override DbSet<AiDraftReviewDecision> AiDraftReviewDecisions => _aiDraftReviewDecisions;
        public override DbSet<InstitutionalChecklist> InstitutionalChecklists => _institutionalChecklists;
        public override DbSet<InstitutionalAuditDomain> InstitutionalAuditDomains => _institutionalAuditDomains;
        public override DbSet<InstitutionalChecklistQuestion> InstitutionalChecklistQuestions => _institutionalChecklistQuestions;
        public override DbSet<InstitutionalRequiredEvidenceItem> InstitutionalRequiredEvidenceItems => _institutionalRequiredEvidenceItems;
        public override DbSet<InstitutionalQuestionRequiredEvidence> InstitutionalQuestionRequiredEvidences => _institutionalQuestionRequiredEvidences;
        public override DbSet<AuditChecklistAssessment> AuditChecklistAssessments => _auditChecklistAssessments;
        public override DbSet<AuditChecklistEvidenceSlotObservation> AuditChecklistEvidenceSlotObservations => _auditChecklistEvidenceSlotObservations;
        public override DbSet<AuditChecklistEvidenceLink> AuditChecklistEvidenceLinks => _auditChecklistEvidenceLinks;
        public override DbSet<AuditChecklistFindingLink> AuditChecklistFindingLinks => _auditChecklistFindingLinks;
        public override DbSet<InstitutionalHistoricalRecord> InstitutionalHistoricalRecords => _institutionalHistoricalRecords;
        public override DbSet<AuditAuthorizationGate> AuditAuthorizationGates => _auditAuthorizationGates;
        public override DbSet<AuditAuthorizationGateEvent> AuditAuthorizationGateEvents => _auditAuthorizationGateEvents;
        public override DbSet<InstitutionalCycleConfig> InstitutionalCycleConfigs => _institutionalCycleConfigs;
        public override DbSet<OfficialAuditReportRecommendation> OfficialAuditReportRecommendations => _officialAuditReportRecommendations;
        public override DbSet<UnitSubmissionRequest> UnitSubmissionRequests => _unitSubmissionRequests;
        public override DbSet<UnitSubmissionRevision> UnitSubmissionRevisions => _unitSubmissionRevisions;
        public override DbSet<UnitSubmissionAttachment> UnitSubmissionAttachments => _unitSubmissionAttachments;
        public override DbSet<UnitSubmissionAttachmentScanEvent> UnitSubmissionAttachmentScanEvents => _unitSubmissionAttachmentScanEvents;
        public override DbSet<UnitSubmissionEvent> UnitSubmissionEvents => _unitSubmissionEvents;
        public override DbSet<HealthCenterRepAssignment> HealthCenterRepAssignments => _healthCenterRepAssignments;

        private sealed class JsonDbSet<TEntity> : DbSet<TEntity>,
            IOrderedQueryable<TEntity>,
            IAsyncEnumerable<TEntity>,
            IJsonDbSetMarker
            where TEntity : class
        {
            private static readonly PropertyInfo? PrimaryKeyProperty = ResolvePrimaryKeyProperty();

            private readonly JsonIsoDbContext _owner;
            private readonly IJsonStore _store;
            private readonly IJsonConcurrencyManager _concurrency;
            private readonly IJsonTransactionManager _transactionManager;
            private readonly JsonAsyncQueryProvider _provider;
            private readonly Expression _expression;

            public JsonDbSet(
                JsonIsoDbContext owner,
                IJsonStore store,
                IJsonConcurrencyManager concurrency,
                IJsonTransactionManager transactionManager)
            {
                _owner = owner;
                _store = store;
                _concurrency = concurrency;
                _transactionManager = transactionManager;
                _provider = new JsonAsyncQueryProvider(owner, store, concurrency, transactionManager);
                _expression = Expression.Constant(this);
            }

            private static PropertyInfo? ResolvePrimaryKeyProperty()
            {
                foreach (var prop in typeof(TEntity).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (prop.GetCustomAttribute<KeyAttribute>() != null)
                    {
                        return prop;
                    }
                }

                return typeof(TEntity).GetProperty("Id", BindingFlags.Public | BindingFlags.Instance)
                    ?? typeof(TEntity).GetProperty("FindingId", BindingFlags.Public | BindingFlags.Instance);
            }

            public Type ElementType => typeof(TEntity);
            public Expression Expression => _expression;
            public IQueryProvider Provider => _provider;

            public override IEntityType EntityType =>
                throw new NotSupportedException($"JsonDbSet<{typeof(TEntity).Name}> does not expose an EF Core IEntityType.");

            public IQueryable CreateSnapshotQueryable(JsonIsoStateSnapshot snapshot)
            {
                var list = snapshot.GetTypedList<TEntity>();
                return list.ToList().AsQueryable();
            }

            private JsonIsoStateSnapshot GetEffectiveSnapshotForReads()
                => _owner.GetEffectiveSnapshotForReads();

            public IEnumerator<TEntity> GetEnumerator()
            {
                _store.EnsureInitialized();
                if (!_transactionManager.HasActiveTransaction)
                {
                    _store.ReloadExternalChangesIfNeededAsync().GetAwaiter().GetResult();
                }

                return _concurrency.ExecuteUnderReadLock(() =>
                {
                    var items = GetEffectiveSnapshotForReads().GetTypedList<TEntity>().ToList();
                    return items.GetEnumerator();
                });
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public override IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            {
                return new JsonSnapshotAsyncEnumerator<TEntity>(async ct =>
                {
                    await _store.EnsureInitializedAsync(ct);
                    if (!_transactionManager.HasActiveTransaction)
                    {
                        await _store.ReloadExternalChangesIfNeededAsync(ct);
                    }

                    return _concurrency.ExecuteUnderReadLock(() =>
                        GetEffectiveSnapshotForReads().GetTypedList<TEntity>().ToList());
                }, cancellationToken);
            }

            public override TEntity? Find(params object?[]? keyValues)
            {
                var pkProp = PrimaryKeyProperty;
                if (keyValues == null || keyValues.Length != 1 || pkProp == null)
                {
                    return null;
                }

                var key = keyValues[0];
                if (key == null) return null;

                _store.EnsureInitialized();
                if (!_transactionManager.HasActiveTransaction)
                {
                    _store.ReloadExternalChangesIfNeededAsync().GetAwaiter().GetResult();
                }

                return _concurrency.ExecuteUnderReadLock(() =>
                {
                    var pending = _owner.FindPendingAdded<TEntity>(item => Equals(pkProp.GetValue(item), key));
                    if (pending != null) return pending;

                    foreach (var item in GetEffectiveSnapshotForReads().GetTypedList<TEntity>())
                    {
                        if (Equals(pkProp.GetValue(item), key))
                        {
                            return item;
                        }
                    }

                    return null;
                });
            }

            public override ValueTask<TEntity?> FindAsync(params object?[]? keyValues)
                => FindAsync(keyValues, CancellationToken.None);

            public override async ValueTask<TEntity?> FindAsync(object?[]? keyValues, CancellationToken cancellationToken)
            {
                var pkProp = PrimaryKeyProperty;
                if (keyValues == null || keyValues.Length != 1 || pkProp == null)
                {
                    return null;
                }

                var key = keyValues[0];
                if (key == null) return null;

                await _store.EnsureInitializedAsync(cancellationToken);
                if (!_transactionManager.HasActiveTransaction)
                {
                    await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
                }

                return _concurrency.ExecuteUnderReadLock(() =>
                {
                    var pending = _owner.FindPendingAdded<TEntity>(item => Equals(pkProp.GetValue(item), key));
                    if (pending != null) return pending;

                    foreach (var item in GetEffectiveSnapshotForReads().GetTypedList<TEntity>())
                    {
                        if (Equals(pkProp.GetValue(item), key))
                        {
                            return item;
                        }
                    }

                    return null;
                });
            }

            public override EntityEntry<TEntity> Add(TEntity entity)
            {
                ArgumentNullException.ThrowIfNull(entity);
                _store.EnsureInitialized();
                _owner.StageOrApplyMutation(() =>
                {
                    var list = _store.WorkingState.GetTypedList<TEntity>();
                    if (!list.Any(existing => ReferenceEquals(existing, entity)))
                    {
                        list.Add(entity);
                    }
                }, entity);
                return null!;
            }

            public override ValueTask<EntityEntry<TEntity>> AddAsync(TEntity entity, CancellationToken cancellationToken = default)
            {
                Add(entity);
                return ValueTask.FromResult<EntityEntry<TEntity>>(null!);
            }

            public override void AddRange(params TEntity[] entities) => AddRange((IEnumerable<TEntity>)entities);

            public override void AddRange(IEnumerable<TEntity> entities)
            {
                ArgumentNullException.ThrowIfNull(entities);
                _store.EnsureInitialized();
                foreach (var entity in entities)
                {
                    if (entity != null)
                    {
                        Add(entity);
                    }
                }
            }

            public override Task AddRangeAsync(params TEntity[] entities)
            {
                AddRange(entities);
                return Task.CompletedTask;
            }

            public override Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
            {
                AddRange(entities);
                return Task.CompletedTask;
            }

            public override EntityEntry<TEntity> Attach(TEntity entity)
            {
                ArgumentNullException.ThrowIfNull(entity);
                _store.EnsureInitialized();
                _owner.StageOrApplyMutation(() =>
                {
                    var list = _store.WorkingState.GetTypedList<TEntity>();
                    if (!list.Any(existing => ReferenceEquals(existing, entity)))
                    {
                        ReplaceByKeyOrAddLocked(list, entity, addIfMissing: false);
                    }
                });
                return null!;
            }

            public override void AttachRange(params TEntity[] entities) => AttachRange((IEnumerable<TEntity>)entities);

            public override void AttachRange(IEnumerable<TEntity> entities)
            {
                foreach (var entity in entities)
                {
                    Attach(entity);
                }
            }

            public override EntityEntry<TEntity> Update(TEntity entity)
            {
                ArgumentNullException.ThrowIfNull(entity);
                _store.EnsureInitialized();
                _owner.StageOrApplyMutation(() =>
                {
                    var list = _store.WorkingState.GetTypedList<TEntity>();
                    if (!list.Any(existing => ReferenceEquals(existing, entity)))
                    {
                        ReplaceByKeyOrAddLocked(list, entity, addIfMissing: true);
                    }
                });
                return null!;
            }

            public override void UpdateRange(params TEntity[] entities) => UpdateRange((IEnumerable<TEntity>)entities);

            public override void UpdateRange(IEnumerable<TEntity> entities)
            {
                foreach (var entity in entities)
                {
                    Update(entity);
                }
            }

            public override EntityEntry<TEntity> Remove(TEntity entity)
            {
                ArgumentNullException.ThrowIfNull(entity);
                _store.EnsureInitialized();
                _owner.StageOrApplyMutation(() =>
                {
                    var list = _store.WorkingState.GetTypedList<TEntity>();
                    if (list.Remove(entity))
                    {
                        return;
                    }

                    if (PrimaryKeyProperty != null)
                    {
                        var key = PrimaryKeyProperty.GetValue(entity);
                        if (key != null)
                        {
                            list.RemoveAll(item => Equals(PrimaryKeyProperty.GetValue(item), key));
                        }
                    }
                });
                return null!;
            }

            public override void RemoveRange(params TEntity[] entities) => RemoveRange((IEnumerable<TEntity>)entities);

            public override void RemoveRange(IEnumerable<TEntity> entities)
            {
                foreach (var entity in entities.ToList())
                {
                    Remove(entity);
                }
            }

            private static void ReplaceByKeyOrAddLocked(List<TEntity> list, TEntity entity, bool addIfMissing)
            {
                if (PrimaryKeyProperty != null)
                {
                    var targetKey = PrimaryKeyProperty.GetValue(entity);
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (Equals(PrimaryKeyProperty.GetValue(list[i]), targetKey))
                        {
                            list[i] = entity;
                            return;
                        }
                    }
                }

                if (addIfMissing)
                {
                    list.Add(entity);
                }
            }
        }

        private sealed class JsonAsyncQueryProvider : IAsyncQueryProvider
        {
            private static readonly HashSet<string> IgnoredEfExtensionMethods = new(StringComparer.Ordinal)
            {
                "Include",
                "ThenInclude",
                "AsNoTracking",
                "AsNoTrackingWithIdentityResolution",
                "AsTracking",
                "AsSplitQuery",
                "AsSingleQuery",
                "TagWith",
                "TagWithCallSite",
                "IgnoreQueryFilters",
                "IgnoreAutoIncludes"
            };

            private readonly JsonIsoDbContext _owner;
            private readonly IJsonStore _store;
            private readonly IJsonConcurrencyManager _concurrency;
            private readonly IJsonTransactionManager _transactionManager;

            public JsonAsyncQueryProvider(
                JsonIsoDbContext owner,
                IJsonStore store,
                IJsonConcurrencyManager concurrency,
                IJsonTransactionManager transactionManager)
            {
                _owner = owner;
                _store = store;
                _concurrency = concurrency;
                _transactionManager = transactionManager;
            }

            public IQueryable CreateQuery(Expression expression)
            {
                var elementType = FindElementType(expression.Type) ?? typeof(object);
                var queryableType = typeof(JsonQueryable<>).MakeGenericType(elementType);
                return (IQueryable)Activator.CreateInstance(queryableType, this, expression)!;
            }

            public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
                => new JsonQueryable<TElement>(this, expression);

            public object? Execute(Expression expression)
                => Execute<object?>(expression);

            public TResult Execute<TResult>(Expression expression)
            {
                _store.EnsureInitialized();
                if (!_transactionManager.HasActiveTransaction)
                {
                    _store.ReloadExternalChangesIfNeededAsync().GetAwaiter().GetResult();
                }

                return EvaluateUnderReadLock<TResult>(expression);
            }

            public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
            {
                var resultType = typeof(TResult);
                if (resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(Task<>))
                {
                    var innerType = resultType.GetGenericArguments()[0];
                    var method = typeof(JsonAsyncQueryProvider)
                        .GetMethod(nameof(ExecuteTaskInternalAsync), BindingFlags.Instance | BindingFlags.NonPublic)!
                        .MakeGenericMethod(innerType);
                    return (TResult)method.Invoke(this, new object[] { expression, cancellationToken })!;
                }

                if (resultType == typeof(Task))
                {
                    return (TResult)(object)ExecuteNonGenericTaskAsync(expression, cancellationToken);
                }

                return Execute<TResult>(expression);
            }

            private async Task ExecuteNonGenericTaskAsync(Expression expression, CancellationToken cancellationToken)
            {
                await _store.EnsureInitializedAsync(cancellationToken);
                if (!_transactionManager.HasActiveTransaction)
                {
                    await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
                }

                EvaluateUnderReadLock<object?>(expression);
            }

            private async Task<TInner> ExecuteTaskInternalAsync<TInner>(Expression expression, CancellationToken cancellationToken)
            {
                await _store.EnsureInitializedAsync(cancellationToken);
                if (!_transactionManager.HasActiveTransaction)
                {
                    await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
                }

                return EvaluateUnderReadLock<TInner>(expression);
            }

            internal async Task<List<TElement>> MaterializeSequenceAsync<TElement>(
                Expression expression,
                CancellationToken cancellationToken)
            {
                await _store.EnsureInitializedAsync(cancellationToken);
                if (!_transactionManager.HasActiveTransaction)
                {
                    await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
                }

                return EvaluateUnderReadLock<IEnumerable<TElement>>(expression).ToList();
            }

            internal List<TElement> MaterializeSequence<TElement>(Expression expression)
            {
                _store.EnsureInitialized();
                if (!_transactionManager.HasActiveTransaction)
                {
                    _store.ReloadExternalChangesIfNeededAsync().GetAwaiter().GetResult();
                }

                return EvaluateUnderReadLock<IEnumerable<TElement>>(expression).ToList();
            }

            private TResult EvaluateUnderReadLock<TResult>(Expression expression)
            {
                return _concurrency.ExecuteUnderReadLock(() =>
                {
                    var snapshot = _owner.GetEffectiveSnapshotForReads();

                    var rewritten = new JsonExpressionRewriter(snapshot).Visit(expression);
                    var lambda = Expression.Lambda<Func<TResult>>(rewritten);
                    return lambda.Compile().Invoke();
                });
            }

            private static Type? FindElementType(Type seqType)
            {
                if (seqType.IsGenericType && seqType.GetGenericTypeDefinition() == typeof(IQueryable<>))
                {
                    return seqType.GetGenericArguments()[0];
                }

                foreach (var iface in seqType.GetInterfaces())
                {
                    if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IQueryable<>))
                    {
                        return iface.GetGenericArguments()[0];
                    }
                }

                return null;
            }

            private sealed class JsonExpressionRewriter : ExpressionVisitor
            {
                private readonly JsonIsoStateSnapshot _snapshot;

                public JsonExpressionRewriter(JsonIsoStateSnapshot snapshot)
                {
                    _snapshot = snapshot;
                }

                protected override Expression VisitConstant(ConstantExpression node)
                {
                    if (node.Value is IJsonDbSetMarker marker)
                    {
                        var queryable = marker.CreateSnapshotQueryable(_snapshot);
                        var targetType = typeof(IOrderedQueryable<>).MakeGenericType(marker.ElementType);
                        return Expression.Constant(queryable, targetType);
                    }

                    return base.VisitConstant(node);
                }

                protected override Expression VisitMethodCall(MethodCallExpression node)
                {
                    if (node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) &&
                        IgnoredEfExtensionMethods.Contains(node.Method.Name) &&
                        node.Arguments.Count >= 1)
                    {
                        return Visit(node.Arguments[0]);
                    }

                    return base.VisitMethodCall(node);
                }
            }
        }

        private sealed class JsonQueryable<T> : IOrderedQueryable<T>, IAsyncEnumerable<T>
        {
            private readonly JsonAsyncQueryProvider _provider;
            private readonly Expression _expression;

            public JsonQueryable(JsonAsyncQueryProvider provider, Expression expression)
            {
                _provider = provider;
                _expression = expression;
            }

            public Type ElementType => typeof(T);
            public Expression Expression => _expression;
            public IQueryProvider Provider => _provider;

            public IEnumerator<T> GetEnumerator()
                => _provider.MaterializeSequence<T>(_expression).GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
                => new JsonSnapshotAsyncEnumerator<T>(
                    ct => _provider.MaterializeSequenceAsync<T>(_expression, ct),
                    cancellationToken);
        }

        private sealed class JsonSnapshotAsyncEnumerator<T> : IAsyncEnumerator<T>
        {
            private readonly Func<CancellationToken, Task<List<T>>> _loader;
            private readonly CancellationToken _cancellationToken;
            private List<T>? _items;
            private int _index = -1;

            public JsonSnapshotAsyncEnumerator(
                Func<CancellationToken, Task<List<T>>> loader,
                CancellationToken cancellationToken)
            {
                _loader = loader;
                _cancellationToken = cancellationToken;
            }

            public T Current => _items != null && _index >= 0 && _index < _items.Count
                ? _items[_index]
                : default!;

            public async ValueTask<bool> MoveNextAsync()
            {
                _items ??= await _loader(_cancellationToken);
                _index++;
                return _index < _items.Count;
            }

            public ValueTask DisposeAsync()
            {
                _items = null;
                return ValueTask.CompletedTask;
            }
        }
    }
}

