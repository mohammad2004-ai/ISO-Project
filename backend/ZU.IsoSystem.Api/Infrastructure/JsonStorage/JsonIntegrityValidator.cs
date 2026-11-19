using System;
using System.Collections.Generic;
using System.Linq;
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

                if (string.Equals(rpt.ReportStatus, "Finalized", StringComparison.Ordinal))
                {
                    var gate = state.AuditAuthorizationGates.FirstOrDefault(g => g.AuditId == rpt.AuditId);
                    if (gate == null || !string.Equals(gate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusAuthorized, StringComparison.Ordinal))
                    {
                        ReportOrThrow("23514", "DEV08_FINALIZATION_REQUIRES_AUTHORIZED_GATE",
                            $"Cannot finalize OfficialAuditReport for audit '{rpt.AuditId}' while authorization gate is not AuthorizedByReference.");
                    }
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

            // Checklist catalog / links structural check
            foreach (var d in state.InstitutionalAuditDomains)
            {
                if (!checklistsById.ContainsKey(d.ChecklistId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"InstitutionalAuditDomain '{d.Id}' references missing Checklist '{d.ChecklistId}'.");
            }
            foreach (var q in state.InstitutionalChecklistQuestions)
            {
                if (!domainsById.ContainsKey(q.DomainId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"InstitutionalChecklistQuestion '{q.Id}' references missing Domain '{q.DomainId}'.");
            }
            foreach (var e in state.InstitutionalRequiredEvidenceItems)
            {
                if (!domainsById.ContainsKey(e.DomainId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"InstitutionalRequiredEvidenceItem '{e.Id}' references missing Domain '{e.DomainId}'.");
            }
            foreach (var l in state.InstitutionalQuestionRequiredEvidences)
            {
                if (!questionsById.ContainsKey(l.QuestionId) || !instEvItemsById.ContainsKey(l.RequiredEvidenceItemId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"InstitutionalQuestionRequiredEvidence '{l.Id}' has invalid FK.");
            }
            foreach (var a in state.AuditChecklistAssessments)
            {
                if (!auditsById.ContainsKey(a.AuditId) || !checklistsById.ContainsKey(a.ChecklistId) || !questionsById.ContainsKey(a.QuestionId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistAssessment '{a.Id}' has invalid FK.");
            }
            foreach (var o in state.AuditChecklistEvidenceSlotObservations)
            {
                if (!auditsById.ContainsKey(o.AuditId) || !instEvItemsById.ContainsKey(o.RequiredEvidenceItemId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistEvidenceSlotObservation '{o.Id}' has invalid FK.");
            }
            foreach (var l in state.AuditChecklistEvidenceLinks)
            {
                if (!auditsById.ContainsKey(l.AuditId) || !instEvItemsById.ContainsKey(l.RequiredEvidenceItemId) ||
                    !docsById.ContainsKey(l.EvidenceDocumentId) || !versById.ContainsKey(l.EvidenceVersionId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistEvidenceLink '{l.Id}' has invalid FK.");
            }
            foreach (var fl in state.AuditChecklistFindingLinks)
            {
                if (!auditsById.ContainsKey(fl.AuditId) || !questionsById.ContainsKey(fl.QuestionId) || !findingsById.ContainsKey(fl.AuditFindingId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AuditChecklistFindingLink '{fl.Id}' has invalid FK.");
            }
            foreach (var rec in state.OfficialAuditReportRecommendations)
            {
                if (!auditsById.ContainsKey(rec.AuditId) || !usersById.ContainsKey(rec.CreatedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"OfficialAuditReportRecommendation '{rec.Id}' has invalid FK.");
            }
            foreach (var run in state.AiAnalysisRuns)
            {
                if (!auditsById.ContainsKey(run.AuditId) || !usersById.ContainsKey(run.RequestedByUserId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AiAnalysisRun '{run.Id}' has invalid FK.");
            }
            foreach (var revEv in state.AiAnalysisRunEvidenceVersions)
            {
                if (!aiRunsById.ContainsKey(revEv.RunId) || !versById.ContainsKey(revEv.EvidenceVersionId) || !docsById.ContainsKey(revEv.EvidenceDocumentId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AiAnalysisRunEvidenceVersion '{revEv.Id}' has invalid FK.");
            }
            foreach (var d in state.AiFindingDrafts)
            {
                if (!aiRunsById.ContainsKey(d.RunId) || !auditsById.ContainsKey(d.AuditId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AiFindingDraft '{d.Id}' has invalid FK.");
            }
            foreach (var tr in state.AiAgentTraces)
            {
                if (!aiRunsById.ContainsKey(tr.RunId) || !auditsById.ContainsKey(tr.AuditId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AiAgentTrace '{tr.Id}' has invalid FK.");
            }
            foreach (var rd in state.AiDraftReviewDecisions)
            {
                if (!aiDraftsById.ContainsKey(rd.DraftId) || !aiRunsById.ContainsKey(rd.RunId) || !auditsById.ContainsKey(rd.AuditId))
                    ReportOrThrow("23503", "FK_VIOLATION", $"AiDraftReviewDecision '{rd.Id}' has invalid FK.");
            }
        }

        private static void ValidateStateTransitionsAndImmutability(JsonIsoStateSnapshot prev, JsonIsoStateSnapshot next)
        {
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

            // 3. OfficialAuditReport Finalized immutability + Audit unit lock after report finalization
            var prevRptMap = prev.OfficialAuditReports.ToDictionary(x => x.AuditId);
            var nextAuditMap = next.Audits.ToDictionary(x => x.Id);
            var prevAuditMap = prev.Audits.ToDictionary(x => x.Id);

            foreach (var curRpt in next.OfficialAuditReports)
            {
                if (!prevRptMap.TryGetValue(curRpt.AuditId, out var oldRpt)) continue;
                if (string.Equals(oldRpt.ReportStatus, "Finalized", StringComparison.Ordinal))
                {
                    if (!string.Equals(oldRpt.ReportStatus, curRpt.ReportStatus, StringComparison.Ordinal) ||
                        !string.Equals(oldRpt.ContentSha256, curRpt.ContentSha256, StringComparison.Ordinal) ||
                        !string.Equals(oldRpt.SnapshotPayloadJson, curRpt.SnapshotPayloadJson, StringComparison.Ordinal) ||
                        !string.Equals(oldRpt.ConclusionSummaryEn, curRpt.ConclusionSummaryEn, StringComparison.Ordinal) ||
                        !string.Equals(oldRpt.ConclusionSummaryAr, curRpt.ConclusionSummaryAr, StringComparison.Ordinal) ||
                        !string.Equals(oldRpt.AuthorizationRefSnapshot, curRpt.AuthorizationRefSnapshot, StringComparison.Ordinal))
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

            foreach (var curAudit in next.Audits)
            {
                if (prevAuditMap.TryGetValue(curAudit.Id, out var oldAudit) &&
                    !string.Equals(oldAudit.CurrentStatus, "Closed", StringComparison.Ordinal) &&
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
    }
}

