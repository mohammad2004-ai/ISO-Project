using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Data
{
    public class IsoDbContext : DbContext
    {
        public IsoDbContext(DbContextOptions<IsoDbContext> options) : base(options)
        {
        }

        public virtual bool IsRealRelationalDatabase => Database.IsRelational();
        public virtual bool IsJsonStorage => false;
        public virtual bool SupportsTransactions => IsRealRelationalDatabase;
        public virtual bool SupportsEntityTracking => true;
        public virtual bool HasActiveStorageTransaction => IsRealRelationalDatabase && Database.CurrentTransaction != null;

        public virtual async Task<IDbContextTransaction?> BeginStorageTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (IsRealRelationalDatabase)
            {
                return await Database.BeginTransactionAsync(cancellationToken);
            }

            return null;
        }

        public virtual DbSet<EvidenceSecurityScanEvent> EvidenceSecurityScanEvents => Set<EvidenceSecurityScanEvent>();
        public virtual DbSet<TrustedSecurityScannerIdentity> TrustedSecurityScannerIdentities => Set<TrustedSecurityScannerIdentity>();

        public virtual DbSet<OrganizationalUnit> OrganizationalUnits => Set<OrganizationalUnit>();
        public virtual DbSet<User> Users => Set<User>();
        public virtual DbSet<UserRoleAssignment> UserRoleAssignments => Set<UserRoleAssignment>();
        public virtual DbSet<QualityOfficerAppointment> QualityOfficerAppointments => Set<QualityOfficerAppointment>();
        public virtual DbSet<IsoStandard> IsoStandards => Set<IsoStandard>();
        public virtual DbSet<IsoClause> IsoClauses => Set<IsoClause>();
        public virtual DbSet<IsoRequirement> IsoRequirements => Set<IsoRequirement>();
        public virtual DbSet<AuditCycle> AuditCycles => Set<AuditCycle>();
        public virtual DbSet<Audit> Audits => Set<Audit>();
        public virtual DbSet<WorkflowTransition> WorkflowTransitions => Set<WorkflowTransition>();
        public virtual DbSet<EvidenceDocument> EvidenceDocuments => Set<EvidenceDocument>();
        public virtual DbSet<EvidenceVersion> EvidenceVersions => Set<EvidenceVersion>();
        public virtual DbSet<EvidenceRequirementMapping> EvidenceRequirementMappings => Set<EvidenceRequirementMapping>();
        public virtual DbSet<AuditFinding> AuditFindings => Set<AuditFinding>();
        public virtual DbSet<AuditScopeClassification> AuditScopeClassifications => Set<AuditScopeClassification>();
        public virtual DbSet<AuditScopeExemption> AuditScopeExemptions => Set<AuditScopeExemption>();
        public virtual DbSet<AuditScopeSnapshot> AuditScopeSnapshots => Set<AuditScopeSnapshot>();
        public virtual DbSet<CatalogRatification> CatalogRatifications => Set<CatalogRatification>();
        public virtual DbSet<AuditFindingActionEvent> AuditFindingActionEvents => Set<AuditFindingActionEvent>();
        public virtual DbSet<AuditFindingActionProjection> AuditFindingActionProjections => Set<AuditFindingActionProjection>();
        public virtual DbSet<QualityPolicy> QualityPolicies => Set<QualityPolicy>();
        public virtual DbSet<QualityPolicyVersion> QualityPolicyVersions => Set<QualityPolicyVersion>();
        public virtual DbSet<QualityPolicyRequirementLink> QualityPolicyRequirementLinks => Set<QualityPolicyRequirementLink>();
        public virtual DbSet<QualityPolicyAuditLink> QualityPolicyAuditLinks => Set<QualityPolicyAuditLink>();
        public virtual DbSet<OfficialAuditReport> OfficialAuditReports => Set<OfficialAuditReport>();
        public virtual DbSet<AiAnalysisRun> AiAnalysisRuns => Set<AiAnalysisRun>();
        public virtual DbSet<AiAnalysisRunEvidenceVersion> AiAnalysisRunEvidenceVersions => Set<AiAnalysisRunEvidenceVersion>();
        public virtual DbSet<AiFindingDraft> AiFindingDrafts => Set<AiFindingDraft>();
        public virtual DbSet<AiAgentTrace> AiAgentTraces => Set<AiAgentTrace>();
        public virtual DbSet<AiDraftReviewDecision> AiDraftReviewDecisions => Set<AiDraftReviewDecision>();

        // DEV-07: Official University Institutional Audit Checklist & Reporting Alignment
        public virtual DbSet<InstitutionalChecklist> InstitutionalChecklists => Set<InstitutionalChecklist>();
        public virtual DbSet<InstitutionalAuditDomain> InstitutionalAuditDomains => Set<InstitutionalAuditDomain>();
        public virtual DbSet<InstitutionalChecklistQuestion> InstitutionalChecklistQuestions => Set<InstitutionalChecklistQuestion>();
        public virtual DbSet<InstitutionalRequiredEvidenceItem> InstitutionalRequiredEvidenceItems => Set<InstitutionalRequiredEvidenceItem>();
        public virtual DbSet<InstitutionalQuestionRequiredEvidence> InstitutionalQuestionRequiredEvidences => Set<InstitutionalQuestionRequiredEvidence>();
        public virtual DbSet<AuditChecklistAssessment> AuditChecklistAssessments => Set<AuditChecklistAssessment>();
        public virtual DbSet<AuditChecklistEvidenceSlotObservation> AuditChecklistEvidenceSlotObservations => Set<AuditChecklistEvidenceSlotObservation>();
        public virtual DbSet<AuditChecklistEvidenceLink> AuditChecklistEvidenceLinks => Set<AuditChecklistEvidenceLink>();
        public virtual DbSet<AuditChecklistFindingLink> AuditChecklistFindingLinks => Set<AuditChecklistFindingLink>();
        public virtual DbSet<InstitutionalHistoricalRecord> InstitutionalHistoricalRecords => Set<InstitutionalHistoricalRecord>();
        public virtual DbSet<AuditAuthorizationGate> AuditAuthorizationGates => Set<AuditAuthorizationGate>();
        public virtual DbSet<AuditAuthorizationGateEvent> AuditAuthorizationGateEvents => Set<AuditAuthorizationGateEvent>();
        public virtual DbSet<InstitutionalCycleConfig> InstitutionalCycleConfigs => Set<InstitutionalCycleConfig>();
        public virtual DbSet<OfficialAuditReportRecommendation> OfficialAuditReportRecommendations => Set<OfficialAuditReportRecommendation>();

        // Phase 2B — Health Center Submission & Quality Manager Review Workflow
        public virtual DbSet<UnitSubmissionRequest> UnitSubmissionRequests => Set<UnitSubmissionRequest>();
        public virtual DbSet<UnitSubmissionRevision> UnitSubmissionRevisions => Set<UnitSubmissionRevision>();
        public virtual DbSet<UnitSubmissionAttachment> UnitSubmissionAttachments => Set<UnitSubmissionAttachment>();
        public virtual DbSet<UnitSubmissionAttachmentScanEvent> UnitSubmissionAttachmentScanEvents => Set<UnitSubmissionAttachmentScanEvent>();
        public virtual DbSet<UnitSubmissionEvent> UnitSubmissionEvents => Set<UnitSubmissionEvent>();

        // Phase 2B Addendum — Health Center Representative Lifecycle & Preserved History
        public virtual DbSet<HealthCenterRepAssignment> HealthCenterRepAssignments => Set<HealthCenterRepAssignment>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Date-only fields matching PostgreSQL DATE columns
            modelBuilder.Entity<Audit>()
                .Property(a => a.StartDate)
                .HasColumnType("date");

            modelBuilder.Entity<Audit>()
                .Property(a => a.EndDate)
                .HasColumnType("date");

            modelBuilder.Entity<AuditCycle>()
                .Property(c => c.StartDate)
                .HasColumnType("date");

            modelBuilder.Entity<AuditCycle>()
                .Property(c => c.EndDate)
                .HasColumnType("date");

            modelBuilder.Entity<AuditFinding>()
                .Property(f => f.ResponseDueDate)
                .HasColumnType("date");

            // User Role Scope Active Partial Unique Indexes (preserves historical revoked rows)
            modelBuilder.Entity<UserRoleAssignment>()
                .HasIndex(r => new { r.UserId, r.RoleName, r.OrganizationalUnitId })
                .HasDatabaseName("uq_user_role_assignments_active_unit")
                .HasFilter("revoked_at_utc IS NULL AND organizational_unit_id IS NOT NULL")
                .IsUnique();

            modelBuilder.Entity<UserRoleAssignment>()
                .HasIndex(r => new { r.UserId, r.RoleName })
                .HasDatabaseName("uq_user_role_assignments_active_global")
                .HasFilter("revoked_at_utc IS NULL AND organizational_unit_id IS NULL")
                .IsUnique();

            // ISO Clause Unique
            modelBuilder.Entity<IsoClause>()
                .HasIndex(c => new { c.IsoStandardId, c.ClauseNumber })
                .IsUnique();

            // Transition Idempotency Key Unique
            modelBuilder.Entity<WorkflowTransition>()
                .HasIndex(w => w.IdempotencyKey)
                .IsUnique();

            // Evidence Document Code Unique per Unit
            modelBuilder.Entity<EvidenceDocument>()
                .HasIndex(e => new { e.OrganizationalUnitId, e.DocumentCode })
                .IsUnique();

            // Evidence Version Unique
            modelBuilder.Entity<EvidenceVersion>()
                .HasIndex(v => new { v.EvidenceDocumentId, v.VersionNumber })
                .IsUnique();

            // Historical Audit Referential Integrity Protection (Restrict parent Audit deletion)
            modelBuilder.Entity<WorkflowTransition>()
                .HasOne(t => t.Audit)
                .WithMany(a => a.Transitions)
                .HasForeignKey(t => t.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditFinding>()
                .HasOne(f => f.Audit)
                .WithMany(a => a.Findings)
                .HasForeignKey(f => f.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EvidenceRequirementMapping>()
                .HasOne(m => m.Audit)
                .WithMany(a => a.RequirementMappings)
                .HasForeignKey(m => m.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditScopeClassification>()
                .HasOne(s => s.Audit)
                .WithMany(a => a.ScopeClassifications)
                .HasForeignKey(s => s.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditScopeExemption>()
                .HasOne(e => e.Audit)
                .WithMany(a => a.ScopeExemptions)
                .HasForeignKey(e => e.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EvidenceVersion>()
                .HasOne(v => v.Audit)
                .WithMany()
                .HasForeignKey(v => v.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            // Evidence Version Supersession Self-Referencing Relationship
            modelBuilder.Entity<EvidenceVersion>()
                .HasOne(v => v.SupersededByVersion)
                .WithMany()
                .HasForeignKey(v => v.SupersededByVersionId)
                .OnDelete(DeleteBehavior.Restrict);

            // EvidenceVersion safe defaults (never false success defaults)
            modelBuilder.Entity<EvidenceVersion>()
                .Property(v => v.TechnicalValidationStatus)
                .HasDefaultValue("PendingValidation");

            modelBuilder.Entity<EvidenceVersion>()
                .Property(v => v.FileSecurityScanStatus)
                .HasDefaultValue("PendingScan");

            modelBuilder.Entity<EvidenceVersion>()
                .Property(v => v.LifecycleStatus)
                .HasDefaultValue("Active");

            // Evidence Requirement Mapping Unique per Audit
            modelBuilder.Entity<EvidenceRequirementMapping>()
                .HasIndex(m => new { m.AuditId, m.IsoRequirementId, m.EvidenceVersionId })
                .IsUnique();

            modelBuilder.Entity<EvidenceRequirementMapping>()
                .Property(m => m.SufficiencyStatus)
                .HasDefaultValue("NotEvaluated");

            modelBuilder.Entity<EvidenceRequirementMapping>()
                .Property(m => m.MappingOperationalStatus)
                .HasDefaultValue("Active");

            modelBuilder.Entity<EvidenceRequirementMapping>()
                .Property(m => m.IsActive)
                .HasDefaultValue(true);

            // AuditScopeClassification Unique per Audit + Requirement
            modelBuilder.Entity<AuditScopeClassification>()
                .HasIndex(s => new { s.AuditId, s.IsoRequirementId })
                .IsUnique();

            modelBuilder.Entity<AuditScopeClassification>()
                .HasIndex(s => new { s.AuditId, s.RequirementCode })
                .IsUnique();

            modelBuilder.Entity<AuditScopeClassification>()
                .Property(s => s.ApplicabilityStatus)
                .HasDefaultValue("NotClassified");

            // AuditScopeExemption Unique per Audit
            modelBuilder.Entity<AuditScopeExemption>()
                .HasIndex(e => e.AuditId)
                .IsUnique();

            // CatalogRatification Unique per Standard
            modelBuilder.Entity<CatalogRatification>()
                .HasIndex(r => r.IsoStandardId)
                .IsUnique();

            modelBuilder.Entity<CatalogRatification>()
                .Property(r => r.RatificationStatus)
                .HasDefaultValue("PendingRatification");

            // CAP Event Store Constraints
            modelBuilder.Entity<AuditFindingActionEvent>()
                .HasIndex(e => new { e.FindingId, e.SequenceNumber })
                .IsUnique();

            modelBuilder.Entity<AuditFindingActionEvent>()
                .HasIndex(e => e.IdempotencyKey)
                .IsUnique();

            modelBuilder.Entity<AuditFindingActionEvent>()
                .HasOne(e => e.Finding)
                .WithMany(f => f.ActionEvents)
                .HasForeignKey(e => e.FindingId)
                .OnDelete(DeleteBehavior.Restrict);

            // CAP Projection Constraints
            modelBuilder.Entity<AuditFindingActionProjection>()
                .HasOne(p => p.Finding)
                .WithOne(f => f.ActionProjection)
                .HasForeignKey<AuditFindingActionProjection>(p => p.FindingId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditFindingActionProjection>()
                .Property(p => p.CurrentActionState)
                .HasDefaultValue("NotAssigned");

            // Scope Snapshots
            modelBuilder.Entity<AuditScopeSnapshot>()
                .HasIndex(s => s.AuditId)
                .IsUnique();

            modelBuilder.Entity<AuditScopeSnapshot>()
                .HasOne(s => s.Audit)
                .WithOne(a => a.ScopeSnapshot)
                .HasForeignKey<AuditScopeSnapshot>(s => s.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            // Quality Policies Registry
            modelBuilder.Entity<QualityPolicy>()
                .HasIndex(p => p.PolicyCode)
                .IsUnique();

            modelBuilder.Entity<QualityPolicy>()
                .Property(p => p.Status)
                .HasDefaultValue("Draft");

            modelBuilder.Entity<QualityPolicyVersion>()
                .HasIndex(v => new { v.QualityPolicyId, v.VersionNumber })
                .IsUnique();

            modelBuilder.Entity<QualityPolicyVersion>()
                .HasOne(v => v.QualityPolicy)
                .WithMany(p => p.Versions)
                .HasForeignKey(v => v.QualityPolicyId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<QualityPolicyVersion>()
                .HasOne(v => v.SupersededByVersion)
                .WithMany()
                .HasForeignKey(v => v.SupersededByVersionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<QualityPolicyRequirementLink>()
                .HasIndex(l => new { l.QualityPolicyId, l.IsoRequirementId })
                .IsUnique();

            modelBuilder.Entity<QualityPolicyRequirementLink>()
                .HasOne(l => l.QualityPolicy)
                .WithMany(p => p.RequirementLinks)
                .HasForeignKey(l => l.QualityPolicyId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<QualityPolicyAuditLink>()
                .HasIndex(l => new { l.QualityPolicyId, l.AuditId })
                .IsUnique();

            modelBuilder.Entity<QualityPolicyAuditLink>()
                .HasOne(l => l.QualityPolicy)
                .WithMany(p => p.AuditLinks)
                .HasForeignKey(l => l.QualityPolicyId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<QualityPolicyAuditLink>()
                .HasOne(l => l.Audit)
                .WithMany(a => a.PolicyLinks)
                .HasForeignKey(l => l.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            // Official Audit Reports
            modelBuilder.Entity<OfficialAuditReport>()
                .HasIndex(r => r.AuditId)
                .IsUnique();

            modelBuilder.Entity<OfficialAuditReport>()
                .HasIndex(r => r.ReportNumber)
                .IsUnique();

            modelBuilder.Entity<OfficialAuditReport>()
                .HasOne(r => r.Audit)
                .WithOne(a => a.OfficialReport)
                .HasForeignKey<OfficialAuditReport>(r => r.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            // AI Advisory Traceability (DEV-06)
            modelBuilder.Entity<AiAnalysisRun>()
                .HasIndex(r => new { r.AuditId, r.RunNumber })
                .IsUnique();

            modelBuilder.Entity<AiAnalysisRun>()
                .HasIndex(r => r.SessionId)
                .IsUnique();

            modelBuilder.Entity<AiAnalysisRun>()
                .HasOne(r => r.Audit)
                .WithMany(a => a.AiAnalysisRuns)
                .HasForeignKey(r => r.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiAnalysisRunEvidenceVersion>()
                .HasIndex(e => new { e.RunId, e.EvidenceVersionId })
                .IsUnique();

            modelBuilder.Entity<AiAnalysisRunEvidenceVersion>()
                .HasOne(e => e.Run)
                .WithMany(r => r.EvidenceVersions)
                .HasForeignKey(e => e.RunId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiAnalysisRunEvidenceVersion>()
                .HasOne(e => e.EvidenceVersion)
                .WithMany()
                .HasForeignKey(e => e.EvidenceVersionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiAnalysisRunEvidenceVersion>()
                .HasOne(e => e.EvidenceDocument)
                .WithMany()
                .HasForeignKey(e => e.EvidenceDocumentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiFindingDraft>()
                .HasIndex(d => new { d.RunId, d.CriterionCode })
                .IsUnique();

            modelBuilder.Entity<AiFindingDraft>()
                .HasOne(d => d.Run)
                .WithMany(r => r.Drafts)
                .HasForeignKey(d => d.RunId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiFindingDraft>()
                .HasOne(d => d.Audit)
                .WithMany()
                .HasForeignKey(d => d.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiFindingDraft>()
                .HasOne(d => d.PromotedFinding)
                .WithMany()
                .HasForeignKey(d => d.PromotedFindingId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiAgentTrace>()
                .HasIndex(t => new { t.RunId, t.SequenceNumber })
                .IsUnique();

            modelBuilder.Entity<AiAgentTrace>()
                .HasOne(t => t.Run)
                .WithMany(r => r.Traces)
                .HasForeignKey(t => t.RunId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiDraftReviewDecision>()
                .HasIndex(rd => new { rd.DraftId, rd.SequenceNumber })
                .IsUnique();

            modelBuilder.Entity<AiDraftReviewDecision>()
                .HasOne(rd => rd.Draft)
                .WithMany(d => d.ReviewDecisions)
                .HasForeignKey(rd => rd.DraftId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiDraftReviewDecision>()
                .HasOne(rd => rd.Run)
                .WithMany(r => r.ReviewDecisions)
                .HasForeignKey(rd => rd.RunId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AiDraftReviewDecision>()
                .HasOne(rd => rd.PromotedFinding)
                .WithMany()
                .HasForeignKey(rd => rd.PromotedFindingId)
                .OnDelete(DeleteBehavior.Restrict);

            // DEV-07: Official University Institutional Audit Checklist & Reporting Alignment
            modelBuilder.Entity<InstitutionalChecklist>()
                .HasIndex(c => new { c.ChecklistCode, c.Version })
                .IsUnique();

            modelBuilder.Entity<InstitutionalAuditDomain>()
                .HasIndex(d => new { d.ChecklistId, d.DomainCode })
                .IsUnique();

            modelBuilder.Entity<InstitutionalAuditDomain>()
                .HasIndex(d => new { d.ChecklistId, d.SequenceOrder })
                .IsUnique();

            modelBuilder.Entity<InstitutionalAuditDomain>()
                .HasOne(d => d.Checklist)
                .WithMany(c => c.Domains)
                .HasForeignKey(d => d.ChecklistId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InstitutionalChecklistQuestion>()
                .HasIndex(q => new { q.DomainId, q.QuestionCode })
                .IsUnique();

            modelBuilder.Entity<InstitutionalChecklistQuestion>()
                .HasIndex(q => new { q.DomainId, q.SequenceInDomain })
                .IsUnique();

            modelBuilder.Entity<InstitutionalChecklistQuestion>()
                .HasOne(q => q.Domain)
                .WithMany(d => d.Questions)
                .HasForeignKey(q => q.DomainId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InstitutionalRequiredEvidenceItem>()
                .HasIndex(e => new { e.DomainId, e.EvidenceCode })
                .IsUnique();

            modelBuilder.Entity<InstitutionalRequiredEvidenceItem>()
                .HasIndex(e => new { e.DomainId, e.SequenceInDomain })
                .IsUnique();

            modelBuilder.Entity<InstitutionalRequiredEvidenceItem>()
                .HasOne(e => e.Domain)
                .WithMany(d => d.RequiredEvidenceItems)
                .HasForeignKey(e => e.DomainId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InstitutionalQuestionRequiredEvidence>()
                .HasIndex(l => new { l.QuestionId, l.RequiredEvidenceItemId })
                .IsUnique();

            modelBuilder.Entity<InstitutionalQuestionRequiredEvidence>()
                .HasOne(l => l.Question)
                .WithMany(q => q.RequiredEvidenceLinks)
                .HasForeignKey(l => l.QuestionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InstitutionalQuestionRequiredEvidence>()
                .HasOne(l => l.RequiredEvidenceItem)
                .WithMany(e => e.QuestionLinks)
                .HasForeignKey(l => l.RequiredEvidenceItemId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistAssessment>()
                .HasIndex(a => new { a.AuditId, a.QuestionId })
                .IsUnique();

            modelBuilder.Entity<AuditChecklistAssessment>()
                .HasOne(a => a.Audit)
                .WithMany()
                .HasForeignKey(a => a.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistAssessment>()
                .HasOne(a => a.Checklist)
                .WithMany()
                .HasForeignKey(a => a.ChecklistId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistAssessment>()
                .HasOne(a => a.Question)
                .WithMany()
                .HasForeignKey(a => a.QuestionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistAssessment>()
                .HasOne(a => a.AssessedByUser)
                .WithMany()
                .HasForeignKey(a => a.AssessedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistEvidenceSlotObservation>()
                .HasIndex(o => new { o.AuditId, o.RequiredEvidenceItemId })
                .IsUnique();

            modelBuilder.Entity<AuditChecklistEvidenceSlotObservation>()
                .HasOne(o => o.Audit)
                .WithMany()
                .HasForeignKey(o => o.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistEvidenceSlotObservation>()
                .HasOne(o => o.RequiredEvidenceItem)
                .WithMany()
                .HasForeignKey(o => o.RequiredEvidenceItemId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistEvidenceLink>()
                .HasIndex(l => new { l.AuditId, l.RequiredEvidenceItemId, l.EvidenceVersionId })
                .HasFilter("\"is_active\" = TRUE")
                .IsUnique();

            modelBuilder.Entity<AuditChecklistEvidenceLink>()
                .HasOne(l => l.Audit)
                .WithMany()
                .HasForeignKey(l => l.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistEvidenceLink>()
                .HasOne(l => l.RequiredEvidenceItem)
                .WithMany()
                .HasForeignKey(l => l.RequiredEvidenceItemId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistEvidenceLink>()
                .HasOne(l => l.EvidenceDocument)
                .WithMany()
                .HasForeignKey(l => l.EvidenceDocumentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistEvidenceLink>()
                .HasOne(l => l.EvidenceVersion)
                .WithMany()
                .HasForeignKey(l => l.EvidenceVersionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistFindingLink>()
                .HasIndex(l => new { l.AuditId, l.QuestionId, l.AuditFindingId })
                .IsUnique();

            modelBuilder.Entity<AuditChecklistFindingLink>()
                .HasOne(l => l.Audit)
                .WithMany()
                .HasForeignKey(l => l.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistFindingLink>()
                .HasOne(l => l.Question)
                .WithMany()
                .HasForeignKey(l => l.QuestionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditChecklistFindingLink>()
                .HasOne(l => l.AuditFinding)
                .WithMany()
                .HasForeignKey(l => l.AuditFindingId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditFinding>()
                .HasOne(f => f.ChecklistQuestion)
                .WithMany()
                .HasForeignKey(f => f.ChecklistQuestionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InstitutionalHistoricalRecord>()
                .HasIndex(h => h.RecordCode)
                .IsUnique();

            modelBuilder.Entity<AuditAuthorizationGate>()
                .HasIndex(g => g.AuditId)
                .IsUnique();

            modelBuilder.Entity<AuditAuthorizationGate>()
                .Property(g => g.IssueDate)
                .HasColumnType("date");

            modelBuilder.Entity<AuditAuthorizationGate>()
                .HasOne(g => g.Audit)
                .WithMany()
                .HasForeignKey(g => g.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditAuthorizationGate>()
                .HasOne(g => g.AuthorizedByUser)
                .WithMany()
                .HasForeignKey(g => g.AuthorizedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditAuthorizationGate>()
                .HasOne(g => g.AttestedByUser)
                .WithMany()
                .HasForeignKey(g => g.AttestedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditAuthorizationGateEvent>()
                .Property(e => e.IssueDate)
                .HasColumnType("date");

            modelBuilder.Entity<AuditAuthorizationGateEvent>()
                .HasIndex(e => new { e.AuditId, e.RevisionNumber })
                .IsUnique();

            modelBuilder.Entity<AuditAuthorizationGateEvent>()
                .HasOne(e => e.AuditAuthorizationGate)
                .WithMany()
                .HasForeignKey(e => e.AuditAuthorizationGateId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditAuthorizationGateEvent>()
                .HasOne(e => e.Audit)
                .WithMany()
                .HasForeignKey(e => e.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AuditAuthorizationGateEvent>()
                .HasOne(e => e.ActorUser)
                .WithMany()
                .HasForeignKey(e => e.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OfficialAuditReportRecommendation>()
                .HasOne(r => r.Audit)
                .WithMany()
                .HasForeignKey(r => r.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OfficialAuditReportRecommendation>()
                .HasOne(r => r.ChecklistQuestion)
                .WithMany()
                .HasForeignKey(r => r.ChecklistQuestionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OfficialAuditReport>()
                .HasOne(r => r.Checklist)
                .WithMany()
                .HasForeignKey(r => r.ChecklistId)
                .OnDelete(DeleteBehavior.Restrict);

            // Phase 2B — Health Center Submission & Quality Manager Review Workflow
            modelBuilder.Entity<UnitSubmissionRequest>()
                .HasIndex(r => r.IdempotencyKey)
                .IsUnique()
                .HasFilter("idempotency_key IS NOT NULL");

            modelBuilder.Entity<UnitSubmissionRequest>()
                .Property(r => r.DueDate)
                .HasColumnType("date");

            modelBuilder.Entity<UnitSubmissionRequest>()
                .HasOne(r => r.Audit)
                .WithMany()
                .HasForeignKey(r => r.AuditId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRequest>()
                .HasOne(r => r.OrganizationalUnit)
                .WithMany()
                .HasForeignKey(r => r.OrganizationalUnitId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRequest>()
                .HasOne(r => r.CreatedByUser)
                .WithMany()
                .HasForeignKey(r => r.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRequest>()
                .HasOne(r => r.AcceptedByUser)
                .WithMany()
                .HasForeignKey(r => r.AcceptedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRequest>()
                .HasOne(r => r.LatestRevision)
                .WithMany()
                .HasForeignKey(r => r.LatestRevisionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasIndex(rev => new { rev.SubmissionRequestId, rev.RevisionNumber })
                .IsUnique();

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasIndex(rev => new { rev.SubmissionRequestId, rev.SubmitIdempotencyKey })
                .IsUnique()
                .HasFilter("submit_idempotency_key IS NOT NULL");

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasOne(rev => rev.SubmissionRequest)
                .WithMany(req => req.Revisions)
                .HasForeignKey(rev => rev.SubmissionRequestId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasOne(rev => rev.ParentRevision)
                .WithMany()
                .HasForeignKey(rev => rev.ParentRevisionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasOne(rev => rev.CreatedByUser)
                .WithMany()
                .HasForeignKey(rev => rev.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasOne(rev => rev.SubmittedByUser)
                .WithMany()
                .HasForeignKey(rev => rev.SubmittedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasOne(rev => rev.ReviewStartedByUser)
                .WithMany()
                .HasForeignKey(rev => rev.ReviewStartedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionRevision>()
                .HasOne(rev => rev.ReviewedByUser)
                .WithMany()
                .HasForeignKey(rev => rev.ReviewedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachment>()
                .HasOne(a => a.SubmissionRequest)
                .WithMany(req => req.Attachments)
                .HasForeignKey(a => a.SubmissionRequestId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachment>()
                .HasOne(a => a.SubmissionRevision)
                .WithMany(rev => rev.Attachments)
                .HasForeignKey(a => a.SubmissionRevisionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachment>()
                .HasOne(a => a.UploadedByUser)
                .WithMany()
                .HasForeignKey(a => a.UploadedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachment>()
                .HasOne(a => a.RemovedByUser)
                .WithMany()
                .HasForeignKey(a => a.RemovedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachment>()
                .HasOne(a => a.PromotedEvidenceDocument)
                .WithMany()
                .HasForeignKey(a => a.PromotedEvidenceDocumentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachment>()
                .HasOne(a => a.PromotedEvidenceVersion)
                .WithMany()
                .HasForeignKey(a => a.PromotedEvidenceVersionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachment>()
                .HasOne(a => a.PromotedByUser)
                .WithMany()
                .HasForeignKey(a => a.PromotedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionAttachmentScanEvent>()
                .HasIndex(e => e.ScanReportCorrelationId)
                .IsUnique();

            modelBuilder.Entity<UnitSubmissionAttachmentScanEvent>()
                .HasOne(e => e.Attachment)
                .WithMany(a => a.ScanEvents)
                .HasForeignKey(e => e.AttachmentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionEvent>()
                .HasIndex(e => new { e.SubmissionRequestId, e.EventType, e.IdempotencyKey })
                .IsUnique()
                .HasFilter("idempotency_key IS NOT NULL");

            modelBuilder.Entity<UnitSubmissionEvent>()
                .HasOne(e => e.SubmissionRequest)
                .WithMany(req => req.Events)
                .HasForeignKey(e => e.SubmissionRequestId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionEvent>()
                .HasOne(e => e.SubmissionRevision)
                .WithMany()
                .HasForeignKey(e => e.SubmissionRevisionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionEvent>()
                .HasOne(e => e.Attachment)
                .WithMany()
                .HasForeignKey(e => e.AttachmentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UnitSubmissionEvent>()
                .HasOne(e => e.ActorUser)
                .WithMany()
                .HasForeignKey(e => e.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // Phase 2B Addendum — Health Center Representative Assignments
            modelBuilder.Entity<UserRoleAssignment>()
                .HasIndex(r => r.RoleName)
                .HasDatabaseName("uq_user_role_assignments_single_active_hc_rep")
                .HasFilter("role_name = 'ROLE_HEALTH_CENTER_REP' AND revoked_at_utc IS NULL")
                .IsUnique();

            modelBuilder.Entity<HealthCenterRepAssignment>()
                .HasIndex(a => a.UnitCode)
                .HasDatabaseName("uq_hc_rep_assignments_single_active")
                .HasFilter("assignment_status = 'Active' AND effective_to_utc IS NULL")
                .IsUnique();

            modelBuilder.Entity<HealthCenterRepAssignment>()
                .HasOne(a => a.OrganizationalUnit)
                .WithMany()
                .HasForeignKey(a => a.OrganizationalUnitId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<HealthCenterRepAssignment>()
                .HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<HealthCenterRepAssignment>()
                .HasOne(a => a.PreviousRepUser)
                .WithMany()
                .HasForeignKey(a => a.PreviousRepUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<HealthCenterRepAssignment>()
                .HasOne(a => a.AssignedByUser)
                .WithMany()
                .HasForeignKey(a => a.AssignedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<HealthCenterRepAssignment>()
                .HasOne(a => a.RevokedByUser)
                .WithMany()
                .HasForeignKey(a => a.RevokedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<HealthCenterRepAssignment>()
                .HasOne(a => a.UserRoleAssignment)
                .WithMany()
                .HasForeignKey(a => a.UserRoleAssignmentId)
                .OnDelete(DeleteBehavior.Restrict);

            // V14.1 Scanner & Security Provenance
            modelBuilder.Entity<EvidenceSecurityScanEvent>()
                .HasIndex(e => new { e.ScannerIdentity, e.ScanReportCorrelationId })
                .IsUnique();

            modelBuilder.Entity<EvidenceSecurityScanEvent>()
                .HasOne(e => e.EvidenceVersion)
                .WithMany()
                .HasForeignKey(e => e.EvidenceVersionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TrustedSecurityScannerIdentity>()
                .HasIndex(t => t.ScannerIdentity)
                .IsUnique();
        }
    }
}
