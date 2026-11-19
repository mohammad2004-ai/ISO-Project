using System;
using System.Collections.Generic;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    /// <summary>
    /// Authoritative mapping between all 52 domain entities / schema tables and their JSON collection files.
    /// </summary>
    public static class JsonCollectionNames
    {
        public const string OrganizationalUnits = "organizational_units";
        public const string Users = "users";
        public const string UserRoleAssignments = "user_role_assignments";
        public const string QualityOfficerAppointments = "quality_officer_appointments";
        public const string HealthCenterRepAssignments = "health_center_rep_assignments";
        public const string IsoStandards = "iso_standards";
        public const string IsoClauses = "iso_clauses";
        public const string IsoRequirements = "iso_requirements";
        public const string CatalogRatifications = "catalog_ratifications";
        public const string AuditCycles = "audit_cycles";
        public const string Audits = "audits";
        public const string WorkflowTransitions = "workflow_transitions";
        public const string AuditScopeClassifications = "audit_scope_classifications";
        public const string AuditScopeExemptions = "audit_scope_exemptions";
        public const string AuditScopeSnapshots = "audit_scope_snapshots";
        public const string EvidenceDocuments = "evidence_documents";
        public const string EvidenceVersions = "evidence_versions";
        public const string EvidenceRequirementMappings = "evidence_requirement_mappings";
        public const string EvidenceSecurityScanEvents = "evidence_security_scan_events";
        public const string TrustedSecurityScannerIdentities = "trusted_security_scanner_identities";
        public const string AuditFindings = "audit_findings";
        public const string AuditFindingActionEvents = "audit_finding_action_events";
        public const string AuditFindingActionProjections = "audit_finding_action_projections";
        public const string QualityPolicies = "quality_policies";
        public const string QualityPolicyVersions = "quality_policy_versions";
        public const string QualityPolicyRequirementLinks = "quality_policy_requirement_links";
        public const string QualityPolicyAuditLinks = "quality_policy_audit_links";
        public const string OfficialAuditReports = "official_audit_reports";
        public const string OfficialAuditReportRecommendations = "official_audit_report_recommendations";
        public const string AiAnalysisRuns = "ai_analysis_runs";
        public const string AiAnalysisRunEvidenceVersions = "ai_analysis_run_evidence_versions";
        public const string AiFindingDrafts = "ai_finding_drafts";
        public const string AiAgentTraces = "ai_agent_traces";
        public const string AiDraftReviewDecisions = "ai_draft_review_decisions";
        public const string InstitutionalChecklists = "institutional_checklists";
        public const string InstitutionalAuditDomains = "institutional_audit_domains";
        public const string InstitutionalChecklistQuestions = "institutional_checklist_questions";
        public const string InstitutionalRequiredEvidenceItems = "institutional_required_evidence_items";
        public const string InstitutionalQuestionRequiredEvidences = "institutional_question_required_evidence";
        public const string AuditChecklistAssessments = "audit_checklist_assessments";
        public const string AuditChecklistEvidenceSlotObservations = "audit_checklist_evidence_slot_observations";
        public const string AuditChecklistEvidenceLinks = "audit_checklist_evidence_links";
        public const string AuditChecklistFindingLinks = "audit_checklist_finding_links";
        public const string InstitutionalHistoricalRecords = "institutional_historical_records";
        public const string AuditAuthorizationGates = "audit_authorization_gates";
        public const string AuditAuthorizationGateEvents = "audit_authorization_gate_events";
        public const string InstitutionalCycleConfig = "institutional_cycle_config";
        public const string UnitSubmissionRequests = "unit_submission_requests";
        public const string UnitSubmissionRevisions = "unit_submission_revisions";
        public const string UnitSubmissionAttachments = "unit_submission_attachments";
        public const string UnitSubmissionAttachmentScanEvents = "unit_submission_attachment_scan_events";
        public const string UnitSubmissionEvents = "unit_submission_events";

        public static readonly IReadOnlyList<(string CollectionName, Type EntityType)> All = new (string, Type)[]
        {
            (OrganizationalUnits, typeof(OrganizationalUnit)),
            (Users, typeof(User)),
            (UserRoleAssignments, typeof(UserRoleAssignment)),
            (QualityOfficerAppointments, typeof(QualityOfficerAppointment)),
            (HealthCenterRepAssignments, typeof(HealthCenterRepAssignment)),
            (IsoStandards, typeof(IsoStandard)),
            (IsoClauses, typeof(IsoClause)),
            (IsoRequirements, typeof(IsoRequirement)),
            (CatalogRatifications, typeof(CatalogRatification)),
            (AuditCycles, typeof(AuditCycle)),
            (Audits, typeof(Audit)),
            (WorkflowTransitions, typeof(WorkflowTransition)),
            (AuditScopeClassifications, typeof(AuditScopeClassification)),
            (AuditScopeExemptions, typeof(AuditScopeExemption)),
            (AuditScopeSnapshots, typeof(AuditScopeSnapshot)),
            (EvidenceDocuments, typeof(EvidenceDocument)),
            (EvidenceVersions, typeof(EvidenceVersion)),
            (EvidenceRequirementMappings, typeof(EvidenceRequirementMapping)),
            (EvidenceSecurityScanEvents, typeof(EvidenceSecurityScanEvent)),
            (TrustedSecurityScannerIdentities, typeof(TrustedSecurityScannerIdentity)),
            (AuditFindings, typeof(AuditFinding)),
            (AuditFindingActionEvents, typeof(AuditFindingActionEvent)),
            (AuditFindingActionProjections, typeof(AuditFindingActionProjection)),
            (QualityPolicies, typeof(QualityPolicy)),
            (QualityPolicyVersions, typeof(QualityPolicyVersion)),
            (QualityPolicyRequirementLinks, typeof(QualityPolicyRequirementLink)),
            (QualityPolicyAuditLinks, typeof(QualityPolicyAuditLink)),
            (OfficialAuditReports, typeof(OfficialAuditReport)),
            (OfficialAuditReportRecommendations, typeof(OfficialAuditReportRecommendation)),
            (AiAnalysisRuns, typeof(AiAnalysisRun)),
            (AiAnalysisRunEvidenceVersions, typeof(AiAnalysisRunEvidenceVersion)),
            (AiFindingDrafts, typeof(AiFindingDraft)),
            (AiAgentTraces, typeof(AiAgentTrace)),
            (AiDraftReviewDecisions, typeof(AiDraftReviewDecision)),
            (InstitutionalChecklists, typeof(InstitutionalChecklist)),
            (InstitutionalAuditDomains, typeof(InstitutionalAuditDomain)),
            (InstitutionalChecklistQuestions, typeof(InstitutionalChecklistQuestion)),
            (InstitutionalRequiredEvidenceItems, typeof(InstitutionalRequiredEvidenceItem)),
            (InstitutionalQuestionRequiredEvidences, typeof(InstitutionalQuestionRequiredEvidence)),
            (AuditChecklistAssessments, typeof(AuditChecklistAssessment)),
            (AuditChecklistEvidenceSlotObservations, typeof(AuditChecklistEvidenceSlotObservation)),
            (AuditChecklistEvidenceLinks, typeof(AuditChecklistEvidenceLink)),
            (AuditChecklistFindingLinks, typeof(AuditChecklistFindingLink)),
            (InstitutionalHistoricalRecords, typeof(InstitutionalHistoricalRecord)),
            (AuditAuthorizationGates, typeof(AuditAuthorizationGate)),
            (AuditAuthorizationGateEvents, typeof(AuditAuthorizationGateEvent)),
            (InstitutionalCycleConfig, typeof(InstitutionalCycleConfig)),
            (UnitSubmissionRequests, typeof(UnitSubmissionRequest)),
            (UnitSubmissionRevisions, typeof(UnitSubmissionRevision)),
            (UnitSubmissionAttachments, typeof(UnitSubmissionAttachment)),
            (UnitSubmissionAttachmentScanEvents, typeof(UnitSubmissionAttachmentScanEvent)),
            (UnitSubmissionEvents, typeof(UnitSubmissionEvent))
        };

        private static readonly Dictionary<Type, string> TypeToCollection = BuildTypeMap();

        private static Dictionary<Type, string> BuildTypeMap()
        {
            var map = new Dictionary<Type, string>();
            foreach (var (name, type) in All)
            {
                map[type] = name;
            }
            return map;
        }

        public static string GetCollectionName(Type entityType)
        {
            if (TypeToCollection.TryGetValue(entityType, out var name))
            {
                return name;
            }
            throw new InvalidOperationException($"Unknown entity type '{entityType.Name}' has no registered JSON collection.");
        }

        public static string GetCollectionFileName(string collectionName) => $"{collectionName}.json";
    }
}

