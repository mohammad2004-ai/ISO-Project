using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    /// <summary>
    /// Complete in-memory typed snapshot of all 52 ZU-ISO-System domain collections.
    /// </summary>
    public sealed class JsonIsoStateSnapshot
    {
        public List<OrganizationalUnit> OrganizationalUnits { get; set; } = new();
        public List<User> Users { get; set; } = new();
        public List<UserRoleAssignment> UserRoleAssignments { get; set; } = new();
        public List<QualityOfficerAppointment> QualityOfficerAppointments { get; set; } = new();
        public List<HealthCenterRepAssignment> HealthCenterRepAssignments { get; set; } = new();
        public List<IsoStandard> IsoStandards { get; set; } = new();
        public List<IsoClause> IsoClauses { get; set; } = new();
        public List<IsoRequirement> IsoRequirements { get; set; } = new();
        public List<CatalogRatification> CatalogRatifications { get; set; } = new();
        public List<AuditCycle> AuditCycles { get; set; } = new();
        public List<Audit> Audits { get; set; } = new();
        public List<WorkflowTransition> WorkflowTransitions { get; set; } = new();
        public List<AuditScopeClassification> AuditScopeClassifications { get; set; } = new();
        public List<AuditScopeExemption> AuditScopeExemptions { get; set; } = new();
        public List<AuditScopeSnapshot> AuditScopeSnapshots { get; set; } = new();
        public List<EvidenceDocument> EvidenceDocuments { get; set; } = new();
        public List<EvidenceVersion> EvidenceVersions { get; set; } = new();
        public List<EvidenceRequirementMapping> EvidenceRequirementMappings { get; set; } = new();
        public List<EvidenceSecurityScanEvent> EvidenceSecurityScanEvents { get; set; } = new();
        public List<TrustedSecurityScannerIdentity> TrustedSecurityScannerIdentities { get; set; } = new();
        public List<AuditFinding> AuditFindings { get; set; } = new();
        public List<AuditFindingActionEvent> AuditFindingActionEvents { get; set; } = new();
        public List<AuditFindingActionProjection> AuditFindingActionProjections { get; set; } = new();
        public List<QualityPolicy> QualityPolicies { get; set; } = new();
        public List<QualityPolicyVersion> QualityPolicyVersions { get; set; } = new();
        public List<QualityPolicyRequirementLink> QualityPolicyRequirementLinks { get; set; } = new();
        public List<QualityPolicyAuditLink> QualityPolicyAuditLinks { get; set; } = new();
        public List<OfficialAuditReport> OfficialAuditReports { get; set; } = new();
        public List<OfficialAuditReportRecommendation> OfficialAuditReportRecommendations { get; set; } = new();
        public List<AiAnalysisRun> AiAnalysisRuns { get; set; } = new();
        public List<AiAnalysisRunEvidenceVersion> AiAnalysisRunEvidenceVersions { get; set; } = new();
        public List<AiFindingDraft> AiFindingDrafts { get; set; } = new();
        public List<AiAgentTrace> AiAgentTraces { get; set; } = new();
        public List<AiDraftReviewDecision> AiDraftReviewDecisions { get; set; } = new();
        public List<InstitutionalChecklist> InstitutionalChecklists { get; set; } = new();
        public List<InstitutionalAuditDomain> InstitutionalAuditDomains { get; set; } = new();
        public List<InstitutionalChecklistQuestion> InstitutionalChecklistQuestions { get; set; } = new();
        public List<InstitutionalRequiredEvidenceItem> InstitutionalRequiredEvidenceItems { get; set; } = new();
        public List<InstitutionalQuestionRequiredEvidence> InstitutionalQuestionRequiredEvidences { get; set; } = new();
        public List<AuditChecklistAssessment> AuditChecklistAssessments { get; set; } = new();
        public List<AuditChecklistEvidenceSlotObservation> AuditChecklistEvidenceSlotObservations { get; set; } = new();
        public List<AuditChecklistEvidenceLink> AuditChecklistEvidenceLinks { get; set; } = new();
        public List<AuditChecklistFindingLink> AuditChecklistFindingLinks { get; set; } = new();
        public List<InstitutionalHistoricalRecord> InstitutionalHistoricalRecords { get; set; } = new();
        public List<AuditAuthorizationGate> AuditAuthorizationGates { get; set; } = new();
        public List<AuditAuthorizationGateEvent> AuditAuthorizationGateEvents { get; set; } = new();
        public List<InstitutionalCycleConfig> InstitutionalCycleConfigs { get; set; } = new();
        public List<UnitSubmissionRequest> UnitSubmissionRequests { get; set; } = new();
        public List<UnitSubmissionRevision> UnitSubmissionRevisions { get; set; } = new();
        public List<UnitSubmissionAttachment> UnitSubmissionAttachments { get; set; } = new();
        public List<UnitSubmissionAttachmentScanEvent> UnitSubmissionAttachmentScanEvents { get; set; } = new();
        public List<UnitSubmissionEvent> UnitSubmissionEvents { get; set; } = new();

        public IList GetCollection(string collectionName)
        {
            return collectionName switch
            {
                JsonCollectionNames.OrganizationalUnits => OrganizationalUnits,
                JsonCollectionNames.Users => Users,
                JsonCollectionNames.UserRoleAssignments => UserRoleAssignments,
                JsonCollectionNames.QualityOfficerAppointments => QualityOfficerAppointments,
                JsonCollectionNames.HealthCenterRepAssignments => HealthCenterRepAssignments,
                JsonCollectionNames.IsoStandards => IsoStandards,
                JsonCollectionNames.IsoClauses => IsoClauses,
                JsonCollectionNames.IsoRequirements => IsoRequirements,
                JsonCollectionNames.CatalogRatifications => CatalogRatifications,
                JsonCollectionNames.AuditCycles => AuditCycles,
                JsonCollectionNames.Audits => Audits,
                JsonCollectionNames.WorkflowTransitions => WorkflowTransitions,
                JsonCollectionNames.AuditScopeClassifications => AuditScopeClassifications,
                JsonCollectionNames.AuditScopeExemptions => AuditScopeExemptions,
                JsonCollectionNames.AuditScopeSnapshots => AuditScopeSnapshots,
                JsonCollectionNames.EvidenceDocuments => EvidenceDocuments,
                JsonCollectionNames.EvidenceVersions => EvidenceVersions,
                JsonCollectionNames.EvidenceRequirementMappings => EvidenceRequirementMappings,
                JsonCollectionNames.EvidenceSecurityScanEvents => EvidenceSecurityScanEvents,
                JsonCollectionNames.TrustedSecurityScannerIdentities => TrustedSecurityScannerIdentities,
                JsonCollectionNames.AuditFindings => AuditFindings,
                JsonCollectionNames.AuditFindingActionEvents => AuditFindingActionEvents,
                JsonCollectionNames.AuditFindingActionProjections => AuditFindingActionProjections,
                JsonCollectionNames.QualityPolicies => QualityPolicies,
                JsonCollectionNames.QualityPolicyVersions => QualityPolicyVersions,
                JsonCollectionNames.QualityPolicyRequirementLinks => QualityPolicyRequirementLinks,
                JsonCollectionNames.QualityPolicyAuditLinks => QualityPolicyAuditLinks,
                JsonCollectionNames.OfficialAuditReports => OfficialAuditReports,
                JsonCollectionNames.OfficialAuditReportRecommendations => OfficialAuditReportRecommendations,
                JsonCollectionNames.AiAnalysisRuns => AiAnalysisRuns,
                JsonCollectionNames.AiAnalysisRunEvidenceVersions => AiAnalysisRunEvidenceVersions,
                JsonCollectionNames.AiFindingDrafts => AiFindingDrafts,
                JsonCollectionNames.AiAgentTraces => AiAgentTraces,
                JsonCollectionNames.AiDraftReviewDecisions => AiDraftReviewDecisions,
                JsonCollectionNames.InstitutionalChecklists => InstitutionalChecklists,
                JsonCollectionNames.InstitutionalAuditDomains => InstitutionalAuditDomains,
                JsonCollectionNames.InstitutionalChecklistQuestions => InstitutionalChecklistQuestions,
                JsonCollectionNames.InstitutionalRequiredEvidenceItems => InstitutionalRequiredEvidenceItems,
                JsonCollectionNames.InstitutionalQuestionRequiredEvidences => InstitutionalQuestionRequiredEvidences,
                JsonCollectionNames.AuditChecklistAssessments => AuditChecklistAssessments,
                JsonCollectionNames.AuditChecklistEvidenceSlotObservations => AuditChecklistEvidenceSlotObservations,
                JsonCollectionNames.AuditChecklistEvidenceLinks => AuditChecklistEvidenceLinks,
                JsonCollectionNames.AuditChecklistFindingLinks => AuditChecklistFindingLinks,
                JsonCollectionNames.InstitutionalHistoricalRecords => InstitutionalHistoricalRecords,
                JsonCollectionNames.AuditAuthorizationGates => AuditAuthorizationGates,
                JsonCollectionNames.AuditAuthorizationGateEvents => AuditAuthorizationGateEvents,
                JsonCollectionNames.InstitutionalCycleConfig => InstitutionalCycleConfigs,
                JsonCollectionNames.UnitSubmissionRequests => UnitSubmissionRequests,
                JsonCollectionNames.UnitSubmissionRevisions => UnitSubmissionRevisions,
                JsonCollectionNames.UnitSubmissionAttachments => UnitSubmissionAttachments,
                JsonCollectionNames.UnitSubmissionAttachmentScanEvents => UnitSubmissionAttachmentScanEvents,
                JsonCollectionNames.UnitSubmissionEvents => UnitSubmissionEvents,
                _ => throw new ArgumentOutOfRangeException(nameof(collectionName), $"Unknown JSON collection '{collectionName}'.")
            };
        }

        public List<T> GetTypedList<T>() where T : class
        {
            var name = JsonCollectionNames.GetCollectionName(typeof(T));
            return (List<T>)GetCollection(name);
        }

        public byte[] SerializeCollectionEnvelope(string collectionName, string schemaVersion)
        {
            return collectionName switch
            {
                JsonCollectionNames.OrganizationalUnits => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, OrganizationalUnits, schemaVersion),
                JsonCollectionNames.Users => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, Users, schemaVersion),
                JsonCollectionNames.UserRoleAssignments => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, UserRoleAssignments, schemaVersion),
                JsonCollectionNames.QualityOfficerAppointments => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, QualityOfficerAppointments, schemaVersion),
                JsonCollectionNames.HealthCenterRepAssignments => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, HealthCenterRepAssignments, schemaVersion),
                JsonCollectionNames.IsoStandards => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, IsoStandards, schemaVersion),
                JsonCollectionNames.IsoClauses => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, IsoClauses, schemaVersion),
                JsonCollectionNames.IsoRequirements => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, IsoRequirements, schemaVersion),
                JsonCollectionNames.CatalogRatifications => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, CatalogRatifications, schemaVersion),
                JsonCollectionNames.AuditCycles => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditCycles, schemaVersion),
                JsonCollectionNames.Audits => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, Audits, schemaVersion),
                JsonCollectionNames.WorkflowTransitions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, WorkflowTransitions, schemaVersion),
                JsonCollectionNames.AuditScopeClassifications => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditScopeClassifications, schemaVersion),
                JsonCollectionNames.AuditScopeExemptions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditScopeExemptions, schemaVersion),
                JsonCollectionNames.AuditScopeSnapshots => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditScopeSnapshots, schemaVersion),
                JsonCollectionNames.EvidenceDocuments => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, EvidenceDocuments, schemaVersion),
                JsonCollectionNames.EvidenceVersions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, EvidenceVersions, schemaVersion),
                JsonCollectionNames.EvidenceRequirementMappings => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, EvidenceRequirementMappings, schemaVersion),
                JsonCollectionNames.EvidenceSecurityScanEvents => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, EvidenceSecurityScanEvents, schemaVersion),
                JsonCollectionNames.TrustedSecurityScannerIdentities => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, TrustedSecurityScannerIdentities, schemaVersion),
                JsonCollectionNames.AuditFindings => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditFindings, schemaVersion),
                JsonCollectionNames.AuditFindingActionEvents => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditFindingActionEvents, schemaVersion),
                JsonCollectionNames.AuditFindingActionProjections => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditFindingActionProjections, schemaVersion),
                JsonCollectionNames.QualityPolicies => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, QualityPolicies, schemaVersion),
                JsonCollectionNames.QualityPolicyVersions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, QualityPolicyVersions, schemaVersion),
                JsonCollectionNames.QualityPolicyRequirementLinks => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, QualityPolicyRequirementLinks, schemaVersion),
                JsonCollectionNames.QualityPolicyAuditLinks => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, QualityPolicyAuditLinks, schemaVersion),
                JsonCollectionNames.OfficialAuditReports => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, OfficialAuditReports, schemaVersion),
                JsonCollectionNames.OfficialAuditReportRecommendations => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, OfficialAuditReportRecommendations, schemaVersion),
                JsonCollectionNames.AiAnalysisRuns => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AiAnalysisRuns, schemaVersion),
                JsonCollectionNames.AiAnalysisRunEvidenceVersions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AiAnalysisRunEvidenceVersions, schemaVersion),
                JsonCollectionNames.AiFindingDrafts => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AiFindingDrafts, schemaVersion),
                JsonCollectionNames.AiAgentTraces => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AiAgentTraces, schemaVersion),
                JsonCollectionNames.AiDraftReviewDecisions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AiDraftReviewDecisions, schemaVersion),
                JsonCollectionNames.InstitutionalChecklists => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, InstitutionalChecklists, schemaVersion),
                JsonCollectionNames.InstitutionalAuditDomains => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, InstitutionalAuditDomains, schemaVersion),
                JsonCollectionNames.InstitutionalChecklistQuestions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, InstitutionalChecklistQuestions, schemaVersion),
                JsonCollectionNames.InstitutionalRequiredEvidenceItems => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, InstitutionalRequiredEvidenceItems, schemaVersion),
                JsonCollectionNames.InstitutionalQuestionRequiredEvidences => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, InstitutionalQuestionRequiredEvidences, schemaVersion),
                JsonCollectionNames.AuditChecklistAssessments => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditChecklistAssessments, schemaVersion),
                JsonCollectionNames.AuditChecklistEvidenceSlotObservations => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditChecklistEvidenceSlotObservations, schemaVersion),
                JsonCollectionNames.AuditChecklistEvidenceLinks => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditChecklistEvidenceLinks, schemaVersion),
                JsonCollectionNames.AuditChecklistFindingLinks => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditChecklistFindingLinks, schemaVersion),
                JsonCollectionNames.InstitutionalHistoricalRecords => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, InstitutionalHistoricalRecords, schemaVersion),
                JsonCollectionNames.AuditAuthorizationGates => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditAuthorizationGates, schemaVersion),
                JsonCollectionNames.AuditAuthorizationGateEvents => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, AuditAuthorizationGateEvents, schemaVersion),
                JsonCollectionNames.InstitutionalCycleConfig => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, InstitutionalCycleConfigs, schemaVersion),
                JsonCollectionNames.UnitSubmissionRequests => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, UnitSubmissionRequests, schemaVersion),
                JsonCollectionNames.UnitSubmissionRevisions => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, UnitSubmissionRevisions, schemaVersion),
                JsonCollectionNames.UnitSubmissionAttachments => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, UnitSubmissionAttachments, schemaVersion),
                JsonCollectionNames.UnitSubmissionAttachmentScanEvents => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, UnitSubmissionAttachmentScanEvents, schemaVersion),
                JsonCollectionNames.UnitSubmissionEvents => JsonEntitySerializer.SerializeEnvelopeBytes(collectionName, UnitSubmissionEvents, schemaVersion),
                _ => throw new ArgumentOutOfRangeException(nameof(collectionName))
            };
        }

        public (int RecordCount, string RecordsSha256) LoadCollectionEnvelopeFromJson(
            string collectionName,
            string rawJson,
            string filePath,
            string expectedSchemaVersion)
        {
            switch (collectionName)
            {
                case JsonCollectionNames.OrganizationalUnits: return Assign(OrganizationalUnits, JsonEntitySerializer.ParseAndValidateEnvelope<OrganizationalUnit>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.Users: return Assign(Users, JsonEntitySerializer.ParseAndValidateEnvelope<User>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.UserRoleAssignments: return Assign(UserRoleAssignments, JsonEntitySerializer.ParseAndValidateEnvelope<UserRoleAssignment>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.QualityOfficerAppointments: return Assign(QualityOfficerAppointments, JsonEntitySerializer.ParseAndValidateEnvelope<QualityOfficerAppointment>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.HealthCenterRepAssignments: return Assign(HealthCenterRepAssignments, JsonEntitySerializer.ParseAndValidateEnvelope<HealthCenterRepAssignment>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.IsoStandards: return Assign(IsoStandards, JsonEntitySerializer.ParseAndValidateEnvelope<IsoStandard>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.IsoClauses: return Assign(IsoClauses, JsonEntitySerializer.ParseAndValidateEnvelope<IsoClause>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.IsoRequirements: return Assign(IsoRequirements, JsonEntitySerializer.ParseAndValidateEnvelope<IsoRequirement>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.CatalogRatifications: return Assign(CatalogRatifications, JsonEntitySerializer.ParseAndValidateEnvelope<CatalogRatification>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditCycles: return Assign(AuditCycles, JsonEntitySerializer.ParseAndValidateEnvelope<AuditCycle>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.Audits: return Assign(Audits, JsonEntitySerializer.ParseAndValidateEnvelope<Audit>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.WorkflowTransitions: return Assign(WorkflowTransitions, JsonEntitySerializer.ParseAndValidateEnvelope<WorkflowTransition>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditScopeClassifications: return Assign(AuditScopeClassifications, JsonEntitySerializer.ParseAndValidateEnvelope<AuditScopeClassification>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditScopeExemptions: return Assign(AuditScopeExemptions, JsonEntitySerializer.ParseAndValidateEnvelope<AuditScopeExemption>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditScopeSnapshots: return Assign(AuditScopeSnapshots, JsonEntitySerializer.ParseAndValidateEnvelope<AuditScopeSnapshot>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.EvidenceDocuments: return Assign(EvidenceDocuments, JsonEntitySerializer.ParseAndValidateEnvelope<EvidenceDocument>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.EvidenceVersions: return Assign(EvidenceVersions, JsonEntitySerializer.ParseAndValidateEnvelope<EvidenceVersion>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.EvidenceRequirementMappings: return Assign(EvidenceRequirementMappings, JsonEntitySerializer.ParseAndValidateEnvelope<EvidenceRequirementMapping>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.EvidenceSecurityScanEvents: return Assign(EvidenceSecurityScanEvents, JsonEntitySerializer.ParseAndValidateEnvelope<EvidenceSecurityScanEvent>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.TrustedSecurityScannerIdentities: return Assign(TrustedSecurityScannerIdentities, JsonEntitySerializer.ParseAndValidateEnvelope<TrustedSecurityScannerIdentity>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditFindings: return Assign(AuditFindings, JsonEntitySerializer.ParseAndValidateEnvelope<AuditFinding>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditFindingActionEvents: return Assign(AuditFindingActionEvents, JsonEntitySerializer.ParseAndValidateEnvelope<AuditFindingActionEvent>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditFindingActionProjections: return Assign(AuditFindingActionProjections, JsonEntitySerializer.ParseAndValidateEnvelope<AuditFindingActionProjection>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.QualityPolicies: return Assign(QualityPolicies, JsonEntitySerializer.ParseAndValidateEnvelope<QualityPolicy>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.QualityPolicyVersions: return Assign(QualityPolicyVersions, JsonEntitySerializer.ParseAndValidateEnvelope<QualityPolicyVersion>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.QualityPolicyRequirementLinks: return Assign(QualityPolicyRequirementLinks, JsonEntitySerializer.ParseAndValidateEnvelope<QualityPolicyRequirementLink>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.QualityPolicyAuditLinks: return Assign(QualityPolicyAuditLinks, JsonEntitySerializer.ParseAndValidateEnvelope<QualityPolicyAuditLink>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.OfficialAuditReports: return Assign(OfficialAuditReports, JsonEntitySerializer.ParseAndValidateEnvelope<OfficialAuditReport>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.OfficialAuditReportRecommendations: return Assign(OfficialAuditReportRecommendations, JsonEntitySerializer.ParseAndValidateEnvelope<OfficialAuditReportRecommendation>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AiAnalysisRuns: return Assign(AiAnalysisRuns, JsonEntitySerializer.ParseAndValidateEnvelope<AiAnalysisRun>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AiAnalysisRunEvidenceVersions: return Assign(AiAnalysisRunEvidenceVersions, JsonEntitySerializer.ParseAndValidateEnvelope<AiAnalysisRunEvidenceVersion>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AiFindingDrafts: return Assign(AiFindingDrafts, JsonEntitySerializer.ParseAndValidateEnvelope<AiFindingDraft>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AiAgentTraces: return Assign(AiAgentTraces, JsonEntitySerializer.ParseAndValidateEnvelope<AiAgentTrace>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AiDraftReviewDecisions: return Assign(AiDraftReviewDecisions, JsonEntitySerializer.ParseAndValidateEnvelope<AiDraftReviewDecision>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.InstitutionalChecklists: return Assign(InstitutionalChecklists, JsonEntitySerializer.ParseAndValidateEnvelope<InstitutionalChecklist>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.InstitutionalAuditDomains: return Assign(InstitutionalAuditDomains, JsonEntitySerializer.ParseAndValidateEnvelope<InstitutionalAuditDomain>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.InstitutionalChecklistQuestions: return Assign(InstitutionalChecklistQuestions, JsonEntitySerializer.ParseAndValidateEnvelope<InstitutionalChecklistQuestion>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.InstitutionalRequiredEvidenceItems: return Assign(InstitutionalRequiredEvidenceItems, JsonEntitySerializer.ParseAndValidateEnvelope<InstitutionalRequiredEvidenceItem>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.InstitutionalQuestionRequiredEvidences: return Assign(InstitutionalQuestionRequiredEvidences, JsonEntitySerializer.ParseAndValidateEnvelope<InstitutionalQuestionRequiredEvidence>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditChecklistAssessments: return Assign(AuditChecklistAssessments, JsonEntitySerializer.ParseAndValidateEnvelope<AuditChecklistAssessment>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditChecklistEvidenceSlotObservations: return Assign(AuditChecklistEvidenceSlotObservations, JsonEntitySerializer.ParseAndValidateEnvelope<AuditChecklistEvidenceSlotObservation>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditChecklistEvidenceLinks: return Assign(AuditChecklistEvidenceLinks, JsonEntitySerializer.ParseAndValidateEnvelope<AuditChecklistEvidenceLink>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditChecklistFindingLinks: return Assign(AuditChecklistFindingLinks, JsonEntitySerializer.ParseAndValidateEnvelope<AuditChecklistFindingLink>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.InstitutionalHistoricalRecords: return Assign(InstitutionalHistoricalRecords, JsonEntitySerializer.ParseAndValidateEnvelope<InstitutionalHistoricalRecord>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditAuthorizationGates: return Assign(AuditAuthorizationGates, JsonEntitySerializer.ParseAndValidateEnvelope<AuditAuthorizationGate>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.AuditAuthorizationGateEvents: return Assign(AuditAuthorizationGateEvents, JsonEntitySerializer.ParseAndValidateEnvelope<AuditAuthorizationGateEvent>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.InstitutionalCycleConfig: return Assign(InstitutionalCycleConfigs, JsonEntitySerializer.ParseAndValidateEnvelope<InstitutionalCycleConfig>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.UnitSubmissionRequests: return Assign(UnitSubmissionRequests, JsonEntitySerializer.ParseAndValidateEnvelope<UnitSubmissionRequest>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.UnitSubmissionRevisions: return Assign(UnitSubmissionRevisions, JsonEntitySerializer.ParseAndValidateEnvelope<UnitSubmissionRevision>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.UnitSubmissionAttachments: return Assign(UnitSubmissionAttachments, JsonEntitySerializer.ParseAndValidateEnvelope<UnitSubmissionAttachment>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.UnitSubmissionAttachmentScanEvents: return Assign(UnitSubmissionAttachmentScanEvents, JsonEntitySerializer.ParseAndValidateEnvelope<UnitSubmissionAttachmentScanEvent>(rawJson, filePath, expectedSchemaVersion, collectionName));
                case JsonCollectionNames.UnitSubmissionEvents: return Assign(UnitSubmissionEvents, JsonEntitySerializer.ParseAndValidateEnvelope<UnitSubmissionEvent>(rawJson, filePath, expectedSchemaVersion, collectionName));
                default: throw new ArgumentOutOfRangeException(nameof(collectionName));
            }
        }

        private static (int, string) Assign<T>(List<T> target, (List<T> Records, string SchemaVersion, string Sha256) parsed)
        {
            target.Clear();
            target.AddRange(parsed.Records);
            return (parsed.Records.Count, parsed.Sha256);
        }

        private static Dictionary<TKey, TEntity> SafeToMap<TEntity, TKey>(IEnumerable<TEntity> items, Func<TEntity, TKey> keySelector)
            where TKey : notnull
        {
            var dict = new Dictionary<TKey, TEntity>();
            foreach (var item in items)
            {
                dict.TryAdd(keySelector(item), item);
            }
            return dict;
        }

        public void FixupNavigations()
        {
            var unitsById = SafeToMap(OrganizationalUnits, x => x.Id);
            var usersById = SafeToMap(Users, x => x.Id);
            var standardsById = SafeToMap(IsoStandards, x => x.Id);
            var clausesById = SafeToMap(IsoClauses, x => x.Id);
            var reqsById = SafeToMap(IsoRequirements, x => x.Id);
            var cyclesById = SafeToMap(AuditCycles, x => x.Id);
            var auditsById = SafeToMap(Audits, x => x.Id);
            var docsById = SafeToMap(EvidenceDocuments, x => x.Id);
            var versById = SafeToMap(EvidenceVersions, x => x.Id);
            var findingsById = SafeToMap(AuditFindings, x => x.Id);
            var policiesById = SafeToMap(QualityPolicies, x => x.Id);
            var policyVersById = SafeToMap(QualityPolicyVersions, x => x.Id);
            var aiRunsById = SafeToMap(AiAnalysisRuns, x => x.Id);
            var aiDraftsById = SafeToMap(AiFindingDrafts, x => x.Id);
            var checklistsById = SafeToMap(InstitutionalChecklists, x => x.Id);
            var instDomainsById = SafeToMap(InstitutionalAuditDomains, x => x.Id);
            var instQuestionsById = SafeToMap(InstitutionalChecklistQuestions, x => x.Id);
            var instEvItemsById = SafeToMap(InstitutionalRequiredEvidenceItems, x => x.Id);

            foreach (var u in OrganizationalUnits)
            {
                u.Audits = Audits.Where(a => a.OrganizationalUnitId == u.Id).ToList();
                u.SubUnits = OrganizationalUnits.Where(s => s.ParentUnitId == u.Id).ToList();
                u.ParentUnit = u.ParentUnitId.HasValue && unitsById.TryGetValue(u.ParentUnitId.Value, out var pu) ? pu : null;
                u.HeadUser = u.HeadUserId.HasValue && usersById.TryGetValue(u.HeadUserId.Value, out var hu) ? hu : null;
            }

            foreach (var user in Users)
            {
                user.RoleAssignments = UserRoleAssignments.Where(r => r.UserId == user.Id).ToList();
            }

            foreach (var ur in UserRoleAssignments)
            {
                if (usersById.TryGetValue(ur.UserId, out var u)) ur.User = u;
                ur.OrganizationalUnit = ur.OrganizationalUnitId.HasValue && unitsById.TryGetValue(ur.OrganizationalUnitId.Value, out var ou) ? ou : null;
            }

            foreach (var qoa in QualityOfficerAppointments)
            {
                if (unitsById.TryGetValue(qoa.OrganizationalUnitId, out var ou)) qoa.OrganizationalUnit = ou;
                if (usersById.TryGetValue(qoa.NewOfficerUserId, out var nu)) qoa.NewOfficerUser = nu;
                qoa.PreviousOfficerUser = qoa.PreviousOfficerUserId.HasValue && usersById.TryGetValue(qoa.PreviousOfficerUserId.Value, out var pu) ? pu : null;
                if (usersById.TryGetValue(qoa.AppointedByUserId, out var au)) qoa.AppointedByUser = au;
            }

            foreach (var std in IsoStandards)
            {
                std.Clauses = IsoClauses.Where(c => c.IsoStandardId == std.Id).ToList();
            }

            foreach (var c in IsoClauses)
            {
                if (standardsById.TryGetValue(c.IsoStandardId, out var s)) c.IsoStandard = s;
                c.Requirements = IsoRequirements.Where(r => r.IsoClauseId == c.Id).ToList();
            }

            foreach (var r in IsoRequirements)
            {
                if (clausesById.TryGetValue(r.IsoClauseId, out var c)) r.IsoClause = c;
            }

            foreach (var a in Audits)
            {
                if (unitsById.TryGetValue(a.OrganizationalUnitId, out var ou)) a.OrganizationalUnit = ou;
                if (standardsById.TryGetValue(a.IsoStandardId, out var std)) a.IsoStandard = std;
                a.InstitutionalChecklist = a.InstitutionalChecklistId.HasValue && checklistsById.TryGetValue(a.InstitutionalChecklistId.Value, out var ic) ? ic : null;
                a.AuditCycle = a.AuditCycleId.HasValue && cyclesById.TryGetValue(a.AuditCycleId.Value, out var ac) ? ac : null;
                a.LeadAuditorUser = a.LeadAuditorUserId.HasValue && usersById.TryGetValue(a.LeadAuditorUserId.Value, out var la) ? la : null;
                a.ClosedByUser = a.ClosedByUserId.HasValue && usersById.TryGetValue(a.ClosedByUserId.Value, out var cb) ? cb : null;

                a.Transitions = WorkflowTransitions.Where(t => t.AuditId == a.Id).ToList();
                a.Findings = AuditFindings.Where(f => f.AuditId == a.Id).ToList();
                a.RequirementMappings = EvidenceRequirementMappings.Where(m => m.AuditId == a.Id).ToList();
                a.ScopeClassifications = AuditScopeClassifications.Where(s => s.AuditId == a.Id).ToList();
                a.ScopeExemptions = AuditScopeExemptions.Where(e => e.AuditId == a.Id).ToList();
                a.ScopeSnapshot = AuditScopeSnapshots.FirstOrDefault(s => s.AuditId == a.Id);
                a.OfficialReport = OfficialAuditReports.FirstOrDefault(r => r.AuditId == a.Id);
                a.PolicyLinks = QualityPolicyAuditLinks.Where(l => l.AuditId == a.Id).ToList();
                a.AiAnalysisRuns = AiAnalysisRuns.Where(r => r.AuditId == a.Id).ToList();
            }

            foreach (var t in WorkflowTransitions)
            {
                if (auditsById.TryGetValue(t.AuditId, out var a)) t.Audit = a;
                if (usersById.TryGetValue(t.TriggeredByUserId, out var u)) t.TriggeredByUser = u;
            }

            foreach (var doc in EvidenceDocuments)
            {
                if (unitsById.TryGetValue(doc.OrganizationalUnitId, out var ou)) doc.OrganizationalUnit = ou;
                doc.Versions = EvidenceVersions.Where(v => v.EvidenceDocumentId == doc.Id).ToList();
            }

            foreach (var v in EvidenceVersions)
            {
                if (docsById.TryGetValue(v.EvidenceDocumentId, out var d)) v.EvidenceDocument = d;
                if (usersById.TryGetValue(v.UploadedByUserId, out var u)) v.UploadedByUser = u;
                v.Audit = v.AuditId.HasValue && auditsById.TryGetValue(v.AuditId.Value, out var a) ? a : null;
                v.SupersededByVersion = v.SupersededByVersionId.HasValue && versById.TryGetValue(v.SupersededByVersionId.Value, out var sv) ? sv : null;
            }

            foreach (var se in EvidenceSecurityScanEvents)
            {
                if (versById.TryGetValue(se.EvidenceVersionId, out var ev)) se.EvidenceVersion = ev;
            }

            foreach (var m in EvidenceRequirementMappings)
            {
                if (auditsById.TryGetValue(m.AuditId, out var a)) m.Audit = a;
                if (reqsById.TryGetValue(m.IsoRequirementId, out var r)) m.IsoRequirement = r;
                if (versById.TryGetValue(m.EvidenceVersionId, out var v)) m.EvidenceVersion = v;
                m.ReviewedByUser = m.ReviewedByUserId.HasValue && usersById.TryGetValue(m.ReviewedByUserId.Value, out var ru) ? ru : null;
            }

            foreach (var f in AuditFindings)
            {
                if (auditsById.TryGetValue(f.AuditId, out var a)) f.Audit = a;
                f.IsoRequirement = f.IsoRequirementId.HasValue && reqsById.TryGetValue(f.IsoRequirementId.Value, out var r) ? r : null;
                f.ChecklistQuestion = f.ChecklistQuestionId.HasValue && instQuestionsById.TryGetValue(f.ChecklistQuestionId.Value, out var cq) ? cq : null;
                if (usersById.TryGetValue(f.LoggedByUserId, out var u)) f.LoggedByUser = u;
                f.ActionEvents = AuditFindingActionEvents.Where(e => e.FindingId == f.Id).ToList();
                f.ActionProjection = AuditFindingActionProjections.FirstOrDefault(p => p.FindingId == f.Id);
            }

            foreach (var e in AuditFindingActionEvents)
            {
                if (findingsById.TryGetValue(e.FindingId, out var f)) e.Finding = f;
                if (auditsById.TryGetValue(e.AuditId, out var a)) e.Audit = a;
                if (usersById.TryGetValue(e.ActorUserId, out var u)) e.ActorUser = u;
            }

            foreach (var p in AuditFindingActionProjections)
            {
                if (findingsById.TryGetValue(p.FindingId, out var f)) p.Finding = f;
                if (auditsById.TryGetValue(p.AuditId, out var a)) p.Audit = a;
                p.AssignedToUser = p.AssignedToUserId.HasValue && usersById.TryGetValue(p.AssignedToUserId.Value, out var u) ? u : null;
            }

            foreach (var s in AuditScopeClassifications)
            {
                if (auditsById.TryGetValue(s.AuditId, out var a)) s.Audit = a;
                if (reqsById.TryGetValue(s.IsoRequirementId, out var r)) s.IsoRequirement = r;
                if (usersById.TryGetValue(s.ClassifiedByUserId, out var u)) s.ClassifiedByUser = u;
            }

            foreach (var ex in AuditScopeExemptions)
            {
                if (auditsById.TryGetValue(ex.AuditId, out var a)) ex.Audit = a;
                if (usersById.TryGetValue(ex.AuthorizedByUserId, out var u)) ex.AuthorizedByUser = u;
            }

            foreach (var snap in AuditScopeSnapshots)
            {
                if (auditsById.TryGetValue(snap.AuditId, out var a)) snap.Audit = a;
                if (standardsById.TryGetValue(snap.IsoStandardId, out var st)) snap.IsoStandard = st;
                if (usersById.TryGetValue(snap.RatifiedByUserId, out var u)) snap.RatifiedByUser = u;
            }

            foreach (var cr in CatalogRatifications)
            {
                if (standardsById.TryGetValue(cr.IsoStandardId, out var st)) cr.IsoStandard = st;
                if (usersById.TryGetValue(cr.RatifiedByUserId, out var u)) cr.RatifiedByUser = u;
            }

            foreach (var p in QualityPolicies)
            {
                if (unitsById.TryGetValue(p.OrganizationalUnitId, out var ou)) p.OrganizationalUnit = ou;
                if (usersById.TryGetValue(p.CreatedByUserId, out var cu)) p.CreatedByUser = cu;
                p.UpdatedByUser = p.UpdatedByUserId.HasValue && usersById.TryGetValue(p.UpdatedByUserId.Value, out var uu) ? uu : null;
                p.ArchivedByUser = p.ArchivedByUserId.HasValue && usersById.TryGetValue(p.ArchivedByUserId.Value, out var aru) ? aru : null;
                p.Versions = QualityPolicyVersions.Where(v => v.QualityPolicyId == p.Id).ToList();
                p.RequirementLinks = QualityPolicyRequirementLinks.Where(l => l.QualityPolicyId == p.Id).ToList();
                p.AuditLinks = QualityPolicyAuditLinks.Where(l => l.QualityPolicyId == p.Id).ToList();
            }

            foreach (var pv in QualityPolicyVersions)
            {
                if (policiesById.TryGetValue(pv.QualityPolicyId, out var p)) pv.QualityPolicy = p;
                if (usersById.TryGetValue(pv.CreatedByUserId, out var cu)) pv.CreatedByUser = cu;
                pv.SupersededByVersion = pv.SupersededByVersionId.HasValue && policyVersById.TryGetValue(pv.SupersededByVersionId.Value, out var spv) ? spv : null;
            }

            foreach (var prl in QualityPolicyRequirementLinks)
            {
                if (policiesById.TryGetValue(prl.QualityPolicyId, out var p)) prl.QualityPolicy = p;
                if (reqsById.TryGetValue(prl.IsoRequirementId, out var r)) prl.IsoRequirement = r;
                if (usersById.TryGetValue(prl.LinkedByUserId, out var lu)) prl.LinkedByUser = lu;
            }

            foreach (var pal in QualityPolicyAuditLinks)
            {
                if (policiesById.TryGetValue(pal.QualityPolicyId, out var p)) pal.QualityPolicy = p;
                pal.QualityPolicyVersion = pal.QualityPolicyVersionId.HasValue && policyVersById.TryGetValue(pal.QualityPolicyVersionId.Value, out var pv) ? pv : null;
                if (auditsById.TryGetValue(pal.AuditId, out var a)) pal.Audit = a;
                if (usersById.TryGetValue(pal.LinkedByUserId, out var lu)) pal.LinkedByUser = lu;
            }

            foreach (var rpt in OfficialAuditReports)
            {
                if (auditsById.TryGetValue(rpt.AuditId, out var a)) rpt.Audit = a;
                rpt.FinalizedByUser = rpt.FinalizedByUserId.HasValue && usersById.TryGetValue(rpt.FinalizedByUserId.Value, out var fu) ? fu : null;
                rpt.Checklist = rpt.ChecklistId.HasValue && checklistsById.TryGetValue(rpt.ChecklistId.Value, out var chk) ? chk : null;
            }

            foreach (var run in AiAnalysisRuns)
            {
                if (auditsById.TryGetValue(run.AuditId, out var a)) run.Audit = a;
                if (usersById.TryGetValue(run.RequestedByUserId, out var ru)) run.RequestedByUser = ru;
                run.EvidenceVersions = AiAnalysisRunEvidenceVersions.Where(e => e.RunId == run.Id).ToList();
                run.Drafts = AiFindingDrafts.Where(d => d.RunId == run.Id).ToList();
                run.Traces = AiAgentTraces.Where(t => t.RunId == run.Id).OrderBy(t => t.SequenceNumber).ToList();
                run.ReviewDecisions = AiDraftReviewDecisions.Where(rd => rd.RunId == run.Id).OrderBy(rd => rd.SequenceNumber).ToList();
            }

            foreach (var evVer in AiAnalysisRunEvidenceVersions)
            {
                if (aiRunsById.TryGetValue(evVer.RunId, out var run)) evVer.Run = run;
                if (versById.TryGetValue(evVer.EvidenceVersionId, out var v)) evVer.EvidenceVersion = v;
                if (docsById.TryGetValue(evVer.EvidenceDocumentId, out var doc)) evVer.EvidenceDocument = doc;
            }

            foreach (var draft in AiFindingDrafts)
            {
                if (aiRunsById.TryGetValue(draft.RunId, out var run)) draft.Run = run;
                if (auditsById.TryGetValue(draft.AuditId, out var a)) draft.Audit = a;
                draft.IsoRequirement = draft.IsoRequirementId.HasValue && reqsById.TryGetValue(draft.IsoRequirementId.Value, out var rq) ? rq : null;
                draft.QmDecidedByUser = draft.QmDecidedByUserId.HasValue && usersById.TryGetValue(draft.QmDecidedByUserId.Value, out var qu) ? qu : null;
                draft.PromotedFinding = draft.PromotedFindingId.HasValue && findingsById.TryGetValue(draft.PromotedFindingId.Value, out var pf) ? pf : null;
                draft.ReviewDecisions = AiDraftReviewDecisions.Where(rd => rd.DraftId == draft.Id).OrderBy(rd => rd.SequenceNumber).ToList();
            }

            foreach (var trace in AiAgentTraces)
            {
                if (aiRunsById.TryGetValue(trace.RunId, out var run)) trace.Run = run;
                if (auditsById.TryGetValue(trace.AuditId, out var a)) trace.Audit = a;
            }

            foreach (var dec in AiDraftReviewDecisions)
            {
                if (aiDraftsById.TryGetValue(dec.DraftId, out var d)) dec.Draft = d;
                if (aiRunsById.TryGetValue(dec.RunId, out var run)) dec.Run = run;
                if (auditsById.TryGetValue(dec.AuditId, out var a)) dec.Audit = a;
                if (usersById.TryGetValue(dec.DecidedByUserId, out var u)) dec.DecidedByUser = u;
                dec.PromotedFinding = dec.PromotedFindingId.HasValue && findingsById.TryGetValue(dec.PromotedFindingId.Value, out var pf) ? pf : null;
            }

            foreach (var chk in InstitutionalChecklists)
            {
                chk.Domains = InstitutionalAuditDomains.Where(d => d.ChecklistId == chk.Id).OrderBy(d => d.SequenceOrder).ToList();
            }

            foreach (var d in InstitutionalAuditDomains)
            {
                if (checklistsById.TryGetValue(d.ChecklistId, out var chk)) d.Checklist = chk;
                d.Questions = InstitutionalChecklistQuestions.Where(q => q.DomainId == d.Id).OrderBy(q => q.SequenceInDomain).ToList();
                d.RequiredEvidenceItems = InstitutionalRequiredEvidenceItems.Where(e => e.DomainId == d.Id).OrderBy(e => e.SequenceInDomain).ToList();
            }

            foreach (var q in InstitutionalChecklistQuestions)
            {
                if (instDomainsById.TryGetValue(q.DomainId, out var d)) q.Domain = d;
                q.RequiredEvidenceLinks = InstitutionalQuestionRequiredEvidences.Where(l => l.QuestionId == q.Id).OrderBy(l => l.DisplayOrder).ToList();
            }

            foreach (var e in InstitutionalRequiredEvidenceItems)
            {
                if (instDomainsById.TryGetValue(e.DomainId, out var d)) e.Domain = d;
                e.QuestionLinks = InstitutionalQuestionRequiredEvidences.Where(l => l.RequiredEvidenceItemId == e.Id).ToList();
            }

            foreach (var l in InstitutionalQuestionRequiredEvidences)
            {
                if (instQuestionsById.TryGetValue(l.QuestionId, out var q)) l.Question = q;
                if (instEvItemsById.TryGetValue(l.RequiredEvidenceItemId, out var ei)) l.RequiredEvidenceItem = ei;
            }

            foreach (var a in AuditChecklistAssessments)
            {
                if (auditsById.TryGetValue(a.AuditId, out var au)) a.Audit = au;
                if (checklistsById.TryGetValue(a.ChecklistId, out var chk)) a.Checklist = chk;
                if (instQuestionsById.TryGetValue(a.QuestionId, out var q)) a.Question = q;
                a.AssessedByUser = a.AssessedByUserId.HasValue && usersById.TryGetValue(a.AssessedByUserId.Value, out var u) ? u : null;
            }

            foreach (var obs in AuditChecklistEvidenceSlotObservations)
            {
                if (auditsById.TryGetValue(obs.AuditId, out var au)) obs.Audit = au;
                if (instEvItemsById.TryGetValue(obs.RequiredEvidenceItemId, out var ei)) obs.RequiredEvidenceItem = ei;
                obs.UpdatedByUser = obs.UpdatedByUserId.HasValue && usersById.TryGetValue(obs.UpdatedByUserId.Value, out var u) ? u : null;
            }

            foreach (var link in AuditChecklistEvidenceLinks)
            {
                if (auditsById.TryGetValue(link.AuditId, out var au)) link.Audit = au;
                if (instEvItemsById.TryGetValue(link.RequiredEvidenceItemId, out var ei)) link.RequiredEvidenceItem = ei;
                if (docsById.TryGetValue(link.EvidenceDocumentId, out var doc)) link.EvidenceDocument = doc;
                if (versById.TryGetValue(link.EvidenceVersionId, out var ver)) link.EvidenceVersion = ver;
                if (usersById.TryGetValue(link.LinkedByUserId, out var u)) link.LinkedByUser = u;
            }

            foreach (var fl in AuditChecklistFindingLinks)
            {
                if (auditsById.TryGetValue(fl.AuditId, out var au)) fl.Audit = au;
                if (instQuestionsById.TryGetValue(fl.QuestionId, out var q)) fl.Question = q;
                if (findingsById.TryGetValue(fl.AuditFindingId, out var af)) fl.AuditFinding = af;
                if (usersById.TryGetValue(fl.LinkedByUserId, out var u)) fl.LinkedByUser = u;
            }

            var gatesById = SafeToMap(AuditAuthorizationGates, x => x.Id);
            foreach (var gate in AuditAuthorizationGates)
            {
                if (auditsById.TryGetValue(gate.AuditId, out var au)) gate.Audit = au;
                gate.AuthorizedByUser = gate.AuthorizedByUserId.HasValue && usersById.TryGetValue(gate.AuthorizedByUserId.Value, out var u) ? u : null;
                gate.AttestedByUser = gate.AttestedByUserId.HasValue && usersById.TryGetValue(gate.AttestedByUserId.Value, out var atu) ? atu : null;
            }

            foreach (var ev in AuditAuthorizationGateEvents)
            {
                if (gatesById.TryGetValue(ev.AuditAuthorizationGateId, out var gt)) ev.AuditAuthorizationGate = gt;
                if (auditsById.TryGetValue(ev.AuditId, out var au)) ev.Audit = au;
                if (usersById.TryGetValue(ev.ActorUserId, out var u)) ev.ActorUser = u;
            }

            foreach (var rec in OfficialAuditReportRecommendations)
            {
                if (auditsById.TryGetValue(rec.AuditId, out var au)) rec.Audit = au;
                rec.ChecklistQuestion = rec.ChecklistQuestionId.HasValue && instQuestionsById.TryGetValue(rec.ChecklistQuestionId.Value, out var q) ? q : null;
                if (usersById.TryGetValue(rec.CreatedByUserId, out var u)) rec.CreatedByUser = u;
            }

            var subReqsById = SafeToMap(UnitSubmissionRequests, x => x.Id);
            var subRevsById = SafeToMap(UnitSubmissionRevisions, x => x.Id);
            var subAttsById = SafeToMap(UnitSubmissionAttachments, x => x.Id);

            foreach (var req in UnitSubmissionRequests)
            {
                if (auditsById.TryGetValue(req.AuditId, out var au)) req.Audit = au;
                if (unitsById.TryGetValue(req.OrganizationalUnitId, out var ou)) req.OrganizationalUnit = ou;
                if (usersById.TryGetValue(req.CreatedByUserId, out var cu)) req.CreatedByUser = cu;
                req.AcceptedByUser = req.AcceptedByUserId.HasValue && usersById.TryGetValue(req.AcceptedByUserId.Value, out var abu) ? abu : null;
                req.LatestRevision = req.LatestRevisionId.HasValue && subRevsById.TryGetValue(req.LatestRevisionId.Value, out var lr) ? lr : null;
                req.Revisions = UnitSubmissionRevisions.Where(r => r.SubmissionRequestId == req.Id).ToList();
                req.Attachments = UnitSubmissionAttachments.Where(a => a.SubmissionRequestId == req.Id).ToList();
                req.Events = UnitSubmissionEvents.Where(e => e.SubmissionRequestId == req.Id).ToList();
            }

            foreach (var rev in UnitSubmissionRevisions)
            {
                if (subReqsById.TryGetValue(rev.SubmissionRequestId, out var req)) rev.SubmissionRequest = req;
                rev.ParentRevision = rev.ParentRevisionId.HasValue && subRevsById.TryGetValue(rev.ParentRevisionId.Value, out var pr) ? pr : null;
                if (usersById.TryGetValue(rev.CreatedByUserId, out var cu)) rev.CreatedByUser = cu;
                rev.SubmittedByUser = rev.SubmittedByUserId.HasValue && usersById.TryGetValue(rev.SubmittedByUserId.Value, out var su) ? su : null;
                rev.ReviewStartedByUser = rev.ReviewStartedByUserId.HasValue && usersById.TryGetValue(rev.ReviewStartedByUserId.Value, out var rsu) ? rsu : null;
                rev.ReviewedByUser = rev.ReviewedByUserId.HasValue && usersById.TryGetValue(rev.ReviewedByUserId.Value, out var rvu) ? rvu : null;
                rev.Attachments = UnitSubmissionAttachments.Where(a => a.SubmissionRevisionId == rev.Id).ToList();
            }

            foreach (var att in UnitSubmissionAttachments)
            {
                if (subReqsById.TryGetValue(att.SubmissionRequestId, out var req)) att.SubmissionRequest = req;
                if (subRevsById.TryGetValue(att.SubmissionRevisionId, out var rev)) att.SubmissionRevision = rev;
                if (usersById.TryGetValue(att.UploadedByUserId, out var uu)) att.UploadedByUser = uu;
                att.RemovedByUser = att.RemovedByUserId.HasValue && usersById.TryGetValue(att.RemovedByUserId.Value, out var rmu) ? rmu : null;
                att.PromotedEvidenceDocument = att.PromotedEvidenceDocumentId.HasValue && docsById.TryGetValue(att.PromotedEvidenceDocumentId.Value, out var doc) ? doc : null;
                att.PromotedEvidenceVersion = att.PromotedEvidenceVersionId.HasValue && versById.TryGetValue(att.PromotedEvidenceVersionId.Value, out var ver) ? ver : null;
                att.PromotedByUser = att.PromotedByUserId.HasValue && usersById.TryGetValue(att.PromotedByUserId.Value, out var pbu) ? pbu : null;
                att.ScanEvents = UnitSubmissionAttachmentScanEvents.Where(se => se.AttachmentId == att.Id).ToList();
            }

            foreach (var se in UnitSubmissionAttachmentScanEvents)
            {
                if (subAttsById.TryGetValue(se.AttachmentId, out var att)) se.Attachment = att;
            }

            foreach (var ev in UnitSubmissionEvents)
            {
                if (subReqsById.TryGetValue(ev.SubmissionRequestId, out var req)) ev.SubmissionRequest = req;
                ev.SubmissionRevision = ev.SubmissionRevisionId.HasValue && subRevsById.TryGetValue(ev.SubmissionRevisionId.Value, out var rev) ? rev : null;
                ev.Attachment = ev.AttachmentId.HasValue && subAttsById.TryGetValue(ev.AttachmentId.Value, out var att) ? att : null;
                ev.ActorUser = ev.ActorUserId.HasValue && usersById.TryGetValue(ev.ActorUserId.Value, out var au) ? au : null;
            }

            var roleAssignmentsById = SafeToMap(UserRoleAssignments, x => x.Id);
            foreach (var h in HealthCenterRepAssignments)
            {
                if (unitsById.TryGetValue(h.OrganizationalUnitId, out var ou)) h.OrganizationalUnit = ou;
                if (usersById.TryGetValue(h.UserId, out var u)) h.User = u;
                h.PreviousRepUser = h.PreviousRepUserId.HasValue && usersById.TryGetValue(h.PreviousRepUserId.Value, out var pu) ? pu : null;
                if (usersById.TryGetValue(h.AssignedByUserId, out var abu)) h.AssignedByUser = abu;
                h.RevokedByUser = h.RevokedByUserId.HasValue && usersById.TryGetValue(h.RevokedByUserId.Value, out var rbu) ? rbu : null;
                h.UserRoleAssignment = h.UserRoleAssignmentId.HasValue && roleAssignmentsById.TryGetValue(h.UserRoleAssignmentId.Value, out var ura) ? ura : null;
            }
        }
    }
}

