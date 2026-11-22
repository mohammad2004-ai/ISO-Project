using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonIntegrityValidator : IJsonIntegrityValidator
    {
        private static readonly Regex Sha256Regex = new("^[0-9a-f]{64}$", RegexOptions.Compiled);

        private static readonly HashSet<string> ValidEvidenceScanStatuses = new(StringComparer.Ordinal)
        {
            "PendingScan", "Passed", "Failed", "Quarantined"
        };

        private static readonly HashSet<string> ValidEvidenceLifecycleStatuses = new(StringComparer.Ordinal)
        {
            "Active", "Superseded", "Revoked"
        };

        private static readonly HashSet<string> ValidAiExecutionStatuses = new(StringComparer.Ordinal)
        {
            "RUNNING",
            "COMPLETED_WITH_LLM",
            "DEGRADED_NO_LLM",
            "AGENT_ERROR",
            "SERVICE_UNAVAILABLE",
            "INFERENCE_UNAVAILABLE",
            "TIMEOUT",
            "MALFORMED_RESPONSE",
            "CIRCUIT_OPEN",
            "CANCELLED"
        };

        private static readonly HashSet<string> ValidAiTransmissionModes = new(StringComparer.Ordinal)
        {
            "Base64File", "Utf8Text", "MetadataOnly", "Skipped"
        };

        private static readonly HashSet<string> ValidAiReviewStates = new(StringComparer.Ordinal)
        {
            "ProposedByAi",
            "AcceptedByQualityManager",
            "EditedAndAcceptedByQualityManager",
            "OverriddenByQualityManager",
            "RejectedByQualityManager"
        };

        private static readonly HashSet<string> ValidAiDecisionActions = new(StringComparer.Ordinal)
        {
            "Accept",
            "EditAndAccept",
            "Override",
            "Reject",
            "PromoteToFormalFinding"
        };

        private static readonly HashSet<string> ValidSubmissionRequestStatuses = new(StringComparer.Ordinal)
        {
            SubmissionRequestStatuses.Requested,
            SubmissionRequestStatuses.DraftInProgress,
            SubmissionRequestStatuses.Submitted,
            SubmissionRequestStatuses.UnderReview,
            SubmissionRequestStatuses.ReturnedForCorrection,
            SubmissionRequestStatuses.Resubmitted,
            SubmissionRequestStatuses.AcceptedForAuditReview
        };

        private static readonly HashSet<string> ValidGateStatuses = new(StringComparer.Ordinal)
        {
            AuditAuthorizationGatePolicy.StatusPending,
            AuditAuthorizationGatePolicy.StatusAuthorized,
            AuditAuthorizationGatePolicy.StatusDiagnostic
        };

        private static readonly HashSet<string> ValidProvenanceStatuses = new(StringComparer.Ordinal)
        {
            AuditAuthorizationGatePolicy.ProvenanceUnverified,
            AuditAuthorizationGatePolicy.ProvenanceReferenceEnteredPendingEvidence,
            AuditAuthorizationGatePolicy.ProvenanceSupportingDocPendingAttestation,
            AuditAuthorizationGatePolicy.ProvenanceDiagnosticPreAuditOnly,
            AuditAuthorizationGatePolicy.ProvenanceQmAttestedWithSupportingDocument,
            AuditAuthorizationGatePolicy.ProvenanceExternallyVerified
        };

        public JsonIntegrityReport InspectIntegrity(JsonIsoStateSnapshot state)
        {
            var report = new JsonIntegrityReport
            {
                TotalCollectionsChecked = JsonCollectionNames.All.Count
            };

            foreach (var (name, _) in JsonCollectionNames.All)
            {
                report.TotalRecordsChecked += state.GetCollection(name).Count;
            }

            try
            {
                ValidateStructuralAndReferential(state, report.Errors);
            }
            catch (JsonStorageConstraintException ex)
            {
                report.Errors.Add($"[{ex.SqlState}:{ex.ErrorCode}] {ex.Message}");
            }

            return report;
        }

        public void ValidateCommit(JsonIsoStateSnapshot? previousState, JsonIsoStateSnapshot proposedState)
        {
            ArgumentNullException.ThrowIfNull(proposedState);

            // 1. Validate BEFORE-trigger semantics (immutability, transition gates, append-only ledgers) against previousState first
            if (previousState != null)
            {
                ValidateStateTransitionsAndImmutability(previousState, proposedState);
            }

            // 2. Validate primary keys, unique indexes, partial unique indexes, FKs, enums, and CHECK constraints
            ValidateStructuralAndReferential(proposedState, nonThrowingErrors: null);
        }

        private static void ValidateStructuralAndReferential(JsonIsoStateSnapshot state, List<string>? nonThrowingErrors)
        {
            void ReportOrThrow(string sqlState, string errorCode, string message, string? constraintName = null)
            {
                if (nonThrowingErrors != null)
                {
                    nonThrowingErrors.Add($"[{sqlState}:{errorCode}] {message}");
                    return;
                }

                throw new JsonStorageConstraintException(sqlState, errorCode, message, constraintName);
            }

            Dictionary<Guid, T> IndexById<T>(IReadOnlyList<T> items, Func<T, Guid> idSelector, string entityName)
            {
                var map = new Dictionary<Guid, T>(items.Count);
                foreach (var item in items)
                {
                    var id = idSelector(item);
                    if (id == Guid.Empty)
                    {
                        ReportOrThrow("23514", "INVALID_PRIMARY_KEY", $"{entityName} contains an empty Guid primary key.");
                        continue;
                    }
                    if (!map.TryAdd(id, item))
                    {
                        ReportOrThrow("23505", "DUPLICATE_PRIMARY_KEY", $"Duplicate primary key '{id}' detected in '{entityName}'.", $"pk_{entityName}");
                    }
                }
                return map;
            }

            // Build PK indexes across all collections
            var unitsById = IndexById(state.OrganizationalUnits, x => x.Id, JsonCollectionNames.OrganizationalUnits);
            var usersById = IndexById(state.Users, x => x.Id, JsonCollectionNames.Users);
            var roleAssignmentsById = IndexById(state.UserRoleAssignments, x => x.Id, JsonCollectionNames.UserRoleAssignments);
            var qoApptsById = IndexById(state.QualityOfficerAppointments, x => x.Id, JsonCollectionNames.QualityOfficerAppointments);
            var hcRepById = IndexById(state.HealthCenterRepAssignments, x => x.Id, JsonCollectionNames.HealthCenterRepAssignments);
            var standardsById = IndexById(state.IsoStandards, x => x.Id, JsonCollectionNames.IsoStandards);
            var clausesById = IndexById(state.IsoClauses, x => x.Id, JsonCollectionNames.IsoClauses);
            var reqsById = IndexById(state.IsoRequirements, x => x.Id, JsonCollectionNames.IsoRequirements);
            IndexById(state.CatalogRatifications, x => x.Id, JsonCollectionNames.CatalogRatifications);
            var cyclesById = IndexById(state.AuditCycles, x => x.Id, JsonCollectionNames.AuditCycles);
            var auditsById = IndexById(state.Audits, x => x.Id, JsonCollectionNames.Audits);
            IndexById(state.WorkflowTransitions, x => x.Id, JsonCollectionNames.WorkflowTransitions);
            IndexById(state.AuditScopeClassifications, x => x.Id, JsonCollectionNames.AuditScopeClassifications);
            IndexById(state.AuditScopeExemptions, x => x.Id, JsonCollectionNames.AuditScopeExemptions);
            IndexById(state.AuditScopeSnapshots, x => x.Id, JsonCollectionNames.AuditScopeSnapshots);
            var docsById = IndexById(state.EvidenceDocuments, x => x.Id, JsonCollectionNames.EvidenceDocuments);
            var versById = IndexById(state.EvidenceVersions, x => x.Id, JsonCollectionNames.EvidenceVersions);
            IndexById(state.EvidenceRequirementMappings, x => x.Id, JsonCollectionNames.EvidenceRequirementMappings);
            IndexById(state.EvidenceSecurityScanEvents, x => x.Id, JsonCollectionNames.EvidenceSecurityScanEvents);
            IndexById(state.TrustedSecurityScannerIdentities, x => x.Id, JsonCollectionNames.TrustedSecurityScannerIdentities);
            var findingsById = IndexById(state.AuditFindings, x => x.Id, JsonCollectionNames.AuditFindings);
            IndexById(state.AuditFindingActionEvents, x => x.Id, JsonCollectionNames.AuditFindingActionEvents);
            // AuditFindingActionProjection PK is FindingId
            {
                var projKeys = new HashSet<Guid>();
                foreach (var p in state.AuditFindingActionProjections)
                {
                    if (p.FindingId == Guid.Empty || !projKeys.Add(p.FindingId))
                    {
                        ReportOrThrow("23505", "DUPLICATE_PRIMARY_KEY", $"Duplicate projection for finding '{p.FindingId}'.", "pk_audit_finding_action_projections");
                    }
                }
            }
            var policiesById = IndexById(state.QualityPolicies, x => x.Id, JsonCollectionNames.QualityPolicies);
            var policyVersById = IndexById(state.QualityPolicyVersions, x => x.Id, JsonCollectionNames.QualityPolicyVersions);
            IndexById(state.QualityPolicyRequirementLinks, x => x.Id, JsonCollectionNames.QualityPolicyRequirementLinks);
            IndexById(state.QualityPolicyAuditLinks, x => x.Id, JsonCollectionNames.QualityPolicyAuditLinks);
            IndexById(state.OfficialAuditReports, x => x.Id, JsonCollectionNames.OfficialAuditReports);
            IndexById(state.OfficialAuditReportRecommendations, x => x.Id, JsonCollectionNames.OfficialAuditReportRecommendations);
            var aiRunsById = IndexById(state.AiAnalysisRuns, x => x.Id, JsonCollectionNames.AiAnalysisRuns);
            IndexById(state.AiAnalysisRunEvidenceVersions, x => x.Id, JsonCollectionNames.AiAnalysisRunEvidenceVersions);
            var aiDraftsById = IndexById(state.AiFindingDrafts, x => x.Id, JsonCollectionNames.AiFindingDrafts);
            IndexById(state.AiAgentTraces, x => x.Id, JsonCollectionNames.AiAgentTraces);
            IndexById(state.AiDraftReviewDecisions, x => x.Id, JsonCollectionNames.AiDraftReviewDecisions);
            var checklistsById = IndexById(state.InstitutionalChecklists, x => x.Id, JsonCollectionNames.InstitutionalChecklists);
            var domainsById = IndexById(state.InstitutionalAuditDomains, x => x.Id, JsonCollectionNames.InstitutionalAuditDomains);
            var questionsById = IndexById(state.InstitutionalChecklistQuestions, x => x.Id, JsonCollectionNames.InstitutionalChecklistQuestions);
            var instEvItemsById = IndexById(state.InstitutionalRequiredEvidenceItems, x => x.Id, JsonCollectionNames.InstitutionalRequiredEvidenceItems);
            IndexById(state.InstitutionalQuestionRequiredEvidences, x => x.Id, JsonCollectionNames.InstitutionalQuestionRequiredEvidences);
            IndexById(state.AuditChecklistAssessments, x => x.Id, JsonCollectionNames.AuditChecklistAssessments);
            IndexById(state.AuditChecklistEvidenceSlotObservations, x => x.Id, JsonCollectionNames.AuditChecklistEvidenceSlotObservations);
            IndexById(state.AuditChecklistEvidenceLinks, x => x.Id, JsonCollectionNames.AuditChecklistEvidenceLinks);
            IndexById(state.AuditChecklistFindingLinks, x => x.Id, JsonCollectionNames.AuditChecklistFindingLinks);
            IndexById(state.InstitutionalHistoricalRecords, x => x.Id, JsonCollectionNames.InstitutionalHistoricalRecords);
            var gatesById = IndexById(state.AuditAuthorizationGates, x => x.Id, JsonCollectionNames.AuditAuthorizationGates);
            IndexById(state.AuditAuthorizationGateEvents, x => x.Id, JsonCollectionNames.AuditAuthorizationGateEvents);
            // InstitutionalCycleConfig PK is ConfigKey
            {
                var cfgKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in state.InstitutionalCycleConfigs)
                {
                    if (string.IsNullOrWhiteSpace(c.ConfigKey) || !cfgKeys.Add(c.ConfigKey))
                    {
                        ReportOrThrow("23505", "DUPLICATE_PRIMARY_KEY", $"Duplicate ConfigKey '{c.ConfigKey}'.");
                    }
                }
            }
            var subReqsById = IndexById(state.UnitSubmissionRequests, x => x.Id, JsonCollectionNames.UnitSubmissionRequests);
            var subRevsById = IndexById(state.UnitSubmissionRevisions, x => x.Id, JsonCollectionNames.UnitSubmissionRevisions);
            var subAttsById = IndexById(state.UnitSubmissionAttachments, x => x.Id, JsonCollectionNames.UnitSubmissionAttachments);
            IndexById(state.UnitSubmissionAttachmentScanEvents, x => x.Id, JsonCollectionNames.UnitSubmissionAttachmentScanEvents);
            IndexById(state.UnitSubmissionEvents, x => x.Id, JsonCollectionNames.UnitSubmissionEvents);

            // OrganizationalUnits self-FK & code uniqueness
            var unitCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in state.OrganizationalUnits)
            {
                if (string.IsNullOrWhiteSpace(u.Code))
                {
                    ReportOrThrow("23514", "REQUIRED_FIELD_MISSING", "OrganizationalUnit.Code cannot be empty.");
                }
                else if (!unitCodes.Add(u.Code.Trim()))
                {
                    ReportOrThrow("23505", "DUPLICATE_UNIT_CODE", $"Duplicate OrganizationalUnit Code '{u.Code}'.", "uq_organizational_units_code");
                }
                if (u.ParentUnitId.HasValue && !unitsById.ContainsKey(u.ParentUnitId.Value))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"OrganizationalUnit '{u.Id}' references nonexistent ParentUnitId '{u.ParentUnitId}'.");
                }
                if (u.HeadUserId.HasValue && !usersById.ContainsKey(u.HeadUserId.Value))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"OrganizationalUnit '{u.Id}' references nonexistent HeadUserId '{u.HeadUserId}'.");
                }
            }

            // Users unique username / email / employee_number
            var usernames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var empNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in state.Users)
            {
                if (string.IsNullOrWhiteSpace(u.Username) || string.IsNullOrWhiteSpace(u.Email))
                {
                    ReportOrThrow("23514", "REQUIRED_FIELD_MISSING", $"User '{u.Id}' missing required Username or Email.");
                    continue;
                }
                if (!usernames.Add(u.Username.Trim()))
                {
                    ReportOrThrow("23505", "DUPLICATE_USERNAME", $"Duplicate Username '{u.Username}'.", "uq_users_username");
                }
                if (!emails.Add(u.Email.Trim()))
                {
                    ReportOrThrow("23505", "DUPLICATE_EMAIL", $"Duplicate Email '{u.Email}'.", "uq_users_email");
                }
                if (!string.IsNullOrWhiteSpace(u.EmployeeNumber) && !empNumbers.Add(u.EmployeeNumber.Trim()))
                {
                    ReportOrThrow("23505", "DUPLICATE_EMPLOYEE_NUMBER", $"Duplicate EmployeeNumber '{u.EmployeeNumber}'.", "uq_users_employee_number");
                }
            }

            var hcUnit = state.OrganizationalUnits.FirstOrDefault(u => string.Equals(u.Code, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase));

            // UserRoleAssignments: FK, Partial Unique Indexes, HC Rep Unit Restriction
            var activeUnitRoleSet = new HashSet<(Guid, string, Guid)>();
            var activeGlobalRoleSet = new HashSet<(Guid, string)>();
            var activeHcRepCount = 0;
            foreach (var r in state.UserRoleAssignments)
            {
                if (!usersById.ContainsKey(r.UserId))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"UserRoleAssignment '{r.Id}' references nonexistent UserId '{r.UserId}'.");
                }
                if (r.OrganizationalUnitId.HasValue && !unitsById.ContainsKey(r.OrganizationalUnitId.Value))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"UserRoleAssignment '{r.Id}' references nonexistent OrganizationalUnitId '{r.OrganizationalUnitId}'.");
                }
                if (string.Equals(r.RoleName, CallerAccessContext.HealthCenterRepRole, StringComparison.Ordinal))
                {
                    if (!r.OrganizationalUnitId.HasValue || hcUnit == null || r.OrganizationalUnitId.Value != hcUnit.Id)
                    {
                        ReportOrThrow("23514", "P2B_HC_REP_UNIT_RESTRICTION",
                            "ROLE_HEALTH_CENTER_REP role assignment must be strictly scoped to active HEALTH_CENTER organizational unit.");
                    }
                    if (r.RevokedAtUtc == null)
                    {
                        activeHcRepCount++;
                        if (activeHcRepCount > 1)
                        {
                            ReportOrThrow("23505", "HC_REP_ALREADY_ACTIVE",
                                "At most one unrevoked ROLE_HEALTH_CENTER_REP assignment may be active.",
                                "uq_user_role_assignments_single_active_hc_rep");
                        }
                    }
                }

                if (r.RevokedAtUtc == null)
                {
                    if (r.OrganizationalUnitId.HasValue)
                    {
                        if (!activeUnitRoleSet.Add((r.UserId, r.RoleName.ToUpperInvariant(), r.OrganizationalUnitId.Value)))
                        {
                            ReportOrThrow("23505", "DUPLICATE_ACTIVE_UNIT_ROLE",
                                $"Duplicate active role '{r.RoleName}' for user '{r.UserId}' on unit '{r.OrganizationalUnitId}'.",
                                "uq_user_role_assignments_active_unit");
                        }
                    }
                    else
                    {
                        if (!activeGlobalRoleSet.Add((r.UserId, r.RoleName.ToUpperInvariant())))
                        {
                            ReportOrThrow("23505", "DUPLICATE_ACTIVE_GLOBAL_ROLE",
                                $"Duplicate active global role '{r.RoleName}' for user '{r.UserId}'.",
                                "uq_user_role_assignments_active_global");
                        }
                    }
                }
            }

            // QualityOfficerAppointments FK check
            foreach (var q in state.QualityOfficerAppointments)
            {
                if (!unitsById.ContainsKey(q.OrganizationalUnitId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"QualityOfficerAppointment '{q.Id}' references missing OrganizationalUnit '{q.OrganizationalUnitId}'.");
                if (!usersById.ContainsKey(q.NewOfficerUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"QualityOfficerAppointment '{q.Id}' references missing NewOfficerUser '{q.NewOfficerUserId}'.");
                if (!usersById.ContainsKey(q.AppointedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"QualityOfficerAppointment '{q.Id}' references missing AppointedByUser '{q.AppointedByUserId}'.");
            }

            // HealthCenterRepAssignments: single active + HEALTH_CENTER lock + FK
            var activeHcLedgerByUnit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in state.HealthCenterRepAssignments)
            {
                if (!unitsById.TryGetValue(h.OrganizationalUnitId, out var hUnit) ||
                    !string.Equals(hUnit.Code, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(h.UnitCode, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    ReportOrThrow("23514", "HC_REP_INVALID_UNIT_SCOPE", "HealthCenterRepAssignment is strictly restricted to HEALTH_CENTER.");
                }
                if (!usersById.ContainsKey(h.UserId) || !usersById.ContainsKey(h.AssignedByUserId))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"HealthCenterRepAssignment '{h.Id}' references missing user.");
                }
                if (h.PreviousRepUserId.HasValue && !usersById.ContainsKey(h.PreviousRepUserId.Value))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"HealthCenterRepAssignment '{h.Id}' references missing PreviousRepUserId '{h.PreviousRepUserId}'.");
                }
                if (h.RevokedByUserId.HasValue && !usersById.ContainsKey(h.RevokedByUserId.Value))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"HealthCenterRepAssignment '{h.Id}' references missing RevokedByUserId '{h.RevokedByUserId}'.");
                }
                if (h.UserRoleAssignmentId.HasValue && !roleAssignmentsById.ContainsKey(h.UserRoleAssignmentId.Value))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"HealthCenterRepAssignment '{h.Id}' references missing UserRoleAssignmentId '{h.UserRoleAssignmentId}'.");
                }
                if (string.Equals(h.AssignmentStatus, "Active", StringComparison.Ordinal) && h.EffectiveToUtc == null)
                {
                    if (!activeHcLedgerByUnit.Add(h.UnitCode))
                    {
                        ReportOrThrow("23505", "HC_REP_ALREADY_ACTIVE",
                            "Only one Active HealthCenterRepAssignment with EffectiveToUtc == null is allowed.",
                            "uq_hc_rep_assignments_single_active");
                    }
                }
            }

            // ISO Standards, Clauses, Requirements, CatalogRatifications
            var clauseUniqueSet = new HashSet<(Guid, string)>();
            foreach (var c in state.IsoClauses)
            {
                if (!standardsById.ContainsKey(c.IsoStandardId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"IsoClause '{c.Id}' references missing IsoStandard '{c.IsoStandardId}'.");
                if (!clauseUniqueSet.Add((c.IsoStandardId, c.ClauseNumber.Trim())))
                    ReportOrThrow("23505", "DUPLICATE_CLAUSE", $"Duplicate clause '{c.ClauseNumber}' in standard '{c.IsoStandardId}'.");
            }
            foreach (var r in state.IsoRequirements)
            {
                if (!clausesById.ContainsKey(r.IsoClauseId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"IsoRequirement '{r.Id}' references missing IsoClause '{r.IsoClauseId}'.");
            }
            var ratifiedStds = new HashSet<Guid>();
            foreach (var cr in state.CatalogRatifications)
            {
                if (!standardsById.ContainsKey(cr.IsoStandardId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"CatalogRatification '{cr.Id}' references missing IsoStandard '{cr.IsoStandardId}'.");
                if (!usersById.ContainsKey(cr.RatifiedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"CatalogRatification '{cr.Id}' references missing RatifiedByUser '{cr.RatifiedByUserId}'.");
                if (!ratifiedStds.Add(cr.IsoStandardId))
                    ReportOrThrow("23505", "DUPLICATE_RATIFICATION", $"Duplicate CatalogRatification for standard '{cr.IsoStandardId}'.");
            }

            // AuditCycles & Audits & WorkflowTransitions
            foreach (var cyc in state.AuditCycles)
            {
                if (cyc.EndDate < cyc.StartDate)
                    ReportOrThrow("23514", "INVALID_DATE_RANGE", $"AuditCycle '{cyc.Code}' has EndDate earlier than StartDate.");
            }
            foreach (var a in state.Audits)
            {
                if (!unitsById.ContainsKey(a.OrganizationalUnitId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"Audit '{a.Id}' references missing OrganizationalUnit '{a.OrganizationalUnitId}'.");
                if (!standardsById.ContainsKey(a.IsoStandardId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"Audit '{a.Id}' references missing IsoStandard '{a.IsoStandardId}'.");
                if (a.InstitutionalChecklistId.HasValue && !checklistsById.ContainsKey(a.InstitutionalChecklistId.Value))
                    ReportOrThrow("23503", "AUDIT_CHECKLIST_FK_MISSING", $"Audit '{a.Id}' references missing InstitutionalChecklist '{a.InstitutionalChecklistId}'.");
                if (a.AuditCycleId.HasValue && !cyclesById.ContainsKey(a.AuditCycleId.Value))
                    ReportOrThrow("23503", "FK_VIOLATION", $"Audit '{a.Id}' references missing AuditCycle '{a.AuditCycleId}'.");
                if (a.LeadAuditorUserId.HasValue && !usersById.ContainsKey(a.LeadAuditorUserId.Value))
                    ReportOrThrow("23503", "FK_VIOLATION", $"Audit '{a.Id}' references missing LeadAuditorUser '{a.LeadAuditorUserId}'.");
                if (a.ClosedByUserId.HasValue && !usersById.ContainsKey(a.ClosedByUserId.Value))
                    ReportOrThrow("23503", "FK_VIOLATION", $"Audit '{a.Id}' references missing ClosedByUser '{a.ClosedByUserId}'.");
                if (!string.Equals(a.CurrentStatus, "Draft", StringComparison.Ordinal) && a.EndDate < a.StartDate)
                    ReportOrThrow("23514", "INVALID_DATE_RANGE", $"Audit '{a.Id}' has EndDate earlier than StartDate.");
            }
            var wfIdemKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in state.WorkflowTransitions)
            {
                if (!auditsById.ContainsKey(t.AuditId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"WorkflowTransition '{t.Id}' references missing Audit '{t.AuditId}'.");
                if (!usersById.ContainsKey(t.TriggeredByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"WorkflowTransition '{t.Id}' references missing TriggeredByUser '{t.TriggeredByUserId}'.");
                if (!string.IsNullOrEmpty(t.IdempotencyKey) && !wfIdemKeys.Add(t.IdempotencyKey))
                    ReportOrThrow("23505", "DUPLICATE_IDEMPOTENCY_KEY", $"Duplicate WorkflowTransition IdempotencyKey '{t.IdempotencyKey}'.", "uq_transition_idempotency");
            }

            // EvidenceDocuments, EvidenceVersions, EvidenceRequirementMappings, EvidenceSecurityScanEvents
            var docCodePerUnit = new HashSet<(Guid, string)>();
            foreach (var d in state.EvidenceDocuments)
            {
                if (!unitsById.ContainsKey(d.OrganizationalUnitId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"EvidenceDocument '{d.Id}' references missing OrganizationalUnit '{d.OrganizationalUnitId}'.");
                if (!docCodePerUnit.Add((d.OrganizationalUnitId, d.DocumentCode.Trim().ToUpperInvariant())))
                    ReportOrThrow("23505", "DUPLICATE_DOCUMENT_CODE", $"Duplicate DocumentCode '{d.DocumentCode}' in unit '{d.OrganizationalUnitId}'.");
            }

            var verPerDoc = new HashSet<(Guid, int)>();
            foreach (var v in state.EvidenceVersions)
            {
                if (!docsById.TryGetValue(v.EvidenceDocumentId, out var doc))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"EvidenceVersion '{v.Id}' references missing EvidenceDocument '{v.EvidenceDocumentId}'.");
                    continue;
                }
                if (!usersById.ContainsKey(v.UploadedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"EvidenceVersion '{v.Id}' references missing UploadedByUser '{v.UploadedByUserId}'.");
                if (v.AuditId.HasValue && !auditsById.ContainsKey(v.AuditId.Value))
                    ReportOrThrow("23503", "FK_VIOLATION", $"EvidenceVersion '{v.Id}' references missing Audit '{v.AuditId}'.");
                if (!verPerDoc.Add((v.EvidenceDocumentId, v.VersionNumber)))
                    ReportOrThrow("23505", "DUPLICATE_VERSION_NUMBER", $"Duplicate VersionNumber {v.VersionNumber} on document '{v.EvidenceDocumentId}'.");

                if (!ValidEvidenceScanStatuses.Contains(v.FileSecurityScanStatus))
                    ReportOrThrow("23514", "EVIDENCE_INVALID_SCAN_STATUS", $"Invalid FileSecurityScanStatus '{v.FileSecurityScanStatus}'.");
                if (!ValidEvidenceLifecycleStatuses.Contains(v.LifecycleStatus))
                    ReportOrThrow("23514", "EVIDENCE_INVALID_LIFECYCLE", $"Invalid LifecycleStatus '{v.LifecycleStatus}'.");

                if (v.FileSecurityScanStatus is "Failed" or "Quarantined" && v.LifecycleStatus == "Active")
                {
                    ReportOrThrow("23514", "EVIDENCE_FAILED_OR_QUARANTINED_MUST_NOT_BE_ACTIVE",
                        $"EvidenceVersion '{v.Id}' with scan status '{v.FileSecurityScanStatus}' cannot remain Active.");
                }

                if (v.SupersededByVersionId.HasValue)
                {
                    if (v.SupersededByVersionId.Value == v.Id)
                        ReportOrThrow("23514", EvidenceErrorCodes.SelfSupersessionForbidden, "EvidenceVersion cannot supersede itself.");
                    if (!versById.TryGetValue(v.SupersededByVersionId.Value, out var targetVer))
                    {
                        ReportOrThrow("23503", EvidenceErrorCodes.VersionNotFound, $"Replacement version '{v.SupersededByVersionId}' not found.");
                    }
                    else
                    {
                        if (targetVer.EvidenceDocumentId != v.EvidenceDocumentId)
                            ReportOrThrow("23514", EvidenceErrorCodes.SupersessionCrossDocumentForbidden, "Cannot supersede across different evidence documents.");
                        if (targetVer.AuditId != v.AuditId)
                            ReportOrThrow("23514", EvidenceErrorCodes.SupersessionCrossAuditForbidden, "Cannot supersede across different audits.");
                        if (targetVer.FileSecurityScanStatus is "Failed" or "Quarantined")
                            ReportOrThrow("23514", EvidenceErrorCodes.SupersessionTargetNotActive, "Cannot supersede onto a Failed or Quarantined version.");
                    }
                }
                if (v.LifecycleStatus == "Superseded" && !v.SupersededByVersionId.HasValue)
                    ReportOrThrow("23514", "EVIDENCE_INVALID_SUPERSESSION_STATE", "Superseded version must specify SupersededByVersionId.");
                if (v.LifecycleStatus is "Active" or "Revoked" && v.SupersededByVersionId.HasValue)
                    ReportOrThrow("23514", "EVIDENCE_INVALID_SUPERSESSION_STATE", $"{v.LifecycleStatus} version cannot specify SupersededByVersionId.");

                // Cycle walk on SupersededByVersionId
                if (v.SupersededByVersionId.HasValue)
                {
                    var visited = new HashSet<Guid> { v.Id };
                    var curId = v.SupersededByVersionId;
                    while (curId.HasValue)
                    {
                        if (!visited.Add(curId.Value))
                        {
                            ReportOrThrow("23514", EvidenceErrorCodes.SupersessionCycleDetected, "Supersession chain contains a cycle.");
                            break;
                        }
                        curId = versById.TryGetValue(curId.Value, out var next) ? next.SupersededByVersionId : null;
                    }
                }

                // Provenance consistency check (only enforce strict provenance columns if scanned status AND any scanner field or scan events are used)
                if (v.FileSecurityScanStatus is "Passed" or "Failed" or "Quarantined")
                {
                    if (string.IsNullOrWhiteSpace(v.ScannerIdentity) ||
                        string.IsNullOrWhiteSpace(v.ScannerName) ||
                        string.IsNullOrWhiteSpace(v.ScannerEngineVersion) ||
                        string.IsNullOrWhiteSpace(v.ScanReportCorrelationId) ||
                        !v.SecurityScannedAtUtc.HasValue ||
                        string.IsNullOrWhiteSpace(v.ScannedFileSha256) ||
                        !Sha256Regex.IsMatch(v.ScannedFileSha256) ||
                        !string.Equals(v.ScannedFileSha256, v.Sha256Hash, StringComparison.OrdinalIgnoreCase))
                    {
                        ReportOrThrow("23514", EvidenceErrorCodes.ScannerProvenanceInvalid,
                            $"Scanned EvidenceVersion '{v.Id}' requires full scanner provenance and matching SHA-256.");
                    }
                }
            }

            var mappingKeys = new HashSet<(Guid, Guid, Guid)>();
            foreach (var m in state.EvidenceRequirementMappings)
            {
                if (!auditsById.ContainsKey(m.AuditId) || !reqsById.ContainsKey(m.IsoRequirementId) || !versById.TryGetValue(m.EvidenceVersionId, out var evVer))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"EvidenceRequirementMapping '{m.Id}' has invalid foreign key reference.");
                    continue;
                }
                if (!mappingKeys.Add((m.AuditId, m.IsoRequirementId, m.EvidenceVersionId)))
                {
                    ReportOrThrow("23505", "DUPLICATE_EVIDENCE_MAPPING", $"Duplicate mapping for audit '{m.AuditId}', req '{m.IsoRequirementId}', version '{m.EvidenceVersionId}'.");
                }
                if (m.IsActive || string.Equals(m.MappingOperationalStatus, MappingOperationalStatuses.Active, StringComparison.Ordinal))
                {
                    if (!string.Equals(evVer.LifecycleStatus, EvidenceLifecycleStatuses.Active, StringComparison.Ordinal))
                        ReportOrThrow("23514", EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden, "Cannot activate mapping for non-Active evidence version.");
                    if (!string.Equals(evVer.FileSecurityScanStatus, FileSecurityScanStatuses.Passed, StringComparison.Ordinal))
                        ReportOrThrow("23514", EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden, "Cannot activate mapping before evidence passes security scan.");
                    if (evVer.AuditId.HasValue && evVer.AuditId.Value != m.AuditId)
                        ReportOrThrow("23514", "EVIDENCE_CROSS_AUDIT_MAPPING_FORBIDDEN", "Cannot map evidence belonging to another audit.");
                }
            }

            var scanEventCorrKeys = new HashSet<(string, string)>();
            foreach (var se in state.EvidenceSecurityScanEvents)
            {
                if (!versById.TryGetValue(se.EvidenceVersionId, out var evVer))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"EvidenceSecurityScanEvent '{se.Id}' references missing EvidenceVersion '{se.EvidenceVersionId}'.");
                    continue;
                }
                if (!scanEventCorrKeys.Add((se.ScannerIdentity.Trim(), se.ScanReportCorrelationId.Trim())))
                {
                    ReportOrThrow("23505", "DUPLICATE_SCAN_CORRELATION", $"Duplicate scan correlation '{se.ScanReportCorrelationId}' for scanner '{se.ScannerIdentity}'.");
                }
                if (!string.Equals(se.ScannedFileSha256, evVer.Sha256Hash, StringComparison.OrdinalIgnoreCase))
                {
                    ReportOrThrow("23514", EvidenceErrorCodes.ScannerHashMismatch, "Scan event SHA-256 does not match evidence version SHA-256.");
                }
            }

            // Scope classifications, exemptions, snapshots
            var scopeClassReqKeys = new HashSet<(Guid, Guid)>();
            var scopeClassCodeKeys = new HashSet<(Guid, string)>();
            foreach (var sc in state.AuditScopeClassifications)
            {
                if (!auditsById.ContainsKey(sc.AuditId) || !reqsById.ContainsKey(sc.IsoRequirementId) || !usersById.ContainsKey(sc.ClassifiedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditScopeClassification '{sc.Id}' has invalid FK.");
                if (!scopeClassReqKeys.Add((sc.AuditId, sc.IsoRequirementId)))
                    ReportOrThrow("23505", "DUPLICATE_SCOPE_CLASSIFICATION", $"Duplicate scope classification for audit '{sc.AuditId}' & requirement '{sc.IsoRequirementId}'.");
                if (!scopeClassCodeKeys.Add((sc.AuditId, sc.RequirementCode.Trim())))
                    ReportOrThrow("23505", "DUPLICATE_SCOPE_CLASSIFICATION_CODE", $"Duplicate scope code '{sc.RequirementCode}' in audit '{sc.AuditId}'.");
            }
            var exemptionAudits = new HashSet<Guid>();
            foreach (var ex in state.AuditScopeExemptions)
            {
                if (!auditsById.ContainsKey(ex.AuditId) || !usersById.ContainsKey(ex.AuthorizedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditScopeExemption '{ex.Id}' has invalid FK.");
                if (!exemptionAudits.Add(ex.AuditId))
                    ReportOrThrow("23505", "DUPLICATE_EXEMPTION", $"Duplicate AuditScopeExemption for audit '{ex.AuditId}'.");
            }
            var snapshotAudits = new HashSet<Guid>();
            foreach (var snap in state.AuditScopeSnapshots)
            {
                if (!auditsById.ContainsKey(snap.AuditId) || !standardsById.ContainsKey(snap.IsoStandardId) || !usersById.ContainsKey(snap.RatifiedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditScopeSnapshot '{snap.Id}' has invalid FK.");
                if (!snapshotAudits.Add(snap.AuditId))
                    ReportOrThrow("23505", "DUPLICATE_SCOPE_SNAPSHOT", $"Duplicate AuditScopeSnapshot for audit '{snap.AuditId}'.");
            }

            // Findings & XOR check + CAP Events & Projections
            foreach (var f in state.AuditFindings)
            {
                if (!auditsById.ContainsKey(f.AuditId) || !usersById.ContainsKey(f.LoggedByUserId))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditFinding '{f.Id}' has invalid AuditId or LoggedByUserId.");
                }
                if (f.IsoRequirementId.HasValue && !reqsById.ContainsKey(f.IsoRequirementId.Value))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditFinding '{f.Id}' references missing IsoRequirement '{f.IsoRequirementId}'.");
                if (f.ChecklistQuestionId.HasValue && !questionsById.ContainsKey(f.ChecklistQuestionId.Value))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditFinding '{f.Id}' references missing ChecklistQuestion '{f.ChecklistQuestionId}'.");
                // DEV-08 XOR rule: cannot specify BOTH IsoRequirementId and ChecklistQuestionId
                if (f.IsoRequirementId.HasValue && f.ChecklistQuestionId.HasValue)
                {
                    ReportOrThrow("23514", "FINDING_XOR_VIOLATION",
                        "AuditFinding cannot bind both IsoRequirementId and ChecklistQuestionId simultaneously (DEV-08 XOR constraint).");
                }
            }

            var capSeqKeys = new HashSet<(Guid, int)>();
            var capIdemKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ce in state.AuditFindingActionEvents)
            {
                if (!findingsById.ContainsKey(ce.FindingId) || !auditsById.ContainsKey(ce.AuditId) || !usersById.ContainsKey(ce.ActorUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditFindingActionEvent '{ce.Id}' has invalid FK.");
                if (!capSeqKeys.Add((ce.FindingId, ce.SequenceNumber)))
                    ReportOrThrow("23505", CapErrorCodes.SequenceGapOrOutOfOrder,
                        $"Duplicate CAP sequence number {ce.SequenceNumber} on finding '{ce.FindingId}'.",
                        "uq_cap_event_finding_sequence");
                if (!string.IsNullOrEmpty(ce.IdempotencyKey) && !capIdemKeys.Add(ce.IdempotencyKey))
                    ReportOrThrow("23505", CapErrorCodes.IdempotencyConflict,
                        $"Duplicate CAP idempotency key '{ce.IdempotencyKey}'.",
                        "idx_cap_events_idempotency");
            }
            foreach (var p in state.AuditFindingActionProjections)
            {
                if (!findingsById.ContainsKey(p.FindingId) || !auditsById.ContainsKey(p.AuditId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditFindingActionProjection for finding '{p.FindingId}' has invalid FK.");
            }

            // QualityPolicies & Versions & Links
            var policyCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in state.QualityPolicies)
            {
                if (!unitsById.TryGetValue(p.OrganizationalUnitId, out var pUnit) || !usersById.ContainsKey(p.CreatedByUserId))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"QualityPolicy '{p.Id}' has invalid FK.");
                    continue;
                }
                if (!string.Equals(pUnit.Code, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(p.UnitCode, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    ReportOrThrow("23514", "POLICY_UNIT_V1_RESTRICTION", "QualityPolicies are restricted to HEALTH_CENTER in V1.");
                }
                if (!policyCodes.Add(p.PolicyCode.Trim()))
                    ReportOrThrow("23505", "DUPLICATE_POLICY_CODE", $"Duplicate PolicyCode '{p.PolicyCode}'.");
            }
            var pvUnique = new HashSet<(Guid, int)>();
            foreach (var pv in state.QualityPolicyVersions)
            {
                if (!policiesById.ContainsKey(pv.QualityPolicyId) || !usersById.ContainsKey(pv.CreatedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"QualityPolicyVersion '{pv.Id}' has invalid FK.");
                if (!pvUnique.Add((pv.QualityPolicyId, pv.VersionNumber)))
                    ReportOrThrow("23505", "DUPLICATE_POLICY_VERSION", $"Duplicate version {pv.VersionNumber} for policy '{pv.QualityPolicyId}'.");
            }
            var prlUnique = new HashSet<(Guid, Guid)>();
            foreach (var l in state.QualityPolicyRequirementLinks)
            {
                if (!policiesById.ContainsKey(l.QualityPolicyId) || !reqsById.ContainsKey(l.IsoRequirementId) || !usersById.ContainsKey(l.LinkedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"QualityPolicyRequirementLink '{l.Id}' has invalid FK.");
                if (!prlUnique.Add((l.QualityPolicyId, l.IsoRequirementId)))
                    ReportOrThrow("23505", "DUPLICATE_POLICY_REQ_LINK", $"Duplicate QualityPolicyRequirementLink.");
            }
            var palUnique = new HashSet<(Guid, Guid)>();
            foreach (var l in state.QualityPolicyAuditLinks)
            {
                if (!policiesById.ContainsKey(l.QualityPolicyId) || !auditsById.ContainsKey(l.AuditId) || !usersById.ContainsKey(l.LinkedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"QualityPolicyAuditLink '{l.Id}' has invalid FK.");
                if (!palUnique.Add((l.QualityPolicyId, l.AuditId)))
                    ReportOrThrow("23505", "DUPLICATE_POLICY_AUDIT_LINK", $"Duplicate QualityPolicyAuditLink.");
            }

            // Authorization Gates & Provenance checks
            var activeCycleCfg = state.InstitutionalCycleConfigs.FirstOrDefault(c =>
                string.Equals(c.ConfigKey, AuditAuthorizationGatePolicy.ActiveAcademicCycleConfigKey, StringComparison.Ordinal));
            var gateAuditIds = new HashSet<Guid>();
            foreach (var g in state.AuditAuthorizationGates)
            {
                if (!auditsById.TryGetValue(g.AuditId, out var audit))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditAuthorizationGate '{g.Id}' references missing Audit '{g.AuditId}'.");
                    continue;
                }
                if (!gateAuditIds.Add(g.AuditId))
                {
                    ReportOrThrow("23505", "DUPLICATE_AUTH_GATE", $"Duplicate AuditAuthorizationGate for audit '{g.AuditId}'.");
                }
                if (!ValidGateStatuses.Contains(g.AuthorizationStatus))
                {
                    ReportOrThrow("23514", "INVALID_GATE_STATUS", $"Invalid AuthorizationStatus '{g.AuthorizationStatus}'.");
                }
                if (!ValidProvenanceStatuses.Contains(g.ProvenanceStatus))
                {
                    ReportOrThrow("23514", "INVALID_PROVENANCE_STATUS", $"Invalid ProvenanceStatus '{g.ProvenanceStatus}'.");
                }
                if (string.Equals(g.ProvenanceStatus, AuditAuthorizationGatePolicy.ProvenanceExternallyVerified, StringComparison.Ordinal))
                {
                    ReportOrThrow("23514", "DEV09_EXTERNALLY_VERIFIED_FORBIDDEN",
                        "ProvenanceStatus 'ExternallyVerified' is strictly forbidden in V1.");
                }
                if (!string.IsNullOrWhiteSpace(g.ProgrammeReferenceCode) &&
                    g.ProgrammeReferenceCode.Contains("TOP-0365", StringComparison.OrdinalIgnoreCase))
                {
                    ReportOrThrow("23514", "DEV07_TOP0365_FORBIDDEN",
                        "Historical reference TOP-0365 cannot be used as ProgrammeReferenceCode.");
                }

                if (string.Equals(g.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusAuthorized, StringComparison.Ordinal))
                {
                    if (!string.Equals(g.ProvenanceStatus, AuditAuthorizationGatePolicy.ProvenanceQmAttestedWithSupportingDocument, StringComparison.Ordinal))
                    {
                        ReportOrThrow("23514", "DEV09_PROVENANCE_REQUIRED",
                            "AuthorizedByReference requires QmAttestedWithSupportingDocument provenance.");
                    }
                    if (activeCycleCfg == null || !activeCycleCfg.IsActive ||
                        !string.Equals(g.CycleLabel, activeCycleCfg.ConfigValue, StringComparison.Ordinal))
                    {
                        ReportOrThrow("23514", "DEV09_CYCLE_MISMATCH",
                            $"AuthorizedByReference cycle '{g.CycleLabel}' must match active cycle '{activeCycleCfg?.ConfigValue ?? "<missing>"}'.");
                    }
                    var auditUnitCode = unitsById.TryGetValue(audit.OrganizationalUnitId, out var uObj) ? uObj.Code : null;
                    if (!string.Equals(g.ApplicableUnitCode, auditUnitCode, StringComparison.Ordinal))
                    {
                        ReportOrThrow("23514", "DEV09_UNIT_MISMATCH",
                            $"AuthorizedByReference ApplicableUnitCode '{g.ApplicableUnitCode}' must match audit unit '{auditUnitCode}'.");
                    }
                    if (string.IsNullOrWhiteSpace(g.IssuingAuthority) ||
                        string.IsNullOrWhiteSpace(g.DocumentTitle) ||
                        !g.IssueDate.HasValue ||
                        string.IsNullOrWhiteSpace(g.SourceDocumentId) ||
                        !g.AttestedByUserId.HasValue ||
                        !g.AttestedAtUtc.HasValue)
                    {
                        ReportOrThrow("23514", "DEV09_PROVENANCE_FIELDS_INCOMPLETE",
                            "AuthorizedByReference requires complete supporting document metadata and QM attestation.");
                    }
                }
            }

            var gateEvRevKeys = new HashSet<(Guid, int)>();
            foreach (var ge in state.AuditAuthorizationGateEvents)
            {
                if (!gatesById.ContainsKey(ge.AuditAuthorizationGateId) || !auditsById.ContainsKey(ge.AuditId) || !usersById.ContainsKey(ge.ActorUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditAuthorizationGateEvent '{ge.Id}' has invalid FK.");
                if (string.Equals(ge.NewProvenanceStatus, AuditAuthorizationGatePolicy.ProvenanceExternallyVerified, StringComparison.Ordinal))
                    ReportOrThrow("23514", "DEV09_EXTERNALLY_VERIFIED_FORBIDDEN", "Gate event cannot record ExternallyVerified.");
                if (!gateEvRevKeys.Add((ge.AuditId, ge.RevisionNumber)))
                    ReportOrThrow("23505", "DUPLICATE_GATE_EVENT_REV", $"Duplicate gate event revision {ge.RevisionNumber} for audit '{ge.AuditId}'.");
            }

            // Official Audit Reports
            var reportAuditIds = new HashSet<Guid>();
            var reportNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rpt in state.OfficialAuditReports)
            {
                if (!auditsById.ContainsKey(rpt.AuditId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"OfficialAuditReport '{rpt.Id}' references missing Audit '{rpt.AuditId}'.");
                if (!reportAuditIds.Add(rpt.AuditId))
                    ReportOrThrow("23505", "DUPLICATE_OFFICIAL_REPORT", $"Duplicate OfficialAuditReport for audit '{rpt.AuditId}'.");
                if (!string.IsNullOrWhiteSpace(rpt.ReportNumber) && !reportNumbers.Add(rpt.ReportNumber.Trim()))
                    ReportOrThrow("23505", "DUPLICATE_REPORT_NUMBER", $"Duplicate ReportNumber '{rpt.ReportNumber}'.");
                if (rpt.ChecklistId.HasValue && !checklistsById.ContainsKey(rpt.ChecklistId.Value))
                    ReportOrThrow("23503", "AUDIT_CHECKLIST_FK_MISSING", $"OfficialAuditReport '{rpt.Id}' references missing InstitutionalChecklist '{rpt.ChecklistId}'.");

                if (string.Equals(rpt.ReportStatus, "Finalized", StringComparison.Ordinal))
                {
                    var gate = state.AuditAuthorizationGates.FirstOrDefault(g => g.AuditId == rpt.AuditId);
                    if (gate == null || !string.Equals(gate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusAuthorized, StringComparison.Ordinal))
                    {
                        ReportOrThrow("23514", "DEV08_FINALIZATION_REQUIRES_AUTHORIZED_GATE",
                            $"Cannot finalize OfficialAuditReport for audit '{rpt.AuditId}' while authorization gate is not AuthorizedByReference.");
                    }

                    ValidateFinalizedReportSnapshot(rpt, auditsById, checklistsById, ReportOrThrow);
                }
            }

            // Audits Closed gate rule
            foreach (var a in state.Audits)
            {
                if (string.Equals(a.CurrentStatus, "Closed", StringComparison.Ordinal))
                {
                    var gate = state.AuditAuthorizationGates.FirstOrDefault(g => g.AuditId == a.Id);
                    if (gate != null &&
                        (string.Equals(gate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusPending, StringComparison.Ordinal) ||
                         string.Equals(gate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusDiagnostic, StringComparison.Ordinal)))
                    {
                        ReportOrThrow("23514", "DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE",
                            $"Cannot close Audit '{a.Id}' when AuditAuthorizationGate is '{gate.AuthorizationStatus}'.");
                    }
                }
            }

            // UnitSubmissionRequests, Revisions, Attachments, ScanEvents, Events (Phase 2B)
            var subIdemKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var req in state.UnitSubmissionRequests)
            {
                if (!auditsById.TryGetValue(req.AuditId, out var audit) ||
                    !unitsById.TryGetValue(req.OrganizationalUnitId, out var uObj) ||
                    !usersById.ContainsKey(req.CreatedByUserId))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"UnitSubmissionRequest '{req.Id}' has invalid FK.");
                    continue;
                }
                if (!string.Equals(uObj.Code, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(req.UnitCode, QualityManagerAuthorizationGuard.V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    ReportOrThrow("23514", "P2B_HEALTH_CENTER_UNIT_REQUIRED",
                        "Submission requests are strictly restricted to pilot unit HEALTH_CENTER in V1.");
                }
                if (audit.OrganizationalUnitId != req.OrganizationalUnitId)
                {
                    ReportOrThrow("23514", "P2B_AUDIT_UNIT_MISMATCH",
                        $"Audit '{req.AuditId}' does not belong to HEALTH_CENTER unit '{req.OrganizationalUnitId}'.");
                }
                if (!ValidSubmissionRequestStatuses.Contains(req.Status))
                {
                    ReportOrThrow("23514", "P2B_INVALID_SUBMISSION_STATUS", $"Invalid submission status '{req.Status}'.");
                }
                if (!string.IsNullOrEmpty(req.IdempotencyKey) && !subIdemKeys.Add(req.IdempotencyKey))
                {
                    ReportOrThrow("23505", SubmissionErrorCodes.ConcurrencyConflict, $"Duplicate submission request idempotency key '{req.IdempotencyKey}'.");
                }
            }

            var revNumKeys = new HashSet<(Guid, int)>();
            var revSubmitKeys = new HashSet<(Guid, string)>();
            foreach (var rev in state.UnitSubmissionRevisions)
            {
                if (!subReqsById.ContainsKey(rev.SubmissionRequestId) || !usersById.ContainsKey(rev.CreatedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"UnitSubmissionRevision '{rev.Id}' has invalid FK.");
                if (!revNumKeys.Add((rev.SubmissionRequestId, rev.RevisionNumber)))
                    ReportOrThrow("23505", "DUPLICATE_SUBMISSION_REVISION", $"Duplicate revision #{rev.RevisionNumber} for request '{rev.SubmissionRequestId}'.");
                if (!string.IsNullOrEmpty(rev.SubmitIdempotencyKey) && !revSubmitKeys.Add((rev.SubmissionRequestId, rev.SubmitIdempotencyKey)))
                    ReportOrThrow("23505", SubmissionErrorCodes.ConcurrencyConflict, $"Duplicate SubmitIdempotencyKey '{rev.SubmitIdempotencyKey}'.");
            }

            foreach (var att in state.UnitSubmissionAttachments)
            {
                if (!subReqsById.TryGetValue(att.SubmissionRequestId, out var req) ||
                    !subRevsById.ContainsKey(att.SubmissionRevisionId) ||
                    !usersById.ContainsKey(att.UploadedByUserId))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"UnitSubmissionAttachment '{att.Id}' has invalid FK.");
                    continue;
                }
                if (!ValidEvidenceScanStatuses.Contains(att.FileSecurityScanStatus))
                {
                    ReportOrThrow("23514", "P2B_INVALID_SCAN_STATUS", $"Invalid attachment scan status '{att.FileSecurityScanStatus}'.");
                }
                if (att.PromotedEvidenceVersionId.HasValue)
                {
                    if (att.IsRemoved || !string.Equals(att.FileSecurityScanStatus, FileSecurityScanStatuses.Passed, StringComparison.Ordinal))
                    {
                        ReportOrThrow("23514", "P2B_ATTACHMENT_PROMOTION_REQUIRES_PASSED_SCAN",
                            "Only non-removed attachments with Passed scan status may be promoted.");
                    }
                    if (!string.Equals(req.Status, SubmissionRequestStatuses.AcceptedForAuditReview, StringComparison.Ordinal))
                    {
                        ReportOrThrow("23514", "P2B_ATTACHMENT_PROMOTION_REQUIRES_ACCEPTANCE",
                            "Attachment promotion requires AcceptedForAuditReview submission status.");
                    }
                    if (!att.PromotedEvidenceDocumentId.HasValue || !att.PromotedByUserId.HasValue || !att.PromotedAtUtc.HasValue)
                    {
                        ReportOrThrow("23514", "P2B_ATTACHMENT_PROMOTION_INCOMPLETE",
                            "Promotion requires document, version, actor, and timestamp provenance.");
                    }
                }
            }

            var subScanCorrs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var se in state.UnitSubmissionAttachmentScanEvents)
            {
                if (!subAttsById.TryGetValue(se.AttachmentId, out var att))
                {
                    ReportOrThrow("23503", "FK_VIOLATION", $"UnitSubmissionAttachmentScanEvent '{se.Id}' references missing Attachment '{se.AttachmentId}'.");
                    continue;
                }
                if (!subScanCorrs.Add(se.ScanReportCorrelationId.Trim()))
                    ReportOrThrow("23505", "DUPLICATE_SCAN_CORRELATION", $"Duplicate submission attachment scan correlation '{se.ScanReportCorrelationId}'.");
                if (!string.Equals(se.ScannedFileSha256, att.Sha256Hash, StringComparison.OrdinalIgnoreCase))
                    ReportOrThrow("23514", "P2B_SCANNER_HASH_MISMATCH", "Attachment scan event SHA-256 mismatch.");
            }

            var subEvIdem = new HashSet<(Guid, string, string)>();
            foreach (var ev in state.UnitSubmissionEvents)
            {
                if (!subReqsById.ContainsKey(ev.SubmissionRequestId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"UnitSubmissionEvent '{ev.Id}' references missing SubmissionRequest '{ev.SubmissionRequestId}'.");
                if (!string.IsNullOrEmpty(ev.IdempotencyKey) &&
                    !subEvIdem.Add((ev.SubmissionRequestId, ev.EventType, ev.IdempotencyKey)))
                {
                    ReportOrThrow("23505", "DUPLICATE_SUBMISSION_EVENT", $"Duplicate UnitSubmissionEvent idempotency key '{ev.IdempotencyKey}'.");
                }
            }

            // Checklist catalog / links / ownership / composite uniqueness / unified closure
            ValidateInstitutionalChecklistStructure(
                state,
                auditsById,
                usersById,
                docsById,
                versById,
                findingsById,
                checklistsById,
                domainsById,
                questionsById,
                instEvItemsById,
                ReportOrThrow);
            ValidateAiAdvisoryStructure(
                state,
                auditsById,
                usersById,
                reqsById,
                versById,
                docsById,
                findingsById,
                aiRunsById,
                aiDraftsById,
                ReportOrThrow);
        }

        private static void ValidateAiAdvisoryStructure(
            JsonIsoStateSnapshot state,
            Dictionary<Guid, Audit> auditsById,
            Dictionary<Guid, User> usersById,
            Dictionary<Guid, IsoRequirement> reqsById,
            Dictionary<Guid, EvidenceVersion> versById,
            Dictionary<Guid, EvidenceDocument> docsById,
            Dictionary<Guid, AuditFinding> findingsById,
            Dictionary<Guid, AiAnalysisRun> aiRunsById,
            Dictionary<Guid, AiFindingDraft> aiDraftsById,
            Action<string, string, string, string?> reportOrThrow)
        {
            // A. ai_analysis_runs
            var runSessions = new HashSet<string>(StringComparer.Ordinal);
            var runAuditNumbers = new HashSet<(Guid AuditId, int RunNumber)>();
            foreach (var run in state.AiAnalysisRuns)
            {
                if (!auditsById.ContainsKey(run.AuditId) || !usersById.ContainsKey(run.RequestedByUserId))
                {
                    reportOrThrow("23503", "AI_RUN_FK_VIOLATION",
                        $"AiAnalysisRun '{run.Id}' references nonexistent Audit '{run.AuditId}' or User '{run.RequestedByUserId}'.", null);
                }

                if (run.SessionId is null)
                {
                    reportOrThrow("23502", "AI_RUN_SESSION_ID_NULL",
                        $"AiAnalysisRun '{run.Id}' cannot have null SessionId.", "nn_ai_analysis_runs_session_id");
                }
                else if (!runSessions.Add(run.SessionId))
                {
                    reportOrThrow("23505", "AI_RUN_DUPLICATE_SESSION_ID",
                        $"Duplicate AiAnalysisRun.SessionId '{run.SessionId}'.", "uq_ai_analysis_runs_session_id");
                }

                if (!runAuditNumbers.Add((run.AuditId, run.RunNumber)))
                {
                    reportOrThrow("23505", "AI_RUN_DUPLICATE_AUDIT_RUN_NUMBER",
                        $"Duplicate AiAnalysisRun (AuditId='{run.AuditId}', RunNumber={run.RunNumber}).", "uq_ai_analysis_runs_audit_run_num");
                }

                if (run.RunNumber < 1)
                {
                    reportOrThrow("23514", "AI_RUN_INVALID_RUN_NUMBER",
                        $"AiAnalysisRun '{run.Id}' must have RunNumber >= 1 (actual: {run.RunNumber}).", "chk_ai_analysis_runs_run_number");
                }

                if (!run.AdvisoryOnly)
                {
                    reportOrThrow("23514", "AI_RUN_ADVISORY_ONLY_REQUIRED",
                        $"AiAnalysisRun '{run.Id}' must have AdvisoryOnly = true.", "chk_ai_analysis_runs_advisory_only");
                }

                if (string.IsNullOrEmpty(run.ExecutionStatus) || !ValidAiExecutionStatuses.Contains(run.ExecutionStatus))
                {
                    reportOrThrow("23514", "AI_RUN_INVALID_STATUS",
                        $"AiAnalysisRun '{run.Id}' has invalid ExecutionStatus '{run.ExecutionStatus}'.", "chk_ai_analysis_runs_status");
                }

                if (run.AgentErrorsCount < 0 || run.FindingsCount < 0 || run.TracesCount < 0)
                {
                    reportOrThrow("23514", "AI_RUN_NEGATIVE_COUNT",
                        $"AiAnalysisRun '{run.Id}' cannot have negative counts (errors={run.AgentErrorsCount}, findings={run.FindingsCount}, traces={run.TracesCount}).",
                        "chk_ai_analysis_runs_counts");
                }

                if (run.DurationMs.HasValue && (double.IsNaN(run.DurationMs.Value) || run.DurationMs.Value < 0))
                {
                    reportOrThrow("23514", "AI_RUN_INVALID_DURATION",
                        $"AiAnalysisRun '{run.Id}' has invalid DurationMs '{run.DurationMs}'.", "chk_ai_analysis_runs_duration");
                }

                if (run.ScopeSnapshotSha256 != null && !Sha256Regex.IsMatch(run.ScopeSnapshotSha256))
                {
                    reportOrThrow("23514", "AI_RUN_INVALID_SCOPE_SHA256",
                        $"AiAnalysisRun '{run.Id}' has malformed ScopeSnapshotSha256 '{run.ScopeSnapshotSha256}'.", "chk_ai_analysis_runs_scope_sha256");
                }
            }

            // B. ai_analysis_run_evidence_versions
            var runEvPairs = new HashSet<(Guid RunId, Guid EvidenceVersionId)>();
            foreach (var revEv in state.AiAnalysisRunEvidenceVersions)
            {
                if (!aiRunsById.ContainsKey(revEv.RunId) ||
                    !versById.ContainsKey(revEv.EvidenceVersionId) ||
                    !docsById.ContainsKey(revEv.EvidenceDocumentId))
                {
                    reportOrThrow("23503", "AI_RUN_EVIDENCE_FK_VIOLATION",
                        $"AiAnalysisRunEvidenceVersion '{revEv.Id}' has invalid RunId, EvidenceVersionId, or EvidenceDocumentId FK.", null);
                }

                if (!runEvPairs.Add((revEv.RunId, revEv.EvidenceVersionId)))
                {
                    reportOrThrow("23505", "AI_RUN_EVIDENCE_DUPLICATE",
                        $"Duplicate AiAnalysisRunEvidenceVersion (RunId='{revEv.RunId}', EvidenceVersionId='{revEv.EvidenceVersionId}').",
                        "uq_ai_run_evidence_version");
                }

                if (revEv.VersionNumber < 1)
                {
                    reportOrThrow("23514", "AI_RUN_EVIDENCE_INVALID_VERSION",
                        $"AiAnalysisRunEvidenceVersion '{revEv.Id}' must have VersionNumber >= 1.", "chk_ai_run_ev_version_number");
                }

                if (string.IsNullOrEmpty(revEv.Sha256Hash) || !Sha256Regex.IsMatch(revEv.Sha256Hash))
                {
                    reportOrThrow("23514", "AI_RUN_EVIDENCE_INVALID_SHA256",
                        $"AiAnalysisRunEvidenceVersion '{revEv.Id}' has invalid Sha256Hash '{revEv.Sha256Hash}'.", "chk_ai_run_ev_sha256");
                }

                if (string.IsNullOrEmpty(revEv.TransmissionMode) || !ValidAiTransmissionModes.Contains(revEv.TransmissionMode))
                {
                    reportOrThrow("23514", "AI_RUN_EVIDENCE_INVALID_MODE",
                        $"AiAnalysisRunEvidenceVersion '{revEv.Id}' has invalid TransmissionMode '{revEv.TransmissionMode}'.", "chk_ai_run_ev_mode");
                }
            }

            // C. ai_finding_drafts
            var draftRunCriteria = new HashSet<(Guid RunId, string CriterionCode)>();
            foreach (var d in state.AiFindingDrafts)
            {
                if (!aiRunsById.ContainsKey(d.RunId) ||
                    !auditsById.ContainsKey(d.AuditId) ||
                    (d.IsoRequirementId.HasValue && !reqsById.ContainsKey(d.IsoRequirementId.Value)) ||
                    (d.QmDecidedByUserId.HasValue && !usersById.ContainsKey(d.QmDecidedByUserId.Value)) ||
                    (d.PromotedFindingId.HasValue && !findingsById.ContainsKey(d.PromotedFindingId.Value)))
                {
                    reportOrThrow("23503", "AI_DRAFT_FK_VIOLATION",
                        $"AiFindingDraft '{d.Id}' has invalid foreign key reference.", null);
                }

                if (d.CriterionCode is null)
                {
                    reportOrThrow("23502", "AI_DRAFT_CRITERION_CODE_NULL",
                        $"AiFindingDraft '{d.Id}' cannot have null CriterionCode.", "nn_ai_finding_draft_criterion_code");
                }
                else if (!draftRunCriteria.Add((d.RunId, d.CriterionCode)))
                {
                    reportOrThrow("23505", "AI_DRAFT_DUPLICATE_RUN_CRITERION",
                        $"Duplicate AiFindingDraft (RunId='{d.RunId}', CriterionCode='{d.CriterionCode}').",
                        "uq_ai_finding_draft_run_criterion");
                }

                if (!d.AdvisoryOnly)
                {
                    reportOrThrow("23514", "AI_DRAFT_ADVISORY_ONLY_REQUIRED",
                        $"AiFindingDraft '{d.Id}' must have AdvisoryOnly = true.", "chk_ai_finding_draft_advisory_only");
                }

                if (string.IsNullOrEmpty(d.ReviewState) || !ValidAiReviewStates.Contains(d.ReviewState))
                {
                    reportOrThrow("23514", "AI_DRAFT_INVALID_REVIEW_STATE",
                        $"AiFindingDraft '{d.Id}' has invalid ReviewState '{d.ReviewState}'.", "chk_ai_finding_draft_review_state");
                }
            }

            // D. ai_agent_traces
            var traceRunSeqs = new HashSet<(Guid RunId, int SequenceNumber)>();
            foreach (var tr in state.AiAgentTraces)
            {
                if (!aiRunsById.ContainsKey(tr.RunId) || !auditsById.ContainsKey(tr.AuditId))
                {
                    reportOrThrow("23503", "AI_TRACE_FK_VIOLATION",
                        $"AiAgentTrace '{tr.Id}' references nonexistent Run '{tr.RunId}' or Audit '{tr.AuditId}'.", null);
                }

                if (!traceRunSeqs.Add((tr.RunId, tr.SequenceNumber)))
                {
                    reportOrThrow("23505", "AI_TRACE_DUPLICATE_RUN_SEQ",
                        $"Duplicate AiAgentTrace (RunId='{tr.RunId}', SequenceNumber={tr.SequenceNumber}).", "uq_ai_agent_trace_run_seq");
                }

                if (tr.SequenceNumber < 1)
                {
                    reportOrThrow("23514", "AI_TRACE_INVALID_SEQUENCE",
                        $"AiAgentTrace '{tr.Id}' must have SequenceNumber >= 1.", "chk_ai_agent_trace_seq");
                }

                if (double.IsNaN(tr.ExecutionTimeMs) || tr.ExecutionTimeMs < 0)
                {
                    reportOrThrow("23514", "AI_TRACE_NEGATIVE_EXECUTION_TIME",
                        $"AiAgentTrace '{tr.Id}' cannot have negative ExecutionTimeMs '{tr.ExecutionTimeMs}'.", "chk_ai_agent_trace_exec_time");
                }
            }

            // E. ai_draft_review_decisions
            var decisionDraftSeqs = new HashSet<(Guid DraftId, int SequenceNumber)>();
            foreach (var rd in state.AiDraftReviewDecisions)
            {
                if (!aiDraftsById.ContainsKey(rd.DraftId) ||
                    !aiRunsById.ContainsKey(rd.RunId) ||
                    !auditsById.ContainsKey(rd.AuditId) ||
                    (rd.PromotedFindingId.HasValue && !findingsById.ContainsKey(rd.PromotedFindingId.Value)) ||
                    !usersById.ContainsKey(rd.DecidedByUserId))
                {
                    reportOrThrow("23503", "AI_DECISION_FK_VIOLATION",
                        $"AiDraftReviewDecision '{rd.Id}' has invalid foreign key reference.", null);
                }

                if (!decisionDraftSeqs.Add((rd.DraftId, rd.SequenceNumber)))
                {
                    reportOrThrow("23505", "AI_DECISION_DUPLICATE_DRAFT_SEQ",
                        $"Duplicate AiDraftReviewDecision (DraftId='{rd.DraftId}', SequenceNumber={rd.SequenceNumber}).",
                        "uq_ai_draft_decision_seq");
                }

                if (rd.SequenceNumber < 1)
                {
                    reportOrThrow("23514", "AI_DECISION_INVALID_SEQUENCE",
                        $"AiDraftReviewDecision '{rd.Id}' must have SequenceNumber >= 1.", "chk_ai_decision_seq");
                }

                if (string.IsNullOrEmpty(rd.DecisionAction) || !ValidAiDecisionActions.Contains(rd.DecisionAction))
                {
                    reportOrThrow("23514", "AI_DECISION_INVALID_ACTION",
                        $"AiDraftReviewDecision '{rd.Id}' has invalid DecisionAction '{rd.DecisionAction}'.", "chk_ai_decision_action");
                }

                if (rd.DecisionAction is not ("Accept" or "PromoteToFormalFinding") &&
                    string.IsNullOrWhiteSpace(rd.DecisionReason))
                {
                    reportOrThrow("23514", "AI_DECISION_REASON_REQUIRED",
                        $"AiDraftReviewDecision '{rd.Id}' action '{rd.DecisionAction}' requires a non-empty DecisionReason.",
                        "chk_ai_decision_reason_required");
                }

                if (rd.DecisionAction == "Override" && string.IsNullOrWhiteSpace(rd.QmSelectedCategory))
                {
                    reportOrThrow("23514", "AI_DECISION_OVERRIDE_CATEGORY_REQUIRED",
                        $"AiDraftReviewDecision '{rd.Id}' action 'Override' requires a non-empty QmSelectedCategory.",
                        "chk_ai_decision_override_category");
                }

                if (rd.DecisionAction == "EditAndAccept" && string.IsNullOrWhiteSpace(rd.EditedSummaryAr))
                {
                    reportOrThrow("23514", "AI_DECISION_EDIT_SUMMARY_REQUIRED",
                        $"AiDraftReviewDecision '{rd.Id}' action 'EditAndAccept' requires a non-empty EditedSummaryAr.",
                        "chk_ai_decision_edit_summary");
                }
            }
        }

        private static void ValidateStateTransitionsAndImmutability(JsonIsoStateSnapshot prev, JsonIsoStateSnapshot next)
        {
            ValidateAiHistoryTransitionsAndImmutability(prev, next);
            // 1. Append-only ledger tables: NO UPDATE or DELETE of existing rows
            AssertAppendOnly(prev.AuditAuthorizationGateEvents, next.AuditAuthorizationGateEvents, x => x.Id,
                "audit_authorization_gate_events", "DEV09_APPEND_ONLY_IMMUTABLE",
                (a, b) => a.AuditAuthorizationGateId == b.AuditAuthorizationGateId
                          && a.AuditId == b.AuditId
                          && a.RevisionNumber == b.RevisionNumber
                          && a.NewAuthorizationStatus == b.NewAuthorizationStatus
                          && a.NewProvenanceStatus == b.NewProvenanceStatus
                          && a.ChangeReason == b.ChangeReason);

            AssertAppendOnly(prev.EvidenceSecurityScanEvents, next.EvidenceSecurityScanEvents, x => x.Id,
                "evidence_security_scan_events", "EVIDENCE_SCAN_EVENT_IMMUTABLE",
                (a, b) => a.EvidenceVersionId == b.EvidenceVersionId
                          && a.ScanResult == b.ScanResult
                          && a.ScannedFileSha256 == b.ScannedFileSha256
                          && a.ScanReportCorrelationId == b.ScanReportCorrelationId
                          && a.ScannerNotes == b.ScannerNotes);

            AssertAppendOnly(prev.UnitSubmissionEvents, next.UnitSubmissionEvents, x => x.Id,
                "unit_submission_events", "P2B_APPEND_ONLY_IMMUTABLE",
                (a, b) => a.SubmissionRequestId == b.SubmissionRequestId
                          && a.EventType == b.EventType
                          && a.FromStatus == b.FromStatus
                          && a.ToStatus == b.ToStatus
                          && a.CommentText == b.CommentText);

            AssertAppendOnly(prev.UnitSubmissionAttachmentScanEvents, next.UnitSubmissionAttachmentScanEvents, x => x.Id,
                "unit_submission_attachment_scan_events", "P2B_APPEND_ONLY_IMMUTABLE",
                (a, b) => a.AttachmentId == b.AttachmentId
                          && a.ScanStatus == b.ScanStatus
                          && a.ScanReportCorrelationId == b.ScanReportCorrelationId
                          && a.Notes == b.Notes);

            // 2. EvidenceVersion immutability & authoritative scan triggers
            var prevVerMap = prev.EvidenceVersions.ToDictionary(x => x.Id);
            var prevEvScanIds = new HashSet<Guid>(prev.EvidenceSecurityScanEvents.Select(e => e.Id));
            foreach (var cur in next.EvidenceVersions)
            {
                if (!prevVerMap.TryGetValue(cur.Id, out var old))
                {
                    if (string.Equals(cur.FileSecurityScanStatus, FileSecurityScanStatuses.PendingScan, StringComparison.Ordinal) &&
                        cur.LifecycleStatus is "Revoked" or "Superseded")
                    {
                        throw new JsonStorageConstraintException("23514", "EVIDENCE_INVALID_INITIAL_LIFECYCLE",
                            $"New PendingScan EvidenceVersion '{cur.Id}' must start in Active lifecycle status, not '{cur.LifecycleStatus}'.");
                    }
                    continue;
                }

                if (!string.Equals(old.FileSecurityScanStatus, cur.FileSecurityScanStatus, StringComparison.Ordinal))
                {
                    var hasAuthoritativeEvent = next.EvidenceSecurityScanEvents.Any(e =>
                        !prevEvScanIds.Contains(e.Id) &&
                        e.EvidenceVersionId == cur.Id &&
                        string.Equals(e.ScanResult, cur.FileSecurityScanStatus, StringComparison.Ordinal) &&
                        string.Equals(e.ScanReportCorrelationId, cur.ScanReportCorrelationId, StringComparison.Ordinal));
                    if (!hasAuthoritativeEvent)
                    {
                        throw new JsonStorageConstraintException("42501", "EVIDENCE_DIRECT_SCAN_STATUS_UPDATE_FORBIDDEN",
                            $"Direct modification of EvidenceVersion '{cur.Id}' FileSecurityScanStatus without an authoritative scan event is forbidden.");
                    }
                }

                if (!string.Equals(old.Sha256Hash, cur.Sha256Hash, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(old.StoragePath, cur.StoragePath, StringComparison.Ordinal) ||
                    old.FileSizeBytes != cur.FileSizeBytes ||
                    !string.Equals(old.MimeType, cur.MimeType, StringComparison.Ordinal) ||
                    old.EvidenceDocumentId != cur.EvidenceDocumentId ||
                    old.VersionNumber != cur.VersionNumber ||
                    old.AuditId != cur.AuditId ||
                    old.UploadedByUserId != cur.UploadedByUserId ||
                    old.UploadedAtUtc != cur.UploadedAtUtc)
                {
                    throw new JsonStorageConstraintException("23514", "EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION",
                        $"Immutable EvidenceVersion '{cur.Id}' core file metadata cannot be modified.");
                }

                if (old.LifecycleStatus is "Superseded" or "Revoked")
                {
                    if (!string.Equals(old.LifecycleStatus, cur.LifecycleStatus, StringComparison.Ordinal) ||
                        old.SupersededByVersionId != cur.SupersededByVersionId)
                    {
                        throw new JsonStorageConstraintException("23514", "EVIDENCE_VERSION_ALREADY_SUPERSEDED_OR_REVOKED",
                            $"Terminal EvidenceVersion '{cur.Id}' status ({old.LifecycleStatus}) cannot be modified or reactivated.");
                    }
                }
            }

            // 3. OfficialAuditReport Finalized immutability + Audit unit/binding lock after finalization
            var prevRptMap = SafeToMap(prev.OfficialAuditReports, x => x.AuditId);
            var nextAuditMap = SafeToMap(next.Audits, x => x.Id);
            var prevAuditMap = SafeToMap(prev.Audits, x => x.Id);

            // Audit.InstitutionalChecklistId write-once immutability
            foreach (var curAudit in next.Audits)
            {
                if (prevAuditMap.TryGetValue(curAudit.Id, out var oldAudit) &&
                    oldAudit.InstitutionalChecklistId.HasValue &&
                    curAudit.InstitutionalChecklistId != oldAudit.InstitutionalChecklistId)
                {
                    throw new JsonStorageConstraintException("23514", "AUDIT_CHECKLIST_BINDING_IMMUTABLE",
                        $"Audit '{curAudit.Id}' InstitutionalChecklistId is immutable once bound ('{oldAudit.InstitutionalChecklistId}').");
                }
            }

            foreach (var curRpt in next.OfficialAuditReports)
            {
                if (!prevRptMap.TryGetValue(curRpt.AuditId, out var oldRpt)) continue;
                if (string.Equals(oldRpt.ReportStatus, "Finalized", StringComparison.Ordinal))
                {
                    if (!AreFinalizedReportsEqual(oldRpt, curRpt))
                    {
                        throw new JsonStorageConstraintException("23514", "P2A_FINALIZED_REPORT_IMMUTABLE",
                            $"Finalized OfficialAuditReport '{curRpt.ReportNumber}' is strictly immutable and cannot be altered or downgraded.");
                    }
                }
            }

            // Block changing Audit.OrganizationalUnitId or deleting finalized report after Finalized report exists
            foreach (var oldRpt in prev.OfficialAuditReports.Where(r => string.Equals(r.ReportStatus, "Finalized", StringComparison.Ordinal)))
            {
                if (!next.OfficialAuditReports.Any(r => r.Id == oldRpt.Id))
                {
                    throw new JsonStorageConstraintException("23514", "P2A_FINALIZED_REPORT_IMMUTABLE",
                        $"Finalized OfficialAuditReport '{oldRpt.Id}' cannot be deleted.");
                }
                if (prevAuditMap.TryGetValue(oldRpt.AuditId, out var oldAudit) &&
                    nextAuditMap.TryGetValue(oldRpt.AuditId, out var curAudit) &&
                    oldAudit.OrganizationalUnitId != curAudit.OrganizationalUnitId)
                {
                    throw new JsonStorageConstraintException("23514", "DEV09_AUDIT_UNIT_LOCKED_AFTER_FINALIZATION",
                        $"Audit '{oldAudit.Id}' OrganizationalUnitId cannot change after its OfficialAuditReport is Finalized.");
                }
            }

            var newAuditIds = new HashSet<Guid>();
            foreach (var curAudit in next.Audits)
            {
                if (!prevAuditMap.TryGetValue(curAudit.Id, out var oldAudit))
                {
                    if (string.Equals(curAudit.CurrentStatus, "Closed", StringComparison.Ordinal))
                    {
                        throw new JsonStorageConstraintException("23514", "DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE",
                            $"Cannot insert new Audit '{curAudit.Id}' directly with CurrentStatus 'Closed'; audits must be created as Draft/Ready and closed via ReadyForClosure with an AuthorizedByReference AuditAuthorizationGate.");
                    }
                    if (!string.Equals(curAudit.CurrentStatus, "Draft", StringComparison.Ordinal) &&
                        !string.Equals(curAudit.CurrentStatus, "Ready", StringComparison.Ordinal))
                    {
                        throw new JsonStorageConstraintException("23514", "INVALID_INITIAL_AUDIT_STATUS",
                            $"Cannot insert new Audit '{curAudit.Id}' with initial CurrentStatus '{curAudit.CurrentStatus}'; new audits must start in 'Draft' or 'Ready'.");
                    }
                    newAuditIds.Add(curAudit.Id);
                    continue;
                }

                if (!string.Equals(oldAudit.CurrentStatus, "Closed", StringComparison.Ordinal) &&
                    string.Equals(curAudit.CurrentStatus, "Closed", StringComparison.Ordinal))
                {
                    var gate = next.AuditAuthorizationGates.FirstOrDefault(g => g.AuditId == curAudit.Id);
                    if (gate == null || !string.Equals(gate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusAuthorized, StringComparison.Ordinal))
                    {
                        throw new JsonStorageConstraintException("23514", "DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE",
                            $"Cannot close Audit '{curAudit.Id}' without an AuthorizedByReference AuditAuthorizationGate.");
                    }
                }
            }

            if (newAuditIds.Count > 0)
            {
                var prevTransitionIds = new HashSet<Guid>(prev.WorkflowTransitions.Select(t => t.Id));
                var newAuditTransitionCount = new Dictionary<Guid, int>();
                foreach (var curTransition in next.WorkflowTransitions)
                {
                    if (!newAuditIds.Contains(curTransition.AuditId)) continue;

                    if (prevTransitionIds.Contains(curTransition.Id))
                    {
                        throw new JsonStorageConstraintException("23514", "INVALID_INITIAL_WORKFLOW_TRANSITION",
                            $"Cannot reassign existing WorkflowTransition '{curTransition.Id}' to new Audit '{curTransition.AuditId}'.");
                    }

                    newAuditTransitionCount.TryGetValue(curTransition.AuditId, out var count);
                    count++;
                    if (count > 1)
                    {
                        throw new JsonStorageConstraintException("23514", "INVALID_INITIAL_WORKFLOW_TRANSITION",
                            $"New Audit '{curTransition.AuditId}' cannot have more than one initial WorkflowTransition in its creation transaction.");
                    }
                    newAuditTransitionCount[curTransition.AuditId] = count;

                    var newAudit = nextAuditMap[curTransition.AuditId];
                    if (!string.Equals(curTransition.FromStatus, "None", StringComparison.Ordinal) ||
                        !string.Equals(curTransition.ToStatus, newAudit.CurrentStatus, StringComparison.Ordinal))
                    {
                        throw new JsonStorageConstraintException("23514", "INVALID_INITIAL_WORKFLOW_TRANSITION",
                            $"Initial WorkflowTransition '{curTransition.Id}' for new Audit '{curTransition.AuditId}' must have FromStatus='None' and ToStatus='{newAudit.CurrentStatus}'.");
                    }
                }
            }

            // 4. AuditAuthorizationGate: DiagnosticPreAuditOnly lock + Post-Finalization freeze
            var prevGateMap = prev.AuditAuthorizationGates.ToDictionary(x => x.AuditId);
            foreach (var curGate in next.AuditAuthorizationGates)
            {
                if (!prevGateMap.TryGetValue(curGate.AuditId, out var oldGate)) continue;

                if (string.Equals(oldGate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusDiagnostic, StringComparison.Ordinal) &&
                    string.Equals(curGate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusAuthorized, StringComparison.Ordinal))
                {
                    throw new JsonStorageConstraintException("23514", "DEV08_DIAGNOSTIC_GATE_LOCKED",
                        "DiagnosticPreAuditOnly gate cannot be promoted directly to AuthorizedByReference.");
                }

                if (prevRptMap.TryGetValue(curGate.AuditId, out var rpt) &&
                    string.Equals(rpt.ReportStatus, "Finalized", StringComparison.Ordinal))
                {
                    var gateChanged =
                        oldGate.AuthorizationStatus != curGate.AuthorizationStatus ||
                        oldGate.ProvenanceStatus != curGate.ProvenanceStatus ||
                        oldGate.ProgrammeReferenceCode != curGate.ProgrammeReferenceCode ||
                        oldGate.CycleLabel != curGate.CycleLabel ||
                        oldGate.ApplicableUnitCode != curGate.ApplicableUnitCode ||
                        oldGate.SourceDocumentId != curGate.SourceDocumentId ||
                        oldGate.Notes != curGate.Notes;
                    if (gateChanged)
                    {
                        throw new JsonStorageConstraintException("23514", "DEV09_GATE_FROZEN_AFTER_FINALIZATION",
                            $"AuditAuthorizationGate for audit '{curGate.AuditId}' is frozen after OfficialAuditReport finalization.");
                    }
                }
            }

            // 5. Phase 2B Submission Request / Revision / Attachment Triggers
            var nextReqMap = next.UnitSubmissionRequests.ToDictionary(x => x.Id);
            var prevReqMap = prev.UnitSubmissionRequests.ToDictionary(x => x.Id);

            if (prev.UnitSubmissionRequests.Any(oldReq => !nextReqMap.ContainsKey(oldReq.Id)))
            {
                throw new JsonStorageConstraintException("23514", "P2B_SUBMISSION_REQUEST_DELETE_FORBIDDEN",
                    "Submission requests cannot be deleted.");
            }
            foreach (var oldReq in prev.UnitSubmissionRequests)
            {
                if (!prevAuditMap.ContainsKey(oldReq.AuditId) && next.UnitSubmissionRequests.Any(r => r.Id == oldReq.Id))
                    continue;
            }
            foreach (var curReq in next.UnitSubmissionRequests)
            {
                if (!prevReqMap.TryGetValue(curReq.Id, out var oldReq))
                {
                    if (nextAuditMap.TryGetValue(curReq.AuditId, out var audit) &&
                        string.Equals(audit.CurrentStatus, "Closed", StringComparison.Ordinal))
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_AUDIT_CLOSED_FOR_SUBMISSION",
                            $"Cannot create submission request for Closed audit '{curReq.AuditId}'.");
                    }
                    if (!string.Equals(curReq.Status, SubmissionRequestStatuses.Requested, StringComparison.Ordinal))
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_INVALID_INITIAL_STATUS",
                            "New submission requests must start in Requested status.");
                    }
                }
                else
                {
                    if (oldReq.AuditId != curReq.AuditId ||
                        oldReq.OrganizationalUnitId != curReq.OrganizationalUnitId ||
                        oldReq.UnitCode != curReq.UnitCode ||
                        oldReq.CreatedByUserId != curReq.CreatedByUserId ||
                        oldReq.CreatedAtUtc != curReq.CreatedAtUtc)
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_SUBMISSION_REQUEST_IDENTITY_IMMUTABLE",
                            "Submission request audit, unit, and creator metadata cannot be modified.");
                    }

                    if (string.Equals(oldReq.Status, SubmissionRequestStatuses.AcceptedForAuditReview, StringComparison.Ordinal) &&
                        (oldReq.Status != curReq.Status || oldReq.AcceptedAtUtc != curReq.AcceptedAtUtc || oldReq.AcceptedByUserId != curReq.AcceptedByUserId))
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_ACCEPTED_SUBMISSION_IMMUTABLE",
                            "Accepted submission request cannot change status or acceptance metadata.");
                    }
                }
            }

            var nextRevMap = next.UnitSubmissionRevisions.ToDictionary(x => x.Id);
            if (prev.UnitSubmissionRevisions.Any(oldRev => !nextRevMap.ContainsKey(oldRev.Id)))
            {
                throw new JsonStorageConstraintException("23514", "P2B_SUBMISSION_REVISION_DELETE_FORBIDDEN",
                    "Submission revisions cannot be deleted.");
            }
            var prevRevMap = prev.UnitSubmissionRevisions.ToDictionary(x => x.Id);
            foreach (var curRev in next.UnitSubmissionRevisions)
            {
                if (!prevRevMap.TryGetValue(curRev.Id, out var oldRev)) continue;
                if (!string.Equals(oldRev.Status, SubmissionRevisionStatuses.Draft, StringComparison.Ordinal) || oldRev.SubmittedAtUtc.HasValue)
                {
                    if (oldRev.ExecutiveSummary != curRev.ExecutiveSummary ||
                        oldRev.ActivitiesCompleted != curRev.ActivitiesCompleted ||
                        oldRev.ChallengesAndRisks != curRev.ChallengesAndRisks ||
                        oldRev.CorrectiveActionsSummary != curRev.CorrectiveActionsSummary ||
                        oldRev.AdditionalNotes != curRev.AdditionalNotes ||
                        oldRev.ResponsePayloadJson != curRev.ResponsePayloadJson ||
                        oldRev.PackageSha256 != curRev.PackageSha256 ||
                        oldRev.SubmittedByUserId != curRev.SubmittedByUserId ||
                        oldRev.SubmittedAtUtc != curRev.SubmittedAtUtc ||
                        oldRev.SubmitIdempotencyKey != curRev.SubmitIdempotencyKey)
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_SUBMITTED_REVISION_IMMUTABLE",
                            $"Submitted revision #{oldRev.RevisionNumber} cannot modify content or submission metadata.");
                    }
                }
            }

            var nextAttMap = next.UnitSubmissionAttachments.ToDictionary(x => x.Id);
            if (prev.UnitSubmissionAttachments.Any(a => !nextAttMap.ContainsKey(a.Id)))
            {
                throw new JsonStorageConstraintException("23514", "P2B_ATTACHMENT_DELETE_FORBIDDEN",
                    "Submission attachments cannot be physically deleted.");
            }
            var prevAttMap = prev.UnitSubmissionAttachments.ToDictionary(x => x.Id);
            var prevAttScanIds = new HashSet<Guid>(prev.UnitSubmissionAttachmentScanEvents.Select(e => e.Id));
            foreach (var curAtt in next.UnitSubmissionAttachments)
            {
                if (!prevAttMap.TryGetValue(curAtt.Id, out var oldAtt)) continue;
                if (!string.Equals(oldAtt.FileSecurityScanStatus, curAtt.FileSecurityScanStatus, StringComparison.Ordinal))
                {
                    var hasAuthoritativeAttEvent = next.UnitSubmissionAttachmentScanEvents.Any(e =>
                        !prevAttScanIds.Contains(e.Id) &&
                        e.AttachmentId == curAtt.Id &&
                        string.Equals(e.ScanStatus, curAtt.FileSecurityScanStatus, StringComparison.Ordinal) &&
                        string.Equals(e.ScanReportCorrelationId, curAtt.ScanReportCorrelationId, StringComparison.Ordinal));
                    if (!hasAuthoritativeAttEvent)
                    {
                        throw new JsonStorageConstraintException("42501", "P2B_DIRECT_ATTACHMENT_SCAN_UPDATE_FORBIDDEN",
                            $"Direct modification of UnitSubmissionAttachment '{curAtt.Id}' FileSecurityScanStatus without an authoritative scan event is forbidden.");
                    }
                }
                if (oldAtt.IsRemoved != curAtt.IsRemoved)
                {
                    if (oldAtt.IsRemoved || !curAtt.IsRemoved)
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_ATTACHMENT_REMOVAL_IRREVERSIBLE",
                            "Removed attachments cannot be restored.");
                    }
                    if (prevRevMap.TryGetValue(oldAtt.SubmissionRevisionId, out var rev) &&
                        (!string.Equals(rev.Status, SubmissionRevisionStatuses.Draft, StringComparison.Ordinal) || rev.SubmittedAtUtc.HasValue))
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_ATTACHMENT_REMOVAL_LOCKED",
                            "Attachments cannot be removed after revision submission.");
                    }
                }
                if ((oldAtt.PromotedEvidenceDocumentId != curAtt.PromotedEvidenceDocumentId ||
                     oldAtt.PromotedEvidenceVersionId != curAtt.PromotedEvidenceVersionId) &&
                    oldAtt.PromotedEvidenceVersionId.HasValue)
                {
                    throw new JsonStorageConstraintException("23514", "P2B_ATTACHMENT_ALREADY_PROMOTED",
                        $"Attachment '{oldAtt.Id}' has already been promoted to official evidence.");
                }
            }

            // 6. HealthCenterRepAssignments & ROLE_HEALTH_CENTER_REP deletion / immutability guards
            var nextHcRepMap = next.HealthCenterRepAssignments.ToDictionary(x => x.Id);
            foreach (var oldHc in prev.HealthCenterRepAssignments)
            {
                if (!nextHcRepMap.TryGetValue(oldHc.Id, out var curHc))
                {
                    throw new JsonStorageConstraintException("23514", "P2B_HC_REP_HISTORY_DELETE_FORBIDDEN",
                        "Historical HealthCenterRepAssignment records cannot be deleted.");
                }
                if (oldHc.AssignmentStatus is "Replaced" or "Revoked")
                {
                    if (oldHc.AssignmentStatus != curHc.AssignmentStatus ||
                        oldHc.UserId != curHc.UserId ||
                        oldHc.Reason != curHc.Reason ||
                        oldHc.TerminationReason != curHc.TerminationReason ||
                        oldHc.EffectiveToUtc != curHc.EffectiveToUtc)
                    {
                        throw new JsonStorageConstraintException("23514", "P2B_HC_REP_HISTORY_IMMUTABLE",
                            $"Completed HealthCenterRepAssignment '{oldHc.Id}' ({oldHc.AssignmentStatus}) cannot be modified.");
                    }
                }
            }

            var nextRoleIds = new HashSet<Guid>(next.UserRoleAssignments.Select(r => r.Id));
            foreach (var oldRole in prev.UserRoleAssignments)
            {
                if (string.Equals(oldRole.RoleName, CallerAccessContext.HealthCenterRepRole, StringComparison.Ordinal) &&
                    !nextRoleIds.Contains(oldRole.Id))
                {
                    throw new JsonStorageConstraintException("23514", "P2B_HC_REP_ROLE_DELETE_FORBIDDEN",
                        "ROLE_HEALTH_CENTER_REP assignment history must be revoked via RevokedAtUtc, never deleted.");
                }
            }

            // 6. Stage 2 V2-02: Institutional Catalogue Immutability, Supersession, Finalized-Input Freeze & Closed-Audit Freeze
            ValidateCatalogueImmutability(prev, next);
            ValidateFinalizedAndClosedAuditFreeze(prev, next, prevRptMap, prevAuditMap);
        }

        private static Dictionary<TKey, T> SafeToMap<T, TKey>(IReadOnlyList<T> items, Func<T, TKey> keySelector)
            where TKey : notnull
        {
            var map = new Dictionary<TKey, T>(items.Count);
            foreach (var item in items)
            {
                map.TryAdd(keySelector(item), item);
            }
            return map;
        }

        private static bool AreFinalizedReportsEqual(OfficialAuditReport a, OfficialAuditReport b)
        {
            return string.Equals(a.ReportStatus, b.ReportStatus, StringComparison.Ordinal) &&
                   string.Equals(a.ReportNumber, b.ReportNumber, StringComparison.Ordinal) &&
                   string.Equals(a.AuditType, b.AuditType, StringComparison.Ordinal) &&
                   string.Equals(a.ComplianceLevelAr, b.ComplianceLevelAr, StringComparison.Ordinal) &&
                   string.Equals(a.ComplianceLevelEn, b.ComplianceLevelEn, StringComparison.Ordinal) &&
                   string.Equals(a.InstitutionalRatingAr, b.InstitutionalRatingAr, StringComparison.Ordinal) &&
                   string.Equals(a.InstitutionalRatingEn, b.InstitutionalRatingEn, StringComparison.Ordinal) &&
                   a.ChecklistId == b.ChecklistId &&
                   string.Equals(a.ChecklistVersion, b.ChecklistVersion, StringComparison.Ordinal) &&
                   a.CompliancePercentage == b.CompliancePercentage &&
                   string.Equals(a.RiskLevelAr, b.RiskLevelAr, StringComparison.Ordinal) &&
                   string.Equals(a.RiskLevelEn, b.RiskLevelEn, StringComparison.Ordinal) &&
                   string.Equals(a.ConclusionSummaryAr, b.ConclusionSummaryAr, StringComparison.Ordinal) &&
                   string.Equals(a.ConclusionSummaryEn, b.ConclusionSummaryEn, StringComparison.Ordinal) &&
                   string.Equals(a.AuditorSignOffName, b.AuditorSignOffName, StringComparison.Ordinal) &&
                   string.Equals(a.TeamLeadSignOffName, b.TeamLeadSignOffName, StringComparison.Ordinal) &&
                   string.Equals(a.EntityRepresentativeSignOffName, b.EntityRepresentativeSignOffName, StringComparison.Ordinal) &&
                   a.FinalizedByUserId == b.FinalizedByUserId &&
                   a.FinalizedAtUtc == b.FinalizedAtUtc &&
                   string.Equals(a.ContentSha256, b.ContentSha256, StringComparison.Ordinal) &&
                   string.Equals(a.SnapshotPayloadJson, b.SnapshotPayloadJson, StringComparison.Ordinal) &&
                   a.AuthorizationGateId == b.AuthorizationGateId &&
                   string.Equals(a.AuthorizationStatusSnapshot, b.AuthorizationStatusSnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationProvenanceSnapshot, b.AuthorizationProvenanceSnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationRefSnapshot, b.AuthorizationRefSnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationCycleSnapshot, b.AuthorizationCycleSnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationUnitSnapshot, b.AuthorizationUnitSnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationIssuingAuthoritySnapshot, b.AuthorizationIssuingAuthoritySnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationDocTitleSnapshot, b.AuthorizationDocTitleSnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationSourceDocIdSnapshot, b.AuthorizationSourceDocIdSnapshot, StringComparison.Ordinal) &&
                   string.Equals(a.AuthorizationSourceSha256Snapshot, b.AuthorizationSourceSha256Snapshot, StringComparison.Ordinal) &&
                   a.AuthorizationAttestedAtSnapshot == b.AuthorizationAttestedAtSnapshot;
        }

        private static void ValidateFinalizedReportSnapshot(
            OfficialAuditReport rpt,
            IReadOnlyDictionary<Guid, Audit> auditsById,
            IReadOnlyDictionary<Guid, InstitutionalChecklist> checklistsById,
            Action<string, string, string, string?> reportOrThrow)
        {
            if (string.IsNullOrWhiteSpace(rpt.SnapshotPayloadJson))
            {
                reportOrThrow("23514", "FINALIZED_REPORT_SNAPSHOT_MISSING",
                    $"Finalized OfficialAuditReport '{rpt.Id}' is missing SnapshotPayloadJson.", null);
                return;
            }

            if (!TryExtractFinalizedReportAppendix(
                    rpt.SnapshotPayloadJson,
                    out var hasAppendixProperty,
                    out var isAppendixNull,
                    out var snapshotChecklistId,
                    out var snapshotChecklistVersion,
                    out var parseError))
            {
                reportOrThrow("23514", "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                    $"Finalized OfficialAuditReport '{rpt.Id}' SnapshotPayloadJson invalid: {parseError}", null);
                return;
            }

            var owningAuditBound = auditsById.TryGetValue(rpt.AuditId, out var owningAudit) && owningAudit.InstitutionalChecklistId.HasValue;

            if (owningAuditBound && !rpt.ChecklistId.HasValue)
            {
                reportOrThrow("23514", "FINALIZED_REPORT_METADATA_MISMATCH",
                    $"Finalized OfficialAuditReport '{rpt.Id}' is missing ChecklistId for checklist-bound Audit '{owningAudit!.Id}'.", null);
            }

            if (owningAuditBound && rpt.ChecklistId.HasValue && rpt.ChecklistId != owningAudit!.InstitutionalChecklistId)
            {
                reportOrThrow("23514", "FINALIZED_REPORT_METADATA_MISMATCH",
                    $"Finalized OfficialAuditReport '{rpt.Id}' ChecklistId '{rpt.ChecklistId}' disagrees with Audit binding '{owningAudit.InstitutionalChecklistId}'.", null);
            }

            if (!hasAppendixProperty || isAppendixNull)
            {
                // Absent or null checklistAppendix is only permitted when both report and owning audit are genuinely unbound
                if (rpt.ChecklistId.HasValue || !string.IsNullOrEmpty(rpt.ChecklistVersion) || owningAuditBound)
                {
                    reportOrThrow("23514", "FINALIZED_REPORT_METADATA_MISMATCH",
                        $"Finalized OfficialAuditReport '{rpt.Id}' expects checklistAppendix for bound checklist '{rpt.ChecklistId ?? owningAudit?.InstitutionalChecklistId}'.", null);
                }
            }
            else
            {
                if (rpt.ChecklistId != snapshotChecklistId ||
                    !string.Equals(rpt.ChecklistVersion, snapshotChecklistVersion, StringComparison.Ordinal))
                {
                    reportOrThrow("23514", "FINALIZED_REPORT_METADATA_MISMATCH",
                        $"Finalized OfficialAuditReport '{rpt.Id}' checklist metadata ({rpt.ChecklistId}, '{rpt.ChecklistVersion}') disagrees with SnapshotPayloadJson ({snapshotChecklistId}, '{snapshotChecklistVersion}').", null);
                }
            }

            if (rpt.ChecklistId.HasValue &&
                checklistsById.TryGetValue(rpt.ChecklistId.Value, out var chk) &&
                !string.Equals(rpt.ChecklistVersion, chk.Version, StringComparison.Ordinal))
            {
                reportOrThrow("23514", "CHECKLIST_VERSION_MISMATCH",
                    $"OfficialAuditReport '{rpt.Id}' ChecklistVersion '{rpt.ChecklistVersion}' disagrees with InstitutionalChecklist '{chk.Id}' Version '{chk.Version}'.", null);
            }
        }

        private static bool TryExtractFinalizedReportAppendix(
            string snapshotPayloadJson,
            out bool hasAppendixProperty,
            out bool isAppendixNull,
            out Guid? snapshotChecklistId,
            out string? snapshotChecklistVersion,
            out string? errorReason)
        {
            hasAppendixProperty = false;
            isAppendixNull = false;
            snapshotChecklistId = null;
            snapshotChecklistVersion = null;
            errorReason = null;

            if (string.IsNullOrWhiteSpace(snapshotPayloadJson))
            {
                errorReason = "SnapshotPayloadJson is empty.";
                return false;
            }

            try
            {
                using var doc = JsonDocument.Parse(snapshotPayloadJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    errorReason = "Root JSON value must be an object.";
                    return false;
                }

                if (!TryGetPropertyIgnoreCase(doc.RootElement, "checklistAppendix", out var appendixEl))
                {
                    hasAppendixProperty = false;
                    return true;
                }

                hasAppendixProperty = true;
                if (appendixEl.ValueKind == JsonValueKind.Null)
                {
                    isAppendixNull = true;
                    return true;
                }

                if (appendixEl.ValueKind != JsonValueKind.Object)
                {
                    errorReason = $"checklistAppendix must be an object or null, found {appendixEl.ValueKind}.";
                    return false;
                }

                if (!TryGetPropertyIgnoreCase(appendixEl, "checklistId", out var idEl) ||
                    idEl.ValueKind != JsonValueKind.String ||
                    !Guid.TryParse(idEl.GetString(), out var parsedId) ||
                    parsedId == Guid.Empty)
                {
                    errorReason = "checklistAppendix.checklistId must be a valid non-empty GUID string.";
                    return false;
                }

                if (!TryGetPropertyIgnoreCase(appendixEl, "checklistVersion", out var verEl) ||
                    verEl.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(verEl.GetString()))
                {
                    errorReason = "checklistAppendix.checklistVersion must be a non-empty string.";
                    return false;
                }

                snapshotChecklistId = parsedId;
                snapshotChecklistVersion = verEl.GetString();
                return true;
            }
            catch (JsonException ex)
            {
                errorReason = ex.Message;
                return false;
            }
        }

        private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }

        private static void ValidateInstitutionalChecklistStructure(
            JsonIsoStateSnapshot state,
            IReadOnlyDictionary<Guid, Audit> auditsById,
            IReadOnlyDictionary<Guid, User> usersById,
            IReadOnlyDictionary<Guid, EvidenceDocument> docsById,
            IReadOnlyDictionary<Guid, EvidenceVersion> versById,
            IReadOnlyDictionary<Guid, AuditFinding> findingsById,
            IReadOnlyDictionary<Guid, InstitutionalChecklist> checklistsById,
            IReadOnlyDictionary<Guid, InstitutionalAuditDomain> domainsById,
            IReadOnlyDictionary<Guid, InstitutionalChecklistQuestion> questionsById,
            IReadOnlyDictionary<Guid, InstitutionalRequiredEvidenceItem> instEvItemsById,
            Action<string, string, string, string?> reportOrThrow)
        {
            if (state.InstitutionalChecklists.Count(c => c.IsActive) > 1)
            {
                reportOrThrow("23514", "MULTIPLE_ACTIVE_CHECKLISTS",
                    "At most one InstitutionalChecklist may have IsActive == true.", null);
            }

            // Composite Uniqueness (9 adopted semantic invariants)
            var chkCodeVer = new HashSet<(string, string)>();
            foreach (var c in state.InstitutionalChecklists)
            {
                if (!chkCodeVer.Add((c.ChecklistCode, c.Version)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate InstitutionalChecklist (ChecklistCode='{c.ChecklistCode}', Version='{c.Version}').", "uq_institutional_checklists_code_version");
            }

            var domCodeKeys = new HashSet<(Guid, string)>();
            foreach (var d in state.InstitutionalAuditDomains)
            {
                if (!checklistsById.ContainsKey(d.ChecklistId))
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"InstitutionalAuditDomain '{d.Id}' references missing InstitutionalChecklist '{d.ChecklistId}'.", null);
                if (!domCodeKeys.Add((d.ChecklistId, d.DomainCode)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate InstitutionalAuditDomain (ChecklistId='{d.ChecklistId}', DomainCode='{d.DomainCode}').", "uq_institutional_domains_checklist_code");
            }

            var qCodeKeys = new HashSet<(Guid, string)>();
            foreach (var q in state.InstitutionalChecklistQuestions)
            {
                if (!domainsById.ContainsKey(q.DomainId))
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"InstitutionalChecklistQuestion '{q.Id}' references missing InstitutionalAuditDomain '{q.DomainId}'.", null);
                if (!qCodeKeys.Add((q.DomainId, q.QuestionCode)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate InstitutionalChecklistQuestion (DomainId='{q.DomainId}', QuestionCode='{q.QuestionCode}').", "uq_institutional_questions_domain_code");
            }

            var evCodeKeys = new HashSet<(Guid, string)>();
            foreach (var e in state.InstitutionalRequiredEvidenceItems)
            {
                if (!domainsById.ContainsKey(e.DomainId))
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"InstitutionalRequiredEvidenceItem '{e.Id}' references missing InstitutionalAuditDomain '{e.DomainId}'.", null);
                if (!evCodeKeys.Add((e.DomainId, e.EvidenceCode)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate InstitutionalRequiredEvidenceItem (DomainId='{e.DomainId}', EvidenceCode='{e.EvidenceCode}').", "uq_institutional_evidence_domain_code");
            }

            var qEvPairKeys = new HashSet<(Guid, Guid)>();
            foreach (var l in state.InstitutionalQuestionRequiredEvidences)
            {
                if (!qEvPairKeys.Add((l.QuestionId, l.RequiredEvidenceItemId)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate InstitutionalQuestionRequiredEvidence (QuestionId='{l.QuestionId}', RequiredEvidenceItemId='{l.RequiredEvidenceItemId}').", "uq_institutional_q_ev_pair");

                if (!questionsById.TryGetValue(l.QuestionId, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var qDom) ||
                    !instEvItemsById.TryGetValue(l.RequiredEvidenceItemId, out var ev) ||
                    !domainsById.TryGetValue(ev.DomainId, out var evDom))
                {
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"InstitutionalQuestionRequiredEvidence '{l.Id}' references missing question, evidence item, or domain.", null);
                    continue;
                }

                if (qDom.ChecklistId != evDom.ChecklistId)
                {
                    reportOrThrow("23514", "CHECKLIST_CROSS_VERSION_ARTIFACT",
                        $"InstitutionalQuestionRequiredEvidence '{l.Id}' links question from checklist '{qDom.ChecklistId}' to evidence item from checklist '{evDom.ChecklistId}'.", null);
                }
            }

            // Unified per-audit checklist closure tracking
            var auditBoundChecklist = new Dictionary<Guid, Guid>();
            void RecordAuditChecklist(Guid auditId, Guid checklistId, string source)
            {
                if (!auditBoundChecklist.TryGetValue(auditId, out var existing))
                {
                    auditBoundChecklist[auditId] = checklistId;
                }
                else if (existing != checklistId)
                {
                    reportOrThrow("23514", "CHECKLIST_CROSS_VERSION_ARTIFACT",
                        $"Audit '{auditId}' has conflicting checklist binding '{existing}' vs '{checklistId}' from {source}.", null);
                }
            }

            foreach (var a in state.Audits)
            {
                if (a.InstitutionalChecklistId.HasValue)
                {
                    RecordAuditChecklist(a.Id, a.InstitutionalChecklistId.Value, "Audit.InstitutionalChecklistId");
                }
            }

            foreach (var rpt in state.OfficialAuditReports)
            {
                if (string.Equals(rpt.ReportStatus, "Finalized", StringComparison.Ordinal))
                {
                    if (rpt.ChecklistId.HasValue)
                    {
                        RecordAuditChecklist(rpt.AuditId, rpt.ChecklistId.Value, "Finalized OfficialAuditReport.ChecklistId");
                    }
                    if (TryExtractFinalizedReportAppendix(rpt.SnapshotPayloadJson, out _, out _, out var snapId, out _, out _) && snapId.HasValue)
                    {
                        RecordAuditChecklist(rpt.AuditId, snapId.Value, "Finalized SnapshotPayloadJson.ChecklistAppendix");
                    }
                }
            }

            var assessKeys = new HashSet<(Guid, Guid)>();
            foreach (var a in state.AuditChecklistAssessments)
            {
                if (!auditsById.ContainsKey(a.AuditId))
                    reportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistAssessment '{a.Id}' references missing Audit '{a.AuditId}'.", null);
                if (!assessKeys.Add((a.AuditId, a.QuestionId)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate AuditChecklistAssessment (AuditId='{a.AuditId}', QuestionId='{a.QuestionId}').", "uq_audit_checklist_assessments_audit_question");

                if (!checklistsById.TryGetValue(a.ChecklistId, out var chk) ||
                    !questionsById.TryGetValue(a.QuestionId, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var dom))
                {
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"AuditChecklistAssessment '{a.Id}' references missing checklist, question, or domain.", null);
                    continue;
                }

                if (!string.Equals(a.ChecklistVersion, chk.Version, StringComparison.Ordinal))
                {
                    reportOrThrow("23514", "CHECKLIST_VERSION_MISMATCH",
                        $"AuditChecklistAssessment '{a.Id}' ChecklistVersion '{a.ChecklistVersion}' does not match Checklist '{chk.Id}' Version '{chk.Version}'.", null);
                }

                if (dom.ChecklistId != a.ChecklistId)
                {
                    reportOrThrow("23514", "CHECKLIST_CROSS_VERSION_ARTIFACT",
                        $"AuditChecklistAssessment '{a.Id}' ChecklistId '{a.ChecklistId}' disagrees with Question '{q.Id}' Domain ChecklistId '{dom.ChecklistId}'.", null);
                }

                RecordAuditChecklist(a.AuditId, a.ChecklistId, "AuditChecklistAssessment");
            }

            var obsKeys = new HashSet<(Guid, Guid)>();
            foreach (var o in state.AuditChecklistEvidenceSlotObservations)
            {
                if (!auditsById.ContainsKey(o.AuditId))
                    reportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistEvidenceSlotObservation '{o.Id}' references missing Audit '{o.AuditId}'.", null);
                if (!obsKeys.Add((o.AuditId, o.RequiredEvidenceItemId)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate AuditChecklistEvidenceSlotObservation (AuditId='{o.AuditId}', RequiredEvidenceItemId='{o.RequiredEvidenceItemId}').", "uq_audit_evidence_slot_obs_audit_item");

                if (!instEvItemsById.TryGetValue(o.RequiredEvidenceItemId, out var ev) ||
                    !domainsById.TryGetValue(ev.DomainId, out var dom))
                {
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"AuditChecklistEvidenceSlotObservation '{o.Id}' references missing RequiredEvidenceItem or Domain.", null);
                    continue;
                }

                RecordAuditChecklist(o.AuditId, dom.ChecklistId, "AuditChecklistEvidenceSlotObservation");
            }

            var activeEvLinkKeys = new HashSet<(Guid, Guid, Guid)>();
            foreach (var l in state.AuditChecklistEvidenceLinks)
            {
                if (!auditsById.ContainsKey(l.AuditId) || !docsById.ContainsKey(l.EvidenceDocumentId) || !versById.ContainsKey(l.EvidenceVersionId))
                    reportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistEvidenceLink '{l.Id}' references missing Audit, Document, or Version.", null);

                if (l.IsActive && !activeEvLinkKeys.Add((l.AuditId, l.RequiredEvidenceItemId, l.EvidenceVersionId)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate active AuditChecklistEvidenceLink (AuditId='{l.AuditId}', ItemId='{l.RequiredEvidenceItemId}', VersionId='{l.EvidenceVersionId}').", "uq_audit_evidence_links_active");

                if (!instEvItemsById.TryGetValue(l.RequiredEvidenceItemId, out var ev) ||
                    !domainsById.TryGetValue(ev.DomainId, out var dom))
                {
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"AuditChecklistEvidenceLink '{l.Id}' references missing RequiredEvidenceItem or Domain.", null);
                    continue;
                }

                RecordAuditChecklist(l.AuditId, dom.ChecklistId, "AuditChecklistEvidenceLink");
            }

            var findingLinkKeys = new HashSet<(Guid, Guid, Guid)>();
            foreach (var fl in state.AuditChecklistFindingLinks)
            {
                if (!auditsById.ContainsKey(fl.AuditId))
                    reportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistFindingLink '{fl.Id}' references missing Audit '{fl.AuditId}'.", null);
                if (!findingLinkKeys.Add((fl.AuditId, fl.QuestionId, fl.AuditFindingId)))
                    reportOrThrow("23505", "DUPLICATE_COMPOSITE_KEY", $"Duplicate AuditChecklistFindingLink (AuditId='{fl.AuditId}', QuestionId='{fl.QuestionId}', FindingId='{fl.AuditFindingId}').", "uq_audit_finding_links_triple");

                if (!findingsById.TryGetValue(fl.AuditFindingId, out var finding))
                {
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"AuditChecklistFindingLink '{fl.Id}' references missing AuditFinding '{fl.AuditFindingId}'.", null);
                    continue;
                }

                if (finding.AuditId != fl.AuditId)
                {
                    reportOrThrow("23514", "CHECKLIST_CROSS_VERSION_ARTIFACT",
                        $"AuditChecklistFindingLink '{fl.Id}' AuditId '{fl.AuditId}' differs from AuditFinding.AuditId '{finding.AuditId}'.", null);
                }

                if (!questionsById.TryGetValue(fl.QuestionId, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var dom))
                {
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"AuditChecklistFindingLink '{fl.Id}' references missing Question or Domain.", null);
                    continue;
                }

                RecordAuditChecklist(fl.AuditId, dom.ChecklistId, "AuditChecklistFindingLink");
            }

            foreach (var f in state.AuditFindings)
            {
                if (!f.ChecklistQuestionId.HasValue) continue;
                if (!questionsById.TryGetValue(f.ChecklistQuestionId.Value, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var dom))
                {
                    reportOrThrow("23503", "CHECKLIST_CHILD_MISSING", $"AuditFinding '{f.Id}' ChecklistQuestionId '{f.ChecklistQuestionId}' references missing Question or Domain.", null);
                    continue;
                }

                RecordAuditChecklist(f.AuditId, dom.ChecklistId, "AuditFinding.ChecklistQuestionId");
            }

            foreach (var rec in state.OfficialAuditReportRecommendations)
            {
                if (!auditsById.ContainsKey(rec.AuditId) || !usersById.ContainsKey(rec.CreatedByUserId))
                    reportOrThrow("23503", "FK_VIOLATION", $"OfficialAuditReportRecommendation '{rec.Id}' has invalid FK.", null);
            }
        }

        private static void ValidateCatalogueImmutability(JsonIsoStateSnapshot prev, JsonIsoStateSnapshot next)
        {
            var prevDomainsById = SafeToMap(prev.InstitutionalAuditDomains, d => d.Id);
            var prevQuestionsById = SafeToMap(prev.InstitutionalChecklistQuestions, q => q.Id);
            var prevEvItemsById = SafeToMap(prev.InstitutionalRequiredEvidenceItems, e => e.Id);

            // Identify all protected checklists in prev (Approved OR referenced by audits/artifacts/finalized reports)
            var protectedChecklistIds = new HashSet<Guid>(
                prev.InstitutionalChecklists
                    .Where(c => string.Equals(c.Status, "Approved", StringComparison.Ordinal))
                    .Select(c => c.Id));

            foreach (var a in prev.Audits)
            {
                if (a.InstitutionalChecklistId.HasValue) protectedChecklistIds.Add(a.InstitutionalChecklistId.Value);
            }
            foreach (var a in prev.AuditChecklistAssessments) protectedChecklistIds.Add(a.ChecklistId);
            foreach (var o in prev.AuditChecklistEvidenceSlotObservations)
            {
                if (prevEvItemsById.TryGetValue(o.RequiredEvidenceItemId, out var ev) && prevDomainsById.TryGetValue(ev.DomainId, out var d))
                    protectedChecklistIds.Add(d.ChecklistId);
            }
            foreach (var l in prev.AuditChecklistEvidenceLinks)
            {
                if (prevEvItemsById.TryGetValue(l.RequiredEvidenceItemId, out var ev) && prevDomainsById.TryGetValue(ev.DomainId, out var d))
                    protectedChecklistIds.Add(d.ChecklistId);
            }
            foreach (var fl in prev.AuditChecklistFindingLinks)
            {
                if (prevQuestionsById.TryGetValue(fl.QuestionId, out var q) && prevDomainsById.TryGetValue(q.DomainId, out var d))
                    protectedChecklistIds.Add(d.ChecklistId);
            }
            foreach (var f in prev.AuditFindings)
            {
                if (f.ChecklistQuestionId.HasValue && prevQuestionsById.TryGetValue(f.ChecklistQuestionId.Value, out var q) && prevDomainsById.TryGetValue(q.DomainId, out var d))
                    protectedChecklistIds.Add(d.ChecklistId);
            }
            foreach (var rpt in prev.OfficialAuditReports)
            {
                if (string.Equals(rpt.ReportStatus, "Finalized", StringComparison.Ordinal) && rpt.ChecklistId.HasValue)
                    protectedChecklistIds.Add(rpt.ChecklistId.Value);
            }

            if (protectedChecklistIds.Count == 0 && prev.InstitutionalChecklists.Count == 0)
            {
                return;
            }

            var prevChecklistMap = SafeToMap(prev.InstitutionalChecklists, c => c.Id);
            var nextChecklistMap = SafeToMap(next.InstitutionalChecklists, c => c.Id);

            foreach (var oldChk in prev.InstitutionalChecklists)
            {
                if (!protectedChecklistIds.Contains(oldChk.Id)) continue;

                if (!nextChecklistMap.TryGetValue(oldChk.Id, out var curChk))
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"Protected InstitutionalChecklist '{oldChk.Id}' ({oldChk.ChecklistCode} v{oldChk.Version}) cannot be deleted.");
                }

                bool contentChanged =
                    !string.Equals(oldChk.ChecklistCode, curChk.ChecklistCode, StringComparison.Ordinal) ||
                    !string.Equals(oldChk.Version, curChk.Version, StringComparison.Ordinal) ||
                    !string.Equals(oldChk.TitleAr, curChk.TitleAr, StringComparison.Ordinal) ||
                    !string.Equals(oldChk.TitleEn, curChk.TitleEn, StringComparison.Ordinal) ||
                    !string.Equals(oldChk.SourceDocumentName, curChk.SourceDocumentName, StringComparison.Ordinal) ||
                    !string.Equals(oldChk.SourceFormCode, curChk.SourceFormCode, StringComparison.Ordinal) ||
                    !string.Equals(oldChk.SourceSha256, curChk.SourceSha256, StringComparison.Ordinal) ||
                    !string.Equals(oldChk.Status, curChk.Status, StringComparison.Ordinal) ||
                    oldChk.PublishedAtUtc != curChk.PublishedAtUtc ||
                    oldChk.CreatedAtUtc != curChk.CreatedAtUtc;

                if (contentChanged)
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"Protected InstitutionalChecklist '{oldChk.Id}' metadata/content is immutable.");
                }

                if (oldChk.IsActive != curChk.IsActive)
                {
                    if (!oldChk.IsActive && curChk.IsActive)
                    {
                        throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                            $"Protected InstitutionalChecklist '{oldChk.Id}' cannot be reactivated directly.");
                    }

                    // IsActive: true -> false only allowed as atomic supersession by a new Approved active checklist of same ChecklistCode
                    var replacement = next.InstitutionalChecklists.FirstOrDefault(c =>
                        c.Id != oldChk.Id &&
                        c.IsActive &&
                        string.Equals(c.Status, "Approved", StringComparison.Ordinal) &&
                        string.Equals(c.ChecklistCode, oldChk.ChecklistCode, StringComparison.Ordinal) &&
                        (!prevChecklistMap.TryGetValue(c.Id, out var prevRepl) || !prevRepl.IsActive));

                    if (replacement == null || next.InstitutionalChecklists.Count(c => c.IsActive) > 1)
                    {
                        throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                            $"Protected InstitutionalChecklist '{oldChk.Id}' can only be deactivated as part of an atomic supersession to a new Approved active version.");
                    }
                }
            }

            // Protect existing child domains, questions, evidence items, and question-evidence links + block adding new children under protected checklists
            var nextDomainsById = SafeToMap(next.InstitutionalAuditDomains, d => d.Id);
            foreach (var oldDom in prev.InstitutionalAuditDomains)
            {
                if (!protectedChecklistIds.Contains(oldDom.ChecklistId)) continue;
                if (!nextDomainsById.TryGetValue(oldDom.Id, out var curDom) ||
                    curDom.ChecklistId != oldDom.ChecklistId ||
                    !string.Equals(curDom.DomainCode, oldDom.DomainCode, StringComparison.Ordinal) ||
                    !string.Equals(curDom.DomainScope, oldDom.DomainScope, StringComparison.Ordinal) ||
                    !string.Equals(curDom.ApplicableUnitCode, oldDom.ApplicableUnitCode, StringComparison.Ordinal) ||
                    curDom.SequenceOrder != oldDom.SequenceOrder ||
                    !string.Equals(curDom.TitleAr, oldDom.TitleAr, StringComparison.Ordinal) ||
                    !string.Equals(curDom.TitleEn, oldDom.TitleEn, StringComparison.Ordinal) ||
                    !string.Equals(curDom.OfficialSourceSection, oldDom.OfficialSourceSection, StringComparison.Ordinal))
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"InstitutionalAuditDomain '{oldDom.Id}' belongs to a protected checklist and is immutable.");
                }
            }
            foreach (var curDom in next.InstitutionalAuditDomains)
            {
                if (!prevDomainsById.ContainsKey(curDom.Id) && protectedChecklistIds.Contains(curDom.ChecklistId))
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"Cannot add new InstitutionalAuditDomain '{curDom.Id}' under protected checklist '{curDom.ChecklistId}'.");
                }
            }

            var nextQuestionsById = SafeToMap(next.InstitutionalChecklistQuestions, q => q.Id);
            foreach (var oldQ in prev.InstitutionalChecklistQuestions)
            {
                if (!prevDomainsById.TryGetValue(oldQ.DomainId, out var oldDom) || !protectedChecklistIds.Contains(oldDom.ChecklistId)) continue;
                if (!nextQuestionsById.TryGetValue(oldQ.Id, out var curQ) ||
                    curQ.DomainId != oldQ.DomainId ||
                    !string.Equals(curQ.QuestionCode, oldQ.QuestionCode, StringComparison.Ordinal) ||
                    curQ.SequenceInDomain != oldQ.SequenceInDomain ||
                    curQ.SequenceGlobal != oldQ.SequenceGlobal ||
                    !string.Equals(curQ.QuestionTextAr, oldQ.QuestionTextAr, StringComparison.Ordinal) ||
                    !string.Equals(curQ.QuestionTextEn, oldQ.QuestionTextEn, StringComparison.Ordinal) ||
                    !string.Equals(curQ.IsoClauseHint, oldQ.IsoClauseHint, StringComparison.Ordinal) ||
                    curQ.IsMandatory != oldQ.IsMandatory)
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"InstitutionalChecklistQuestion '{oldQ.Id}' belongs to a protected checklist and is immutable.");
                }
            }
            foreach (var curQ in next.InstitutionalChecklistQuestions)
            {
                if (!prevQuestionsById.ContainsKey(curQ.Id) &&
                    nextDomainsById.TryGetValue(curQ.DomainId, out var curDom) &&
                    protectedChecklistIds.Contains(curDom.ChecklistId))
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"Cannot add new InstitutionalChecklistQuestion '{curQ.Id}' under protected checklist '{curDom.ChecklistId}'.");
                }
            }

            var nextEvItemsById = SafeToMap(next.InstitutionalRequiredEvidenceItems, e => e.Id);
            foreach (var oldEv in prev.InstitutionalRequiredEvidenceItems)
            {
                if (!prevDomainsById.TryGetValue(oldEv.DomainId, out var oldDom) || !protectedChecklistIds.Contains(oldDom.ChecklistId)) continue;
                if (!nextEvItemsById.TryGetValue(oldEv.Id, out var curEv) ||
                    curEv.DomainId != oldEv.DomainId ||
                    !string.Equals(curEv.EvidenceCode, oldEv.EvidenceCode, StringComparison.Ordinal) ||
                    curEv.SequenceInDomain != oldEv.SequenceInDomain ||
                    !string.Equals(curEv.EvidenceNameAr, oldEv.EvidenceNameAr, StringComparison.Ordinal) ||
                    !string.Equals(curEv.EvidenceNameEn, oldEv.EvidenceNameEn, StringComparison.Ordinal) ||
                    !string.Equals(curEv.IsoClauseHint, oldEv.IsoClauseHint, StringComparison.Ordinal))
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"InstitutionalRequiredEvidenceItem '{oldEv.Id}' belongs to a protected checklist and is immutable.");
                }
            }
            foreach (var curEv in next.InstitutionalRequiredEvidenceItems)
            {
                if (!prevEvItemsById.ContainsKey(curEv.Id) &&
                    nextDomainsById.TryGetValue(curEv.DomainId, out var curDom) &&
                    protectedChecklistIds.Contains(curDom.ChecklistId))
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"Cannot add new InstitutionalRequiredEvidenceItem '{curEv.Id}' under protected checklist '{curDom.ChecklistId}'.");
                }
            }

            var prevLinksById = SafeToMap(prev.InstitutionalQuestionRequiredEvidences, l => l.Id);
            var nextLinksById = SafeToMap(next.InstitutionalQuestionRequiredEvidences, l => l.Id);
            foreach (var oldLink in prev.InstitutionalQuestionRequiredEvidences)
            {
                if (!prevQuestionsById.TryGetValue(oldLink.QuestionId, out var oldQ) ||
                    !prevDomainsById.TryGetValue(oldQ.DomainId, out var oldDom) ||
                    !protectedChecklistIds.Contains(oldDom.ChecklistId))
                    continue;

                if (!nextLinksById.TryGetValue(oldLink.Id, out var curLink) ||
                    curLink.QuestionId != oldLink.QuestionId ||
                    curLink.RequiredEvidenceItemId != oldLink.RequiredEvidenceItemId ||
                    curLink.DisplayOrder != oldLink.DisplayOrder)
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"InstitutionalQuestionRequiredEvidence '{oldLink.Id}' belongs to a protected checklist and is immutable.");
                }
            }
            foreach (var curLink in next.InstitutionalQuestionRequiredEvidences)
            {
                if (!prevLinksById.ContainsKey(curLink.Id) &&
                    nextQuestionsById.TryGetValue(curLink.QuestionId, out var curQ) &&
                    nextDomainsById.TryGetValue(curQ.DomainId, out var curDom) &&
                    protectedChecklistIds.Contains(curDom.ChecklistId))
                {
                    throw new JsonStorageConstraintException("23514", "CATALOGUE_IMMUTABLE_OR_REFERENCED",
                        $"Cannot add new InstitutionalQuestionRequiredEvidence '{curLink.Id}' under protected checklist '{curDom.ChecklistId}'.");
                }
            }
        }

        private static void ValidateFinalizedAndClosedAuditFreeze(
            JsonIsoStateSnapshot prev,
            JsonIsoStateSnapshot next,
            IReadOnlyDictionary<Guid, OfficialAuditReport> prevRptMap,
            IReadOnlyDictionary<Guid, Audit> prevAuditMap)
        {
            var finalizedAuditIds = new HashSet<Guid>(
                prevRptMap.Values
                    .Where(r => string.Equals(r.ReportStatus, "Finalized", StringComparison.Ordinal))
                    .Select(r => r.AuditId));

            var closedAuditIds = new HashSet<Guid>(
                prevAuditMap.Values
                    .Where(a => string.Equals(a.CurrentStatus, "Closed", StringComparison.Ordinal))
                    .Select(a => a.Id));

            foreach (var curAudit in next.Audits)
            {
                if (string.Equals(curAudit.CurrentStatus, "Closed", StringComparison.Ordinal))
                {
                    closedAuditIds.Add(curAudit.Id);
                }
            }

            var prevTransitionById = SafeToMap(prev.WorkflowTransitions, t => t.Id);
            var nextAuditById = SafeToMap(next.Audits, a => a.Id);

            if (finalizedAuditIds.Count == 0 && closedAuditIds.Count == 0)
            {
                return;
            }

            FreezeAuditScopedCollection(
                prev.AuditChecklistAssessments,
                next.AuditChecklistAssessments,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.ChecklistId == b.ChecklistId &&
                          string.Equals(a.ChecklistVersion, b.ChecklistVersion, StringComparison.Ordinal) &&
                          a.QuestionId == b.QuestionId &&
                          string.Equals(a.AssessmentStatus, b.AssessmentStatus, StringComparison.Ordinal) &&
                          string.Equals(a.AuditorObservation, b.AuditorObservation, StringComparison.Ordinal) &&
                          a.AssessedByUserId == b.AssessedByUserId &&
                          a.AssessedAtUtc == b.AssessedAtUtc &&
                          string.Equals(a.HumanVerificationStatus, b.HumanVerificationStatus, StringComparison.Ordinal) &&
                          a.UpdatedAtUtc == b.UpdatedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditChecklistAssessments);

            FreezeAuditScopedCollection(
                prev.AuditChecklistEvidenceSlotObservations,
                next.AuditChecklistEvidenceSlotObservations,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.RequiredEvidenceItemId == b.RequiredEvidenceItemId &&
                          string.Equals(a.SlotCondition, b.SlotCondition, StringComparison.Ordinal) &&
                          string.Equals(a.ObservationNote, b.ObservationNote, StringComparison.Ordinal) &&
                          a.UpdatedByUserId == b.UpdatedByUserId &&
                          a.UpdatedAtUtc == b.UpdatedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditChecklistEvidenceSlotObservations);

            FreezeAuditScopedCollection(
                prev.AuditChecklistEvidenceLinks,
                next.AuditChecklistEvidenceLinks,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.RequiredEvidenceItemId == b.RequiredEvidenceItemId &&
                          a.EvidenceDocumentId == b.EvidenceDocumentId &&
                          a.EvidenceVersionId == b.EvidenceVersionId &&
                          string.Equals(a.ObservationNote, b.ObservationNote, StringComparison.Ordinal) &&
                          a.IsActive == b.IsActive &&
                          a.LinkedByUserId == b.LinkedByUserId &&
                          a.LinkedAtUtc == b.LinkedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditChecklistEvidenceLinks);

            FreezeAuditScopedCollection(
                prev.AuditChecklistFindingLinks,
                next.AuditChecklistFindingLinks,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.QuestionId == b.QuestionId &&
                          a.AuditFindingId == b.AuditFindingId &&
                          string.Equals(a.Notes, b.Notes, StringComparison.Ordinal) &&
                          a.LinkedByUserId == b.LinkedByUserId &&
                          a.LinkedAtUtc == b.LinkedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditChecklistFindingLinks);

            FreezeAuditScopedCollection(
                prev.AuditFindings,
                next.AuditFindings,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.IsoRequirementId == b.IsoRequirementId &&
                          a.ChecklistQuestionId == b.ChecklistQuestionId &&
                          string.Equals(a.FindingType, b.FindingType, StringComparison.Ordinal) &&
                          string.Equals(a.Description, b.Description, StringComparison.Ordinal) &&
                          a.LoggedByUserId == b.LoggedByUserId &&
                          a.LoggedAtUtc == b.LoggedAtUtc &&
                          string.Equals(a.Status, b.Status, StringComparison.Ordinal) &&
                          a.ResponseDueDate == b.ResponseDueDate &&
                          string.Equals(a.CorrectiveActionResponse, b.CorrectiveActionResponse, StringComparison.Ordinal) &&
                          a.ResponseSubmittedBy == b.ResponseSubmittedBy &&
                          a.ResponseSubmittedAtUtc == b.ResponseSubmittedAtUtc &&
                          a.ClosedByUserId == b.ClosedByUserId &&
                          a.ClosedAtUtc == b.ClosedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditFindings);

            FreezeAuditScopedCollection(
                prev.OfficialAuditReportRecommendations,
                next.OfficialAuditReportRecommendations,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.ChecklistQuestionId == b.ChecklistQuestionId &&
                          string.Equals(a.RecommendationAr, b.RecommendationAr, StringComparison.Ordinal) &&
                          string.Equals(a.RecommendationEn, b.RecommendationEn, StringComparison.Ordinal) &&
                          string.Equals(a.ActionTypeAr, b.ActionTypeAr, StringComparison.Ordinal) &&
                          string.Equals(a.ActionTypeEn, b.ActionTypeEn, StringComparison.Ordinal) &&
                          string.Equals(a.ResponsibleAr, b.ResponsibleAr, StringComparison.Ordinal) &&
                          string.Equals(a.ResponsibleEn, b.ResponsibleEn, StringComparison.Ordinal) &&
                          string.Equals(a.Timeline, b.Timeline, StringComparison.Ordinal) &&
                          string.Equals(a.Provenance, b.Provenance, StringComparison.Ordinal) &&
                          a.IsActive == b.IsActive &&
                          a.CreatedByUserId == b.CreatedByUserId &&
                          a.CreatedAtUtc == b.CreatedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.OfficialAuditReportRecommendations);

            // Freeze AuditAuthorizationGate (all 21 scalar fields) for Finalized and Closed audits
            FreezeAuditScopedCollection(
                prev.AuditAuthorizationGates,
                next.AuditAuthorizationGates,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          string.Equals(a.AuthorizationStatus, b.AuthorizationStatus, StringComparison.Ordinal) &&
                          string.Equals(a.ProgrammeReferenceCode, b.ProgrammeReferenceCode, StringComparison.Ordinal) &&
                          string.Equals(a.CycleLabel, b.CycleLabel, StringComparison.Ordinal) &&
                          string.Equals(a.Notes, b.Notes, StringComparison.Ordinal) &&
                          string.Equals(a.HistoricalReferenceCode, b.HistoricalReferenceCode, StringComparison.Ordinal) &&
                          a.AuthorizedByUserId == b.AuthorizedByUserId &&
                          a.AuthorizedAtUtc == b.AuthorizedAtUtc &&
                          string.Equals(a.IssuingAuthority, b.IssuingAuthority, StringComparison.Ordinal) &&
                          string.Equals(a.DocumentTitle, b.DocumentTitle, StringComparison.Ordinal) &&
                          a.IssueDate == b.IssueDate &&
                          string.Equals(a.ApplicableUnitCode, b.ApplicableUnitCode, StringComparison.Ordinal) &&
                          string.Equals(a.SourceDocumentId, b.SourceDocumentId, StringComparison.Ordinal) &&
                          string.Equals(a.SourceDocumentSha256, b.SourceDocumentSha256, StringComparison.Ordinal) &&
                          string.Equals(a.ProvenanceStatus, b.ProvenanceStatus, StringComparison.Ordinal) &&
                          a.AttestedByUserId == b.AttestedByUserId &&
                          a.AttestedAtUtc == b.AttestedAtUtc &&
                          string.Equals(a.AttestationStatement, b.AttestationStatement, StringComparison.Ordinal) &&
                          a.RevisionNumber == b.RevisionNumber &&
                          a.UpdatedAtUtc == b.UpdatedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditAuthorizationGates,
                auditId => finalizedAuditIds.Contains(auditId)
                    ? "DEV09_GATE_FROZEN_AFTER_FINALIZATION"
                    : "AUDIT_CLOSED_CHECKLIST_IMMUTABLE");

            // Additional audit-scoped report contributors queried by AuditReportService.AssembleReportAsync
            FreezeAuditScopedCollection(
                prev.AuditScopeClassifications,
                next.AuditScopeClassifications,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.IsoRequirementId == b.IsoRequirementId &&
                          string.Equals(a.RequirementCode, b.RequirementCode, StringComparison.Ordinal) &&
                          string.Equals(a.ApplicabilityStatus, b.ApplicabilityStatus, StringComparison.Ordinal) &&
                          string.Equals(a.NonApplicabilityJustification, b.NonApplicabilityJustification, StringComparison.Ordinal) &&
                          a.ClassifiedByUserId == b.ClassifiedByUserId &&
                          a.ClassifiedAtUtc == b.ClassifiedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditScopeClassifications);

            FreezeAuditScopedCollection(
                prev.AuditScopeSnapshots,
                next.AuditScopeSnapshots,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.IsoStandardId == b.IsoStandardId &&
                          string.Equals(a.CatalogSha256Fingerprint, b.CatalogSha256Fingerprint, StringComparison.Ordinal) &&
                          string.Equals(a.ScopeSnapshotSha256, b.ScopeSnapshotSha256, StringComparison.Ordinal) &&
                          a.TotalRequirementsCount == b.TotalRequirementsCount &&
                          a.ApplicableCount == b.ApplicableCount &&
                          a.NotApplicableCount == b.NotApplicableCount &&
                          string.Equals(a.SnapshotPayloadJson, b.SnapshotPayloadJson, StringComparison.Ordinal) &&
                          string.Equals(a.RatificationNotes, b.RatificationNotes, StringComparison.Ordinal) &&
                          a.RatifiedByUserId == b.RatifiedByUserId &&
                          a.RatifiedAtUtc == b.RatifiedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditScopeSnapshots);

            FreezeAuditScopedCollection(
                prev.AuditScopeExemptions,
                next.AuditScopeExemptions,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          string.Equals(a.DecreeReference, b.DecreeReference, StringComparison.Ordinal) &&
                          string.Equals(a.Justification, b.Justification, StringComparison.Ordinal) &&
                          a.AuthorizedByUserId == b.AuthorizedByUserId &&
                          a.AuthorizedAtUtc == b.AuthorizedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AuditScopeExemptions);

            FreezeAuditScopedCollection(
                prev.EvidenceRequirementMappings,
                next.EvidenceRequirementMappings,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.IsoRequirementId == b.IsoRequirementId &&
                          a.EvidenceVersionId == b.EvidenceVersionId &&
                          string.Equals(a.SufficiencyStatus, b.SufficiencyStatus, StringComparison.Ordinal) &&
                          string.Equals(a.MappingOperationalStatus, b.MappingOperationalStatus, StringComparison.Ordinal) &&
                          string.Equals(a.StatusReason, b.StatusReason, StringComparison.Ordinal) &&
                          a.IsActive == b.IsActive &&
                          a.ReviewedByUserId == b.ReviewedByUserId &&
                          a.ReviewedAtUtc == b.ReviewedAtUtc &&
                          string.Equals(a.AuditorComments, b.AuditorComments, StringComparison.Ordinal) &&
                          a.CreatedAtUtc == b.CreatedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.EvidenceRequirementMappings);

            FreezeAuditScopedCollection(
                prev.QualityPolicyAuditLinks,
                next.QualityPolicyAuditLinks,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.QualityPolicyId == b.QualityPolicyId &&
                          a.QualityPolicyVersionId == b.QualityPolicyVersionId &&
                          string.Equals(a.Notes, b.Notes, StringComparison.Ordinal) &&
                          a.IsActive == b.IsActive &&
                          a.LinkedByUserId == b.LinkedByUserId &&
                          a.LinkedAtUtc == b.LinkedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.QualityPolicyAuditLinks);

            FreezeAuditScopedCollection(
                prev.EvidenceVersions.Where(v => v.AuditId.HasValue).ToList(),
                next.EvidenceVersions.Where(v => v.AuditId.HasValue).ToList(),
                x => x.AuditId!.Value,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.EvidenceDocumentId == b.EvidenceDocumentId &&
                          a.VersionNumber == b.VersionNumber &&
                          string.Equals(a.Sha256Hash, b.Sha256Hash, StringComparison.Ordinal) &&
                          string.Equals(a.StoragePath, b.StoragePath, StringComparison.Ordinal) &&
                          a.FileSizeBytes == b.FileSizeBytes &&
                          string.Equals(a.MimeType, b.MimeType, StringComparison.Ordinal) &&
                          a.UploadedByUserId == b.UploadedByUserId &&
                          a.UploadedAtUtc == b.UploadedAtUtc &&
                          string.Equals(a.RevisionReason, b.RevisionReason, StringComparison.Ordinal) &&
                          string.Equals(a.TechnicalValidationStatus, b.TechnicalValidationStatus, StringComparison.Ordinal) &&
                          string.Equals(a.FileSecurityScanStatus, b.FileSecurityScanStatus, StringComparison.Ordinal) &&
                          string.Equals(a.LifecycleStatus, b.LifecycleStatus, StringComparison.Ordinal) &&
                          a.SupersededByVersionId == b.SupersededByVersionId &&
                          a.ValidationScannedAtUtc == b.ValidationScannedAtUtc &&
                          a.SecurityScannedAtUtc == b.SecurityScannedAtUtc &&
                          string.Equals(a.ScannerIdentity, b.ScannerIdentity, StringComparison.Ordinal) &&
                          string.Equals(a.ScannerName, b.ScannerName, StringComparison.Ordinal) &&
                          string.Equals(a.ScannerEngineVersion, b.ScannerEngineVersion, StringComparison.Ordinal) &&
                          string.Equals(a.ScannerDefinitionVersion, b.ScannerDefinitionVersion, StringComparison.Ordinal) &&
                          string.Equals(a.ScannedFileSha256, b.ScannedFileSha256, StringComparison.Ordinal) &&
                          string.Equals(a.ScanReportCorrelationId, b.ScanReportCorrelationId, StringComparison.Ordinal) &&
                          string.Equals(a.ValidationNotes, b.ValidationNotes, StringComparison.Ordinal),
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.EvidenceVersions);

            FreezeAuditScopedCollection(
                prev.AiAnalysisRuns,
                next.AiAnalysisRuns,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.RunNumber == b.RunNumber &&
                          string.Equals(a.SessionId, b.SessionId, StringComparison.Ordinal) &&
                          string.Equals(a.CorrelationId, b.CorrelationId, StringComparison.Ordinal) &&
                          a.RequestedByUserId == b.RequestedByUserId &&
                          a.RequestedAtUtc == b.RequestedAtUtc &&
                          a.CompletedAtUtc == b.CompletedAtUtc &&
                          string.Equals(a.ExecutionStatus, b.ExecutionStatus, StringComparison.Ordinal) &&
                          a.AdvisoryOnly == b.AdvisoryOnly &&
                          a.DegradedMode == b.DegradedMode &&
                          a.UsedLlmInference == b.UsedLlmInference &&
                          string.Equals(a.ConfiguredModel, b.ConfiguredModel, StringComparison.Ordinal) &&
                          string.Equals(a.UsedModelNamesJson, b.UsedModelNamesJson, StringComparison.Ordinal) &&
                          string.Equals(a.ScopeSnapshotSha256, b.ScopeSnapshotSha256, StringComparison.Ordinal) &&
                          string.Equals(a.PolicyContextJson, b.PolicyContextJson, StringComparison.Ordinal) &&
                          string.Equals(a.EvaluatedEvidenceVersionIdsJson, b.EvaluatedEvidenceVersionIdsJson, StringComparison.Ordinal) &&
                          string.Equals(a.EpistemicSummaryJson, b.EpistemicSummaryJson, StringComparison.Ordinal) &&
                          string.Equals(a.SummaryByCategoryJson, b.SummaryByCategoryJson, StringComparison.Ordinal) &&
                          string.Equals(a.ExtractionWarningsJson, b.ExtractionWarningsJson, StringComparison.Ordinal) &&
                          string.Equals(a.AgentErrorsJson, b.AgentErrorsJson, StringComparison.Ordinal) &&
                          a.AgentErrorsCount == b.AgentErrorsCount &&
                          a.FindingsCount == b.FindingsCount &&
                          a.TracesCount == b.TracesCount &&
                          string.Equals(a.AdvisoryNotice, b.AdvisoryNotice, StringComparison.Ordinal) &&
                          string.Equals(a.ErrorCode, b.ErrorCode, StringComparison.Ordinal) &&
                          string.Equals(a.ErrorMessage, b.ErrorMessage, StringComparison.Ordinal),
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AiAnalysisRuns);

            FreezeAuditScopedCollection(
                prev.AiFindingDrafts,
                next.AiFindingDrafts,
                x => x.AuditId,
                x => x.Id,
                (a, b) => a.AuditId == b.AuditId &&
                          a.RunId == b.RunId &&
                          a.IsoRequirementId == b.IsoRequirementId &&
                          string.Equals(a.ReviewState, b.ReviewState, StringComparison.Ordinal) &&
                          string.Equals(a.QmFinalCategory, b.QmFinalCategory, StringComparison.Ordinal) &&
                          string.Equals(a.QmEditedSummaryAr, b.QmEditedSummaryAr, StringComparison.Ordinal) &&
                          string.Equals(a.QmDecisionReason, b.QmDecisionReason, StringComparison.Ordinal) &&
                          a.QmDecidedByUserId == b.QmDecidedByUserId &&
                          a.QmDecidedAtUtc == b.QmDecidedAtUtc &&
                          a.PromotedFindingId == b.PromotedFindingId &&
                          a.PromotedAtUtc == b.PromotedAtUtc,
                finalizedAuditIds,
                closedAuditIds,
                JsonCollectionNames.AiFindingDrafts);

            // Freeze Audit header scope/identity metadata after Finalized (while allowing ReadyForClosure -> Closed transition)
            foreach (var oldAudit in prevAuditMap.Values)
            {
                if (!finalizedAuditIds.Contains(oldAudit.Id) && !closedAuditIds.Contains(oldAudit.Id)) continue;
                var code = finalizedAuditIds.Contains(oldAudit.Id)
                    ? "POST_FINALIZATION_CHECKLIST_IMMUTABLE"
                    : "AUDIT_CLOSED_CHECKLIST_IMMUTABLE";
                if (!nextAuditById.TryGetValue(oldAudit.Id, out var curAudit))
                {
                    throw new JsonStorageConstraintException("23514", code,
                        $"Protected Audit '{oldAudit.Id}' cannot be deleted.");
                }
                if (oldAudit.IsoStandardId != curAudit.IsoStandardId ||
                    oldAudit.AuditCycleId != curAudit.AuditCycleId ||
                    oldAudit.StartDate != curAudit.StartDate ||
                    oldAudit.EndDate != curAudit.EndDate ||
                    oldAudit.LeadAuditorUserId != curAudit.LeadAuditorUserId ||
                    oldAudit.PreviousAuditId != curAudit.PreviousAuditId)
                {
                    throw new JsonStorageConstraintException("23514", code,
                        $"Audit '{oldAudit.Id}' scope/identity metadata is immutable after finalization/closure.");
                }
            }

            // Remediation B: WorkflowTransitions freeze for finalized and closed audits
            var nextTransitionById = SafeToMap(next.WorkflowTransitions, t => t.Id);
            foreach (var oldTransition in prev.WorkflowTransitions)
            {
                if (!finalizedAuditIds.Contains(oldTransition.AuditId) && !closedAuditIds.Contains(oldTransition.AuditId)) continue;
                var code = closedAuditIds.Contains(oldTransition.AuditId)
                    ? "AUDIT_CLOSED_CHECKLIST_IMMUTABLE"
                    : "POST_FINALIZATION_CHECKLIST_IMMUTABLE";
                if (!nextTransitionById.TryGetValue(oldTransition.Id, out var curTransition))
                {
                    throw new JsonStorageConstraintException("23514", code,
                        $"WorkflowTransition '{oldTransition.Id}' cannot be deleted after audit finalization/closure.");
                }
                if (oldTransition.AuditId != curTransition.AuditId ||
                    oldTransition.FromStatus != curTransition.FromStatus ||
                    oldTransition.ToStatus != curTransition.ToStatus ||
                    oldTransition.TriggeredByUserId != curTransition.TriggeredByUserId ||
                    oldTransition.TransitionedAtUtc != curTransition.TransitionedAtUtc ||
                    oldTransition.Reason != curTransition.Reason ||
                    oldTransition.IdempotencyKey != curTransition.IdempotencyKey ||
                    oldTransition.Metadata != curTransition.Metadata)
                {
                    throw new JsonStorageConstraintException("23514", code,
                        $"WorkflowTransition '{oldTransition.Id}' is immutable after audit finalization/closure.");
                }
            }

            var closureTransitionCountByAudit = new Dictionary<Guid, int>();
            foreach (var curTransition in next.WorkflowTransitions)
            {
                if (!finalizedAuditIds.Contains(curTransition.AuditId) && !closedAuditIds.Contains(curTransition.AuditId)) continue;
                if (prevTransitionById.TryGetValue(curTransition.Id, out var prevMatch) && prevMatch.AuditId == curTransition.AuditId) continue;

                var isNew = !prevTransitionById.ContainsKey(curTransition.Id);
                if (isNew && !prevAuditMap.ContainsKey(curTransition.AuditId))
                {
                    var isValidInitialTransition =
                        nextAuditById.TryGetValue(curTransition.AuditId, out var newAudit) &&
                        (string.Equals(newAudit.CurrentStatus, "Draft", StringComparison.Ordinal) ||
                         string.Equals(newAudit.CurrentStatus, "Ready", StringComparison.Ordinal)) &&
                        string.Equals(curTransition.FromStatus, "None", StringComparison.Ordinal) &&
                        string.Equals(curTransition.ToStatus, newAudit.CurrentStatus, StringComparison.Ordinal);

                    if (isValidInitialTransition)
                    {
                        continue;
                    }
                }
                var isLegitimateClosureTransition =
                    isNew &&
                    prevAuditMap.TryGetValue(curTransition.AuditId, out var prevAudit) &&
                    nextAuditById.TryGetValue(curTransition.AuditId, out var nextAudit) &&
                    prevAudit.CurrentStatus == "ReadyForClosure" &&
                    nextAudit.CurrentStatus == "Closed" &&
                    curTransition.FromStatus == "ReadyForClosure" &&
                    curTransition.ToStatus == "Closed";

                if (isLegitimateClosureTransition)
                {
                    closureTransitionCountByAudit.TryGetValue(curTransition.AuditId, out var count);
                    count++;
                    if (count == 1)
                    {
                        closureTransitionCountByAudit[curTransition.AuditId] = count;
                        continue;
                    }
                }

                var code = closedAuditIds.Contains(curTransition.AuditId)
                    ? "AUDIT_CLOSED_CHECKLIST_IMMUTABLE"
                    : "POST_FINALIZATION_CHECKLIST_IMMUTABLE";
                throw new JsonStorageConstraintException("23514", code,
                    $"Cannot insert or reassign WorkflowTransition '{curTransition.Id}' into finalized/closed Audit '{curTransition.AuditId}'.");
            }

            // Remediation C: EvidenceDocuments metadata freeze when referenced by finalized or closed audits
            var protectedDocIds = new HashSet<Guid>();
            var closedDocIds = new HashSet<Guid>();
            var evidenceDocByVersionId = new Dictionary<Guid, Guid>();

            foreach (var ev in prev.EvidenceVersions)
            {
                evidenceDocByVersionId[ev.Id] = ev.EvidenceDocumentId;
                if (ev.AuditId.HasValue)
                {
                    if (closedAuditIds.Contains(ev.AuditId.Value))
                    {
                        protectedDocIds.Add(ev.EvidenceDocumentId);
                        closedDocIds.Add(ev.EvidenceDocumentId);
                    }
                    else if (finalizedAuditIds.Contains(ev.AuditId.Value))
                    {
                        protectedDocIds.Add(ev.EvidenceDocumentId);
                    }
                }
            }
            foreach (var ev in next.EvidenceVersions)
            {
                evidenceDocByVersionId[ev.Id] = ev.EvidenceDocumentId;
                if (ev.AuditId.HasValue)
                {
                    if (closedAuditIds.Contains(ev.AuditId.Value))
                    {
                        protectedDocIds.Add(ev.EvidenceDocumentId);
                        closedDocIds.Add(ev.EvidenceDocumentId);
                    }
                    else if (finalizedAuditIds.Contains(ev.AuditId.Value))
                    {
                        protectedDocIds.Add(ev.EvidenceDocumentId);
                    }
                }
            }
            foreach (var link in prev.AuditChecklistEvidenceLinks)
            {
                if (closedAuditIds.Contains(link.AuditId))
                {
                    protectedDocIds.Add(link.EvidenceDocumentId);
                    closedDocIds.Add(link.EvidenceDocumentId);
                }
                else if (finalizedAuditIds.Contains(link.AuditId))
                {
                    protectedDocIds.Add(link.EvidenceDocumentId);
                }
            }
            foreach (var link in next.AuditChecklistEvidenceLinks)
            {
                if (closedAuditIds.Contains(link.AuditId))
                {
                    protectedDocIds.Add(link.EvidenceDocumentId);
                    closedDocIds.Add(link.EvidenceDocumentId);
                }
                else if (finalizedAuditIds.Contains(link.AuditId))
                {
                    protectedDocIds.Add(link.EvidenceDocumentId);
                }
            }
            foreach (var mapping in prev.EvidenceRequirementMappings)
            {
                if (evidenceDocByVersionId.TryGetValue(mapping.EvidenceVersionId, out var docId))
                {
                    if (closedAuditIds.Contains(mapping.AuditId))
                    {
                        protectedDocIds.Add(docId);
                        closedDocIds.Add(docId);
                    }
                    else if (finalizedAuditIds.Contains(mapping.AuditId))
                    {
                        protectedDocIds.Add(docId);
                    }
                }
            }
            foreach (var mapping in next.EvidenceRequirementMappings)
            {
                if (evidenceDocByVersionId.TryGetValue(mapping.EvidenceVersionId, out var docId))
                {
                    if (closedAuditIds.Contains(mapping.AuditId))
                    {
                        protectedDocIds.Add(docId);
                        closedDocIds.Add(docId);
                    }
                    else if (finalizedAuditIds.Contains(mapping.AuditId))
                    {
                        protectedDocIds.Add(docId);
                    }
                }
            }

            var nextDocById = SafeToMap(next.EvidenceDocuments, d => d.Id);
            foreach (var oldDoc in prev.EvidenceDocuments)
            {
                if (!protectedDocIds.Contains(oldDoc.Id)) continue;
                var code = closedDocIds.Contains(oldDoc.Id)
                    ? "AUDIT_CLOSED_CHECKLIST_IMMUTABLE"
                    : "POST_FINALIZATION_CHECKLIST_IMMUTABLE";
                if (!nextDocById.TryGetValue(oldDoc.Id, out var curDoc))
                {
                    throw new JsonStorageConstraintException("23514", code,
                        $"EvidenceDocument '{oldDoc.Id}' is referenced by a finalized/closed audit and cannot be deleted.");
                }
                if (oldDoc.OrganizationalUnitId != curDoc.OrganizationalUnitId ||
                    oldDoc.DocumentCode != curDoc.DocumentCode ||
                    oldDoc.Title != curDoc.Title ||
                    oldDoc.Category != curDoc.Category ||
                    oldDoc.IsActive != curDoc.IsActive ||
                    oldDoc.CreatedAtUtc != curDoc.CreatedAtUtc)
                {
                    throw new JsonStorageConstraintException("23514", code,
                        $"EvidenceDocument '{oldDoc.Id}' metadata is immutable while referenced by a finalized/closed audit.");
                }
            }

            // Remediation D: Prevent new or reassigned AiDraftReviewDecisions into finalized or closed audits
            var prevDecisionById = SafeToMap(prev.AiDraftReviewDecisions, d => d.Id);
            foreach (var curDecision in next.AiDraftReviewDecisions)
            {
                if (!finalizedAuditIds.Contains(curDecision.AuditId) && !closedAuditIds.Contains(curDecision.AuditId)) continue;
                if (prevDecisionById.TryGetValue(curDecision.Id, out var prevMatch) && prevMatch.AuditId == curDecision.AuditId) continue;

                var code = closedAuditIds.Contains(curDecision.AuditId)
                    ? "AUDIT_CLOSED_CHECKLIST_IMMUTABLE"
                    : "POST_FINALIZATION_CHECKLIST_IMMUTABLE";
                throw new JsonStorageConstraintException("23514", code,
                    $"Cannot append or reassign AiDraftReviewDecision '{curDecision.Id}' into finalized/closed Audit '{curDecision.AuditId}'.");
            }
        }

        private static void FreezeAuditScopedCollection<T>(
            IReadOnlyList<T> oldItems,
            IReadOnlyList<T> newItems,
            Func<T, Guid> auditIdSelector,
            Func<T, Guid> idSelector,
            Func<T, T, bool> equalsPredicate,
            IReadOnlySet<Guid> finalizedAuditIds,
            IReadOnlySet<Guid> closedAuditIds,
            string collectionName,
            Func<Guid, string>? customErrorCode = null)
        {
            string ResolveFreezeCode(Guid auditId) =>
                customErrorCode != null
                    ? customErrorCode(auditId)
                    : (finalizedAuditIds.Contains(auditId)
                        ? "POST_FINALIZATION_CHECKLIST_IMMUTABLE"
                        : "AUDIT_CLOSED_CHECKLIST_IMMUTABLE");

            var oldMap = SafeToMap(oldItems, idSelector);
            var newMap = SafeToMap(newItems, idSelector);

            foreach (var oldItem in oldItems)
            {
                var oldAuditId = auditIdSelector(oldItem);
                if (!finalizedAuditIds.Contains(oldAuditId) && !closedAuditIds.Contains(oldAuditId)) continue;

                var id = idSelector(oldItem);
                if (!newMap.TryGetValue(id, out var curItem))
                {
                    throw new JsonStorageConstraintException("23514", ResolveFreezeCode(oldAuditId),
                        $"Cannot delete '{collectionName}' record '{id}' for finalized/closed audit '{oldAuditId}'.");
                }

                if (auditIdSelector(curItem) != oldAuditId || !equalsPredicate(oldItem, curItem))
                {
                    throw new JsonStorageConstraintException("23514", ResolveFreezeCode(oldAuditId),
                        $"Cannot modify or reassign '{collectionName}' record '{id}' for finalized/closed audit '{oldAuditId}'.");
                }
            }

            foreach (var curItem in newItems)
            {
                var curAuditId = auditIdSelector(curItem);
                if (!finalizedAuditIds.Contains(curAuditId) && !closedAuditIds.Contains(curAuditId)) continue;

                var id = idSelector(curItem);
                if (!oldMap.TryGetValue(id, out var oldItem))
                {
                    throw new JsonStorageConstraintException("23514", ResolveFreezeCode(curAuditId),
                        $"Cannot insert '{collectionName}' record '{id}' for finalized/closed audit '{curAuditId}'.");
                }

                if (auditIdSelector(oldItem) != curAuditId)
                {
                    throw new JsonStorageConstraintException("23514", ResolveFreezeCode(curAuditId),
                        $"Cannot reassign '{collectionName}' record '{id}' into finalized/closed audit '{curAuditId}'.");
                }
            }
        }

        private static void AssertAppendOnly<T>(
            IReadOnlyList<T> oldItems,
            IReadOnlyList<T> newItems,
            Func<T, Guid> idSelector,
            string collectionName,
            string errorCode,
            Func<T, T, bool> equalsPredicate)
        {
            var newMap = newItems.ToDictionary(idSelector);
            foreach (var oldItem in oldItems)
            {
                var id = idSelector(oldItem);
                if (!newMap.TryGetValue(id, out var curItem))
                {
                    throw new JsonStorageConstraintException("23514", errorCode,
                        $"Append-only collection '{collectionName}' forbids deleting record '{id}'.");
                }
                if (!equalsPredicate(oldItem, curItem))
                {
                    throw new JsonStorageConstraintException("23514", errorCode,
                        $"Append-only collection '{collectionName}' forbids modifying record '{id}'.");
                }
            }
        }

        private static void ValidateAiHistoryTransitionsAndImmutability(JsonIsoStateSnapshot prev, JsonIsoStateSnapshot next)
        {
            // A. ai_analysis_runs: deletion forbidden; legitimate workflow updates allowed
            var nextRunIds = new HashSet<Guid>(next.AiAnalysisRuns.Select(r => r.Id));
            foreach (var oldRun in prev.AiAnalysisRuns)
            {
                if (!nextRunIds.Contains(oldRun.Id))
                {
                    throw new JsonStorageConstraintException("23514", "AI_RUN_DELETE_FORBIDDEN",
                        $"AiAnalysisRun '{oldRun.Id}' cannot be deleted (DEV06 non-destructive history policy).");
                }
            }

            // B. ai_analysis_run_evidence_versions: strictly append-only
            AssertAppendOnly(prev.AiAnalysisRunEvidenceVersions, next.AiAnalysisRunEvidenceVersions, x => x.Id,
                JsonCollectionNames.AiAnalysisRunEvidenceVersions, "AI_RUN_EVIDENCE_APPEND_ONLY_IMMUTABLE",
                (a, b) => a.RunId == b.RunId
                          && a.EvidenceVersionId == b.EvidenceVersionId
                          && a.EvidenceDocumentId == b.EvidenceDocumentId
                          && a.VersionNumber == b.VersionNumber
                          && a.DocumentCode == b.DocumentCode
                          && a.OriginalFileName == b.OriginalFileName
                          && a.Sha256Hash == b.Sha256Hash
                          && a.TransmissionMode == b.TransmissionMode
                          && a.ExtractionNote == b.ExtractionNote
                          && a.CreatedAtUtc == b.CreatedAtUtc);

            // C. ai_finding_drafts: deletion forbidden; original AI-generated fields immutable; QM review fields mutable
            var nextDraftMap = next.AiFindingDrafts.ToDictionary(d => d.Id);
            foreach (var oldDraft in prev.AiFindingDrafts)
            {
                if (!nextDraftMap.TryGetValue(oldDraft.Id, out var curDraft))
                {
                    throw new JsonStorageConstraintException("23514", "AI_DRAFT_DELETE_FORBIDDEN",
                        $"AiFindingDraft '{oldDraft.Id}' cannot be deleted (DEV06 non-destructive history policy).");
                }

                bool aiOriginPreserved =
                    oldDraft.Id == curDraft.Id
                    && oldDraft.RunId == curDraft.RunId
                    && oldDraft.AuditId == curDraft.AuditId
                    && oldDraft.IsoRequirementId == curDraft.IsoRequirementId
                    && oldDraft.CriterionCode == curDraft.CriterionCode
                    && oldDraft.ItemCode == curDraft.ItemCode
                    && oldDraft.ClauseNumber == curDraft.ClauseNumber
                    && oldDraft.CriteriaText == curDraft.CriteriaText
                    && oldDraft.AdvisoryOnly == curDraft.AdvisoryOnly
                    && oldDraft.AiConclusionCategory == curDraft.AiConclusionCategory
                    && oldDraft.AiSummaryAr == curDraft.AiSummaryAr
                    && oldDraft.AiRationaleAr == curDraft.AiRationaleAr
                    && oldDraft.AdequacyStatus == curDraft.AdequacyStatus
                    && BitConverter.DoubleToInt64Bits(oldDraft.CandidateSimilarityScore) == BitConverter.DoubleToInt64Bits(curDraft.CandidateSimilarityScore)
                    && oldDraft.CriticVerdict == curDraft.CriticVerdict
                    && oldDraft.CriticNotes == curDraft.CriticNotes
                    && oldDraft.CitedLocatorsJson == curDraft.CitedLocatorsJson
                    && oldDraft.AbsenceProvenanceJson == curDraft.AbsenceProvenanceJson
                    && oldDraft.EpistemicBreakdownJson == curDraft.EpistemicBreakdownJson
                    && oldDraft.UsedModelNamesJson == curDraft.UsedModelNamesJson
                    && oldDraft.CreatedAtUtc == curDraft.CreatedAtUtc;

                if (!aiOriginPreserved)
                {
                    throw new JsonStorageConstraintException("23514", "AI_DRAFT_ORIGIN_IMMUTABLE",
                        $"AiFindingDraft '{oldDraft.Id}' original AI-generated fields are immutable (fn_ai_finding_draft_preserve_ai_origin).");
                }
            }

            // D. ai_agent_traces: strictly append-only
            AssertAppendOnly(prev.AiAgentTraces, next.AiAgentTraces, x => x.Id,
                JsonCollectionNames.AiAgentTraces, "AI_TRACE_APPEND_ONLY_IMMUTABLE",
                (a, b) => a.RunId == b.RunId
                          && a.AuditId == b.AuditId
                          && a.SequenceNumber == b.SequenceNumber
                          && a.TraceId == b.TraceId
                          && a.CriterionId == b.CriterionId
                          && a.AgentRole == b.AgentRole
                          && a.AgentStatus == b.AgentStatus
                          && a.ModelName == b.ModelName
                          && BitConverter.DoubleToInt64Bits(a.ExecutionTimeMs) == BitConverter.DoubleToInt64Bits(b.ExecutionTimeMs)
                          && a.InputSummary == b.InputSummary
                          && a.OutputSummary == b.OutputSummary
                          && a.CriticVerdict == b.CriticVerdict
                          && a.CriticNotes == b.CriticNotes
                          && a.CreatedAtUtc == b.CreatedAtUtc);

            // E. ai_draft_review_decisions: strictly append-only
            AssertAppendOnly(prev.AiDraftReviewDecisions, next.AiDraftReviewDecisions, x => x.Id,
                JsonCollectionNames.AiDraftReviewDecisions, "AI_DECISION_APPEND_ONLY_IMMUTABLE",
                (a, b) => a.DraftId == b.DraftId
                          && a.RunId == b.RunId
                          && a.AuditId == b.AuditId
                          && a.SequenceNumber == b.SequenceNumber
                          && a.DecisionAction == b.DecisionAction
                          && a.PreviousReviewState == b.PreviousReviewState
                          && a.NewReviewState == b.NewReviewState
                          && a.AiOriginalCategory == b.AiOriginalCategory
                          && a.QmSelectedCategory == b.QmSelectedCategory
                          && a.EditedSummaryAr == b.EditedSummaryAr
                          && a.DecisionReason == b.DecisionReason
                          && a.PromotedFindingId == b.PromotedFindingId
                          && a.CorrelationId == b.CorrelationId
                          && a.DecidedByUserId == b.DecidedByUserId
                          && a.DecidedAtUtc == b.DecidedAtUtc);
        }
    }
}

