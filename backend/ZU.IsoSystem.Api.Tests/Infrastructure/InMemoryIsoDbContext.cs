using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests.Infrastructure
{
    public sealed class InMemoryIsoStore
    {
        public List<OrganizationalUnit> OrganizationalUnits { get; } = new();
        public List<User> Users { get; } = new();
        public List<UserRoleAssignment> UserRoleAssignments { get; } = new();
        public List<QualityOfficerAppointment> QualityOfficerAppointments { get; } = new();
        public List<IsoStandard> IsoStandards { get; } = new();
        public List<IsoClause> IsoClauses { get; } = new();
        public List<IsoRequirement> IsoRequirements { get; } = new();
        public List<AuditCycle> AuditCycles { get; } = new();
        public List<Audit> Audits { get; } = new();
        public List<WorkflowTransition> WorkflowTransitions { get; } = new();
        public List<EvidenceDocument> EvidenceDocuments { get; } = new();
        public List<EvidenceVersion> EvidenceVersions { get; } = new();
        public List<EvidenceRequirementMapping> EvidenceRequirementMappings { get; } = new();
        public List<AuditFinding> AuditFindings { get; } = new();
        public List<AuditScopeClassification> AuditScopeClassifications { get; } = new();
        public List<AuditScopeExemption> AuditScopeExemptions { get; } = new();
        public List<AuditScopeSnapshot> AuditScopeSnapshots { get; } = new();
        public List<CatalogRatification> CatalogRatifications { get; } = new();
        public List<AuditFindingActionEvent> AuditFindingActionEvents { get; } = new();
        public List<AuditFindingActionProjection> AuditFindingActionProjections { get; } = new();
        public List<QualityPolicy> QualityPolicies { get; } = new();
        public List<QualityPolicyVersion> QualityPolicyVersions { get; } = new();
        public List<QualityPolicyRequirementLink> QualityPolicyRequirementLinks { get; } = new();
        public List<QualityPolicyAuditLink> QualityPolicyAuditLinks { get; } = new();
        public List<OfficialAuditReport> OfficialAuditReports { get; } = new();
        public List<AiAnalysisRun> AiAnalysisRuns { get; } = new();
        public List<AiAnalysisRunEvidenceVersion> AiAnalysisRunEvidenceVersions { get; } = new();
        public List<AiFindingDraft> AiFindingDrafts { get; } = new();
        public List<AiAgentTrace> AiAgentTraces { get; } = new();
        public List<AiDraftReviewDecision> AiDraftReviewDecisions { get; } = new();

        // DEV-07: Official University Institutional Audit Checklist & Reporting Alignment
        public List<InstitutionalChecklist> InstitutionalChecklists { get; } = new();
        public List<InstitutionalAuditDomain> InstitutionalAuditDomains { get; } = new();
        public List<InstitutionalChecklistQuestion> InstitutionalChecklistQuestions { get; } = new();
        public List<InstitutionalRequiredEvidenceItem> InstitutionalRequiredEvidenceItems { get; } = new();
        public List<InstitutionalQuestionRequiredEvidence> InstitutionalQuestionRequiredEvidences { get; } = new();
        public List<AuditChecklistAssessment> AuditChecklistAssessments { get; } = new();
        public List<AuditChecklistEvidenceSlotObservation> AuditChecklistEvidenceSlotObservations { get; } = new();
        public List<AuditChecklistEvidenceLink> AuditChecklistEvidenceLinks { get; } = new();
        public List<AuditChecklistFindingLink> AuditChecklistFindingLinks { get; } = new();
        public List<InstitutionalHistoricalRecord> InstitutionalHistoricalRecords { get; } = new();
        public List<AuditAuthorizationGate> AuditAuthorizationGates { get; } = new();
        public List<AuditAuthorizationGateEvent> AuditAuthorizationGateEvents { get; } = new();
        public List<InstitutionalCycleConfig> InstitutionalCycleConfigs { get; } = new();
        public List<OfficialAuditReportRecommendation> OfficialAuditReportRecommendations { get; } = new();

        // Phase 2B
        public List<UnitSubmissionRequest> UnitSubmissionRequests { get; } = new();
        public List<UnitSubmissionRevision> UnitSubmissionRevisions { get; } = new();
        public List<UnitSubmissionAttachment> UnitSubmissionAttachments { get; } = new();
        public List<UnitSubmissionAttachmentScanEvent> UnitSubmissionAttachmentScanEvents { get; } = new();
        public List<UnitSubmissionEvent> UnitSubmissionEvents { get; } = new();
        public List<HealthCenterRepAssignment> HealthCenterRepAssignments { get; } = new();
        public List<EvidenceSecurityScanEvent> EvidenceSecurityScanEvents { get; } = new();
        public List<TrustedSecurityScannerIdentity> TrustedSecurityScannerIdentities { get; } = new();

        public InMemoryIsoStore()
        {
            var chk = InstitutionalChecklistCatalogSeed.CreateOfficialChecklist();
            var domains = InstitutionalChecklistCatalogSeed.CreateDomains();
            var questions = InstitutionalChecklistCatalogSeed.CreateQuestions();
            var evItems = InstitutionalChecklistCatalogSeed.CreateRequiredEvidenceItems();
            var links = InstitutionalChecklistCatalogSeed.CreateQuestionRequiredEvidenceLinks(questions, evItems);
            var historical = InstitutionalChecklistCatalogSeed.CreateHistoricalRecords();

            InstitutionalChecklists.Add(chk);
            InstitutionalAuditDomains.AddRange(domains);
            InstitutionalChecklistQuestions.AddRange(questions);
            InstitutionalRequiredEvidenceItems.AddRange(evItems);
            InstitutionalQuestionRequiredEvidences.AddRange(links);
            InstitutionalHistoricalRecords.AddRange(historical);
            InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
            {
                ConfigKey = "ACTIVE_ACADEMIC_CYCLE",
                ConfigValue = "2026/2027",
                IsActive = true,
                UpdatedAtUtc = DateTime.UtcNow
            });
            FixupNavigations();
        }

        public void FixupNavigations()
        {
            var unitsById = OrganizationalUnits.ToDictionary(x => x.Id);
            var usersById = Users.ToDictionary(x => x.Id);
            var standardsById = IsoStandards.ToDictionary(x => x.Id);
            var clausesById = IsoClauses.ToDictionary(x => x.Id);
            var reqsById = IsoRequirements.ToDictionary(x => x.Id);
            var cyclesById = AuditCycles.ToDictionary(x => x.Id);
            var auditsById = Audits.ToDictionary(x => x.Id);
            var docsById = EvidenceDocuments.ToDictionary(x => x.Id);
            var versById = EvidenceVersions.ToDictionary(x => x.Id);
            var findingsById = AuditFindings.ToDictionary(x => x.Id);
            var policiesById = QualityPolicies.ToDictionary(x => x.Id);
            var policyVersById = QualityPolicyVersions.ToDictionary(x => x.Id);
            var aiRunsById = AiAnalysisRuns.ToDictionary(x => x.Id);
            var aiDraftsById = AiFindingDrafts.ToDictionary(x => x.Id);
            var checklistsById = InstitutionalChecklists.ToDictionary(x => x.Id);
            var instDomainsById = InstitutionalAuditDomains.ToDictionary(x => x.Id);
            var instQuestionsById = InstitutionalChecklistQuestions.ToDictionary(x => x.Id);
            var instEvItemsById = InstitutionalRequiredEvidenceItems.ToDictionary(x => x.Id);

            foreach (var u in OrganizationalUnits)
            {
                u.Audits = Audits.Where(a => a.OrganizationalUnitId == u.Id).ToList();
                u.SubUnits = OrganizationalUnits.Where(s => s.ParentUnitId == u.Id).ToList();
                if (u.HeadUserId.HasValue && usersById.TryGetValue(u.HeadUserId.Value, out var hu)) u.HeadUser = hu;
            }

            foreach (var user in Users)
            {
                user.RoleAssignments = UserRoleAssignments.Where(r => r.UserId == user.Id).ToList();
            }

            foreach (var ur in UserRoleAssignments)
            {
                if (usersById.TryGetValue(ur.UserId, out var u)) ur.User = u;
                if (ur.OrganizationalUnitId.HasValue && unitsById.TryGetValue(ur.OrganizationalUnitId.Value, out var ou)) ur.OrganizationalUnit = ou;
            }

            foreach (var qoa in QualityOfficerAppointments)
            {
                if (unitsById.TryGetValue(qoa.OrganizationalUnitId, out var ou)) qoa.OrganizationalUnit = ou;
                if (usersById.TryGetValue(qoa.NewOfficerUserId, out var nu)) qoa.NewOfficerUser = nu;
                if (qoa.PreviousOfficerUserId.HasValue && usersById.TryGetValue(qoa.PreviousOfficerUserId.Value, out var pu)) qoa.PreviousOfficerUser = pu;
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
                if (a.AuditCycleId.HasValue && cyclesById.TryGetValue(a.AuditCycleId.Value, out var ac)) a.AuditCycle = ac;
                if (a.LeadAuditorUserId.HasValue && usersById.TryGetValue(a.LeadAuditorUserId.Value, out var la)) a.LeadAuditorUser = la;
                if (a.ClosedByUserId.HasValue && usersById.TryGetValue(a.ClosedByUserId.Value, out var cb)) a.ClosedByUser = cb;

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
                if (v.AuditId.HasValue && auditsById.TryGetValue(v.AuditId.Value, out var a)) v.Audit = a;
                if (v.SupersededByVersionId.HasValue && versById.TryGetValue(v.SupersededByVersionId.Value, out var sv)) v.SupersededByVersion = sv;
            }

            foreach (var m in EvidenceRequirementMappings)
            {
                if (auditsById.TryGetValue(m.AuditId, out var a)) m.Audit = a;
                if (reqsById.TryGetValue(m.IsoRequirementId, out var r)) m.IsoRequirement = r;
                if (versById.TryGetValue(m.EvidenceVersionId, out var v)) m.EvidenceVersion = v;
                if (m.ReviewedByUserId.HasValue && usersById.TryGetValue(m.ReviewedByUserId.Value, out var ru)) m.ReviewedByUser = ru;
            }

            foreach (var f in AuditFindings)
            {
                if (auditsById.TryGetValue(f.AuditId, out var a)) f.Audit = a;
                if (f.IsoRequirementId.HasValue && reqsById.TryGetValue(f.IsoRequirementId.Value, out var r)) f.IsoRequirement = r;
                if (f.ChecklistQuestionId.HasValue && instQuestionsById.TryGetValue(f.ChecklistQuestionId.Value, out var cq)) f.ChecklistQuestion = cq;
                if (usersById.TryGetValue(f.LoggedByUserId, out var u)) f.LoggedByUser = u;
                f.ActionEvents = AuditFindingActionEvents.Where(e => e.FindingId == f.Id).ToList();
                f.ActionProjection = AuditFindingActionProjections.FirstOrDefault(p => p.FindingId == f.Id);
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
                if (p.UpdatedByUserId.HasValue && usersById.TryGetValue(p.UpdatedByUserId.Value, out var uu)) p.UpdatedByUser = uu;
                if (p.ArchivedByUserId.HasValue && usersById.TryGetValue(p.ArchivedByUserId.Value, out var aru)) p.ArchivedByUser = aru;
                p.Versions = QualityPolicyVersions.Where(v => v.QualityPolicyId == p.Id).ToList();
                p.RequirementLinks = QualityPolicyRequirementLinks.Where(l => l.QualityPolicyId == p.Id).ToList();
                p.AuditLinks = QualityPolicyAuditLinks.Where(l => l.QualityPolicyId == p.Id).ToList();
            }

            foreach (var pv in QualityPolicyVersions)
            {
                if (policiesById.TryGetValue(pv.QualityPolicyId, out var p)) pv.QualityPolicy = p;
                if (usersById.TryGetValue(pv.CreatedByUserId, out var cu)) pv.CreatedByUser = cu;
                if (pv.SupersededByVersionId.HasValue && policyVersById.TryGetValue(pv.SupersededByVersionId.Value, out var spv)) pv.SupersededByVersion = spv;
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
                if (pal.QualityPolicyVersionId.HasValue && policyVersById.TryGetValue(pal.QualityPolicyVersionId.Value, out var pv)) pal.QualityPolicyVersion = pv;
                if (auditsById.TryGetValue(pal.AuditId, out var a)) pal.Audit = a;
                if (usersById.TryGetValue(pal.LinkedByUserId, out var lu)) pal.LinkedByUser = lu;
            }

            foreach (var rpt in OfficialAuditReports)
            {
                if (auditsById.TryGetValue(rpt.AuditId, out var a)) rpt.Audit = a;
                if (rpt.FinalizedByUserId.HasValue && usersById.TryGetValue(rpt.FinalizedByUserId.Value, out var fu)) rpt.FinalizedByUser = fu;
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
                if (draft.IsoRequirementId.HasValue && reqsById.TryGetValue(draft.IsoRequirementId.Value, out var rq)) draft.IsoRequirement = rq;
                if (draft.QmDecidedByUserId.HasValue && usersById.TryGetValue(draft.QmDecidedByUserId.Value, out var qu)) draft.QmDecidedByUser = qu;
                if (draft.PromotedFindingId.HasValue && findingsById.TryGetValue(draft.PromotedFindingId.Value, out var pf)) draft.PromotedFinding = pf;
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
                if (dec.PromotedFindingId.HasValue && findingsById.TryGetValue(dec.PromotedFindingId.Value, out var pf)) dec.PromotedFinding = pf;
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
                if (a.AssessedByUserId.HasValue && usersById.TryGetValue(a.AssessedByUserId.Value, out var u)) a.AssessedByUser = u;
            }

            foreach (var obs in AuditChecklistEvidenceSlotObservations)
            {
                if (auditsById.TryGetValue(obs.AuditId, out var au)) obs.Audit = au;
                if (instEvItemsById.TryGetValue(obs.RequiredEvidenceItemId, out var ei)) obs.RequiredEvidenceItem = ei;
                if (obs.UpdatedByUserId.HasValue && usersById.TryGetValue(obs.UpdatedByUserId.Value, out var u)) obs.UpdatedByUser = u;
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

            var gatesById = AuditAuthorizationGates.ToDictionary(x => x.Id);
            foreach (var gate in AuditAuthorizationGates)
            {
                if (auditsById.TryGetValue(gate.AuditId, out var au)) gate.Audit = au;
                if (gate.AuthorizedByUserId.HasValue && usersById.TryGetValue(gate.AuthorizedByUserId.Value, out var u)) gate.AuthorizedByUser = u;
                if (gate.AttestedByUserId.HasValue && usersById.TryGetValue(gate.AttestedByUserId.Value, out var atu)) gate.AttestedByUser = atu;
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
                if (rec.ChecklistQuestionId.HasValue && instQuestionsById.TryGetValue(rec.ChecklistQuestionId.Value, out var q)) rec.ChecklistQuestion = q;
                if (usersById.TryGetValue(rec.CreatedByUserId, out var u)) rec.CreatedByUser = u;
            }

            var subReqsById = UnitSubmissionRequests.ToDictionary(x => x.Id);
            var subRevsById = UnitSubmissionRevisions.ToDictionary(x => x.Id);
            var subAttsById = UnitSubmissionAttachments.ToDictionary(x => x.Id);

            foreach (var req in UnitSubmissionRequests)
            {
                if (auditsById.TryGetValue(req.AuditId, out var au)) req.Audit = au;
                if (unitsById.TryGetValue(req.OrganizationalUnitId, out var ou)) req.OrganizationalUnit = ou;
                if (usersById.TryGetValue(req.CreatedByUserId, out var cu)) req.CreatedByUser = cu;
                if (req.AcceptedByUserId.HasValue && usersById.TryGetValue(req.AcceptedByUserId.Value, out var abu)) req.AcceptedByUser = abu;
                if (req.LatestRevisionId.HasValue && subRevsById.TryGetValue(req.LatestRevisionId.Value, out var lr)) req.LatestRevision = lr;
                req.Revisions = UnitSubmissionRevisions.Where(r => r.SubmissionRequestId == req.Id).ToList();
                req.Attachments = UnitSubmissionAttachments.Where(a => a.SubmissionRequestId == req.Id).ToList();
                req.Events = UnitSubmissionEvents.Where(e => e.SubmissionRequestId == req.Id).ToList();
            }

            foreach (var rev in UnitSubmissionRevisions)
            {
                if (subReqsById.TryGetValue(rev.SubmissionRequestId, out var req)) rev.SubmissionRequest = req;
                if (rev.ParentRevisionId.HasValue && subRevsById.TryGetValue(rev.ParentRevisionId.Value, out var pr)) rev.ParentRevision = pr;
                if (usersById.TryGetValue(rev.CreatedByUserId, out var cu)) rev.CreatedByUser = cu;
                if (rev.SubmittedByUserId.HasValue && usersById.TryGetValue(rev.SubmittedByUserId.Value, out var su)) rev.SubmittedByUser = su;
                if (rev.ReviewStartedByUserId.HasValue && usersById.TryGetValue(rev.ReviewStartedByUserId.Value, out var rsu)) rev.ReviewStartedByUser = rsu;
                if (rev.ReviewedByUserId.HasValue && usersById.TryGetValue(rev.ReviewedByUserId.Value, out var rvu)) rev.ReviewedByUser = rvu;
                rev.Attachments = UnitSubmissionAttachments.Where(a => a.SubmissionRevisionId == rev.Id).ToList();
            }

            foreach (var att in UnitSubmissionAttachments)
            {
                if (subReqsById.TryGetValue(att.SubmissionRequestId, out var req)) att.SubmissionRequest = req;
                if (subRevsById.TryGetValue(att.SubmissionRevisionId, out var rev)) att.SubmissionRevision = rev;
                if (usersById.TryGetValue(att.UploadedByUserId, out var uu)) att.UploadedByUser = uu;
                if (att.RemovedByUserId.HasValue && usersById.TryGetValue(att.RemovedByUserId.Value, out var rmu)) att.RemovedByUser = rmu;
                if (att.PromotedEvidenceDocumentId.HasValue && docsById.TryGetValue(att.PromotedEvidenceDocumentId.Value, out var doc)) att.PromotedEvidenceDocument = doc;
                if (att.PromotedEvidenceVersionId.HasValue && versById.TryGetValue(att.PromotedEvidenceVersionId.Value, out var ver)) att.PromotedEvidenceVersion = ver;
                if (att.PromotedByUserId.HasValue && usersById.TryGetValue(att.PromotedByUserId.Value, out var pbu)) att.PromotedByUser = pbu;
                att.ScanEvents = UnitSubmissionAttachmentScanEvents.Where(se => se.AttachmentId == att.Id).ToList();
            }

            foreach (var se in UnitSubmissionAttachmentScanEvents)
            {
                if (subAttsById.TryGetValue(se.AttachmentId, out var att)) se.Attachment = att;
            }

            foreach (var ev in UnitSubmissionEvents)
            {
                if (subReqsById.TryGetValue(ev.SubmissionRequestId, out var req)) ev.SubmissionRequest = req;
                if (ev.SubmissionRevisionId.HasValue && subRevsById.TryGetValue(ev.SubmissionRevisionId.Value, out var rev)) ev.SubmissionRevision = rev;
                if (ev.AttachmentId.HasValue && subAttsById.TryGetValue(ev.AttachmentId.Value, out var att)) ev.Attachment = att;
                if (ev.ActorUserId.HasValue && usersById.TryGetValue(ev.ActorUserId.Value, out var au)) ev.ActorUser = au;
            }

            var roleAssignmentsById = UserRoleAssignments.ToDictionary(x => x.Id);
            foreach (var h in HealthCenterRepAssignments)
            {
                if (unitsById.TryGetValue(h.OrganizationalUnitId, out var ou)) h.OrganizationalUnit = ou;
                if (usersById.TryGetValue(h.UserId, out var u)) h.User = u;
                if (h.PreviousRepUserId.HasValue && usersById.TryGetValue(h.PreviousRepUserId.Value, out var pu)) h.PreviousRepUser = pu;
                if (usersById.TryGetValue(h.AssignedByUserId, out var abu)) h.AssignedByUser = abu;
                if (h.RevokedByUserId.HasValue && usersById.TryGetValue(h.RevokedByUserId.Value, out var rbu)) h.RevokedByUser = rbu;
                if (h.UserRoleAssignmentId.HasValue && roleAssignmentsById.TryGetValue(h.UserRoleAssignmentId.Value, out var ura)) h.UserRoleAssignment = ura;
            }
        }
    }

    public sealed class InMemoryIsoDbContext : IsoDbContext
    {
        public InMemoryIsoStore Store { get; }

        public InMemoryIsoDbContext(InMemoryIsoStore? store = null)
            : base(new DbContextOptionsBuilder<IsoDbContext>().Options)
        {
            Store = store ?? new InMemoryIsoStore();
            OrganizationalUnitsSet = new FakeDbSet<OrganizationalUnit>(Store.OrganizationalUnits);
            UsersSet = new FakeDbSet<User>(Store.Users);
            UserRoleAssignmentsSet = new FakeDbSet<UserRoleAssignment>(Store.UserRoleAssignments);
            QualityOfficerAppointmentsSet = new FakeDbSet<QualityOfficerAppointment>(Store.QualityOfficerAppointments);
            IsoStandardsSet = new FakeDbSet<IsoStandard>(Store.IsoStandards);
            IsoClausesSet = new FakeDbSet<IsoClause>(Store.IsoClauses);
            IsoRequirementsSet = new FakeDbSet<IsoRequirement>(Store.IsoRequirements);
            AuditCyclesSet = new FakeDbSet<AuditCycle>(Store.AuditCycles);
            AuditsSet = new FakeDbSet<Audit>(Store.Audits);
            WorkflowTransitionsSet = new FakeDbSet<WorkflowTransition>(Store.WorkflowTransitions);
            EvidenceDocumentsSet = new FakeDbSet<EvidenceDocument>(Store.EvidenceDocuments);
            EvidenceVersionsSet = new FakeDbSet<EvidenceVersion>(Store.EvidenceVersions);
            EvidenceRequirementMappingsSet = new FakeDbSet<EvidenceRequirementMapping>(Store.EvidenceRequirementMappings);
            AuditFindingsSet = new FakeDbSet<AuditFinding>(Store.AuditFindings);
            AuditScopeClassificationsSet = new FakeDbSet<AuditScopeClassification>(Store.AuditScopeClassifications);
            AuditScopeExemptionsSet = new FakeDbSet<AuditScopeExemption>(Store.AuditScopeExemptions);
            AuditScopeSnapshotsSet = new FakeDbSet<AuditScopeSnapshot>(Store.AuditScopeSnapshots);
            CatalogRatificationsSet = new FakeDbSet<CatalogRatification>(Store.CatalogRatifications);
            AuditFindingActionEventsSet = new FakeDbSet<AuditFindingActionEvent>(Store.AuditFindingActionEvents);
            AuditFindingActionProjectionsSet = new FakeDbSet<AuditFindingActionProjection>(Store.AuditFindingActionProjections);
            QualityPoliciesSet = new FakeDbSet<QualityPolicy>(Store.QualityPolicies);
            QualityPolicyVersionsSet = new FakeDbSet<QualityPolicyVersion>(Store.QualityPolicyVersions);
            QualityPolicyRequirementLinksSet = new FakeDbSet<QualityPolicyRequirementLink>(Store.QualityPolicyRequirementLinks);
            QualityPolicyAuditLinksSet = new FakeDbSet<QualityPolicyAuditLink>(Store.QualityPolicyAuditLinks);
            OfficialAuditReportsSet = new FakeDbSet<OfficialAuditReport>(Store.OfficialAuditReports);
            AiAnalysisRunsSet = new FakeDbSet<AiAnalysisRun>(Store.AiAnalysisRuns);
            AiAnalysisRunEvidenceVersionsSet = new FakeDbSet<AiAnalysisRunEvidenceVersion>(Store.AiAnalysisRunEvidenceVersions);
            AiFindingDraftsSet = new FakeDbSet<AiFindingDraft>(Store.AiFindingDrafts);
            AiAgentTracesSet = new FakeDbSet<AiAgentTrace>(Store.AiAgentTraces);
            AiDraftReviewDecisionsSet = new FakeDbSet<AiDraftReviewDecision>(Store.AiDraftReviewDecisions);
            InstitutionalChecklistsSet = new FakeDbSet<InstitutionalChecklist>(Store.InstitutionalChecklists);
            InstitutionalAuditDomainsSet = new FakeDbSet<InstitutionalAuditDomain>(Store.InstitutionalAuditDomains);
            InstitutionalChecklistQuestionsSet = new FakeDbSet<InstitutionalChecklistQuestion>(Store.InstitutionalChecklistQuestions);
            InstitutionalRequiredEvidenceItemsSet = new FakeDbSet<InstitutionalRequiredEvidenceItem>(Store.InstitutionalRequiredEvidenceItems);
            InstitutionalQuestionRequiredEvidencesSet = new FakeDbSet<InstitutionalQuestionRequiredEvidence>(Store.InstitutionalQuestionRequiredEvidences);
            AuditChecklistAssessmentsSet = new FakeDbSet<AuditChecklistAssessment>(Store.AuditChecklistAssessments);
            AuditChecklistEvidenceSlotObservationsSet = new FakeDbSet<AuditChecklistEvidenceSlotObservation>(Store.AuditChecklistEvidenceSlotObservations);
            AuditChecklistEvidenceLinksSet = new FakeDbSet<AuditChecklistEvidenceLink>(Store.AuditChecklistEvidenceLinks);
            AuditChecklistFindingLinksSet = new FakeDbSet<AuditChecklistFindingLink>(Store.AuditChecklistFindingLinks);
            InstitutionalHistoricalRecordsSet = new FakeDbSet<InstitutionalHistoricalRecord>(Store.InstitutionalHistoricalRecords);
            AuditAuthorizationGatesSet = new FakeDbSet<AuditAuthorizationGate>(Store.AuditAuthorizationGates);
            AuditAuthorizationGateEventsSet = new FakeDbSet<AuditAuthorizationGateEvent>(Store.AuditAuthorizationGateEvents);
            InstitutionalCycleConfigsSet = new FakeDbSet<InstitutionalCycleConfig>(Store.InstitutionalCycleConfigs);
            OfficialAuditReportRecommendationsSet = new FakeDbSet<OfficialAuditReportRecommendation>(Store.OfficialAuditReportRecommendations);
            UnitSubmissionRequestsSet = new FakeDbSet<UnitSubmissionRequest>(Store.UnitSubmissionRequests);
            UnitSubmissionRevisionsSet = new FakeDbSet<UnitSubmissionRevision>(Store.UnitSubmissionRevisions);
            UnitSubmissionAttachmentsSet = new FakeDbSet<UnitSubmissionAttachment>(Store.UnitSubmissionAttachments);
            UnitSubmissionAttachmentScanEventsSet = new FakeDbSet<UnitSubmissionAttachmentScanEvent>(Store.UnitSubmissionAttachmentScanEvents);
            UnitSubmissionEventsSet = new FakeDbSet<UnitSubmissionEvent>(Store.UnitSubmissionEvents);
            HealthCenterRepAssignmentsSet = new FakeDbSet<HealthCenterRepAssignment>(Store.HealthCenterRepAssignments);
            EvidenceSecurityScanEventsSet = new FakeDbSet<EvidenceSecurityScanEvent>(Store.EvidenceSecurityScanEvents);
            TrustedSecurityScannerIdentitiesSet = new FakeDbSet<TrustedSecurityScannerIdentity>(Store.TrustedSecurityScannerIdentities);
        }

        public override bool IsRealRelationalDatabase => false;
        public override bool SupportsEntityTracking => false;

        private FakeDbSet<OrganizationalUnit> OrganizationalUnitsSet { get; }
        private FakeDbSet<User> UsersSet { get; }
        private FakeDbSet<UserRoleAssignment> UserRoleAssignmentsSet { get; }
        private FakeDbSet<QualityOfficerAppointment> QualityOfficerAppointmentsSet { get; }
        private FakeDbSet<IsoStandard> IsoStandardsSet { get; }
        private FakeDbSet<IsoClause> IsoClausesSet { get; }
        private FakeDbSet<IsoRequirement> IsoRequirementsSet { get; }
        private FakeDbSet<AuditCycle> AuditCyclesSet { get; }
        private FakeDbSet<Audit> AuditsSet { get; }
        private FakeDbSet<WorkflowTransition> WorkflowTransitionsSet { get; }
        private FakeDbSet<EvidenceDocument> EvidenceDocumentsSet { get; }
        private FakeDbSet<EvidenceVersion> EvidenceVersionsSet { get; }
        private FakeDbSet<EvidenceRequirementMapping> EvidenceRequirementMappingsSet { get; }
        private FakeDbSet<AuditFinding> AuditFindingsSet { get; }
        private FakeDbSet<AuditScopeClassification> AuditScopeClassificationsSet { get; }
        private FakeDbSet<AuditScopeExemption> AuditScopeExemptionsSet { get; }
        private FakeDbSet<AuditScopeSnapshot> AuditScopeSnapshotsSet { get; }
        private FakeDbSet<CatalogRatification> CatalogRatificationsSet { get; }
        private FakeDbSet<AuditFindingActionEvent> AuditFindingActionEventsSet { get; }
        private FakeDbSet<AuditFindingActionProjection> AuditFindingActionProjectionsSet { get; }
        private FakeDbSet<QualityPolicy> QualityPoliciesSet { get; }
        private FakeDbSet<QualityPolicyVersion> QualityPolicyVersionsSet { get; }
        private FakeDbSet<QualityPolicyRequirementLink> QualityPolicyRequirementLinksSet { get; }
        private FakeDbSet<QualityPolicyAuditLink> QualityPolicyAuditLinksSet { get; }
        private FakeDbSet<OfficialAuditReport> OfficialAuditReportsSet { get; }
        private FakeDbSet<AiAnalysisRun> AiAnalysisRunsSet { get; }
        private FakeDbSet<AiAnalysisRunEvidenceVersion> AiAnalysisRunEvidenceVersionsSet { get; }
        private FakeDbSet<AiFindingDraft> AiFindingDraftsSet { get; }
        private FakeDbSet<AiAgentTrace> AiAgentTracesSet { get; }
        private FakeDbSet<AiDraftReviewDecision> AiDraftReviewDecisionsSet { get; }
        private FakeDbSet<InstitutionalChecklist> InstitutionalChecklistsSet { get; }
        private FakeDbSet<InstitutionalAuditDomain> InstitutionalAuditDomainsSet { get; }
        private FakeDbSet<InstitutionalChecklistQuestion> InstitutionalChecklistQuestionsSet { get; }
        private FakeDbSet<InstitutionalRequiredEvidenceItem> InstitutionalRequiredEvidenceItemsSet { get; }
        private FakeDbSet<InstitutionalQuestionRequiredEvidence> InstitutionalQuestionRequiredEvidencesSet { get; }
        private FakeDbSet<AuditChecklistAssessment> AuditChecklistAssessmentsSet { get; }
        private FakeDbSet<AuditChecklistEvidenceSlotObservation> AuditChecklistEvidenceSlotObservationsSet { get; }
        private FakeDbSet<AuditChecklistEvidenceLink> AuditChecklistEvidenceLinksSet { get; }
        private FakeDbSet<AuditChecklistFindingLink> AuditChecklistFindingLinksSet { get; }
        private FakeDbSet<InstitutionalHistoricalRecord> InstitutionalHistoricalRecordsSet { get; }
        private FakeDbSet<AuditAuthorizationGate> AuditAuthorizationGatesSet { get; }
        private FakeDbSet<AuditAuthorizationGateEvent> AuditAuthorizationGateEventsSet { get; }
        private FakeDbSet<InstitutionalCycleConfig> InstitutionalCycleConfigsSet { get; }
        private FakeDbSet<OfficialAuditReportRecommendation> OfficialAuditReportRecommendationsSet { get; }
        private FakeDbSet<UnitSubmissionRequest> UnitSubmissionRequestsSet { get; }
        private FakeDbSet<UnitSubmissionRevision> UnitSubmissionRevisionsSet { get; }
        private FakeDbSet<UnitSubmissionAttachment> UnitSubmissionAttachmentsSet { get; }
        private FakeDbSet<UnitSubmissionAttachmentScanEvent> UnitSubmissionAttachmentScanEventsSet { get; }
        private FakeDbSet<UnitSubmissionEvent> UnitSubmissionEventsSet { get; }
        private FakeDbSet<HealthCenterRepAssignment> HealthCenterRepAssignmentsSet { get; }
        private FakeDbSet<EvidenceSecurityScanEvent> EvidenceSecurityScanEventsSet { get; }
        private FakeDbSet<TrustedSecurityScannerIdentity> TrustedSecurityScannerIdentitiesSet { get; }

        public override DbSet<OrganizationalUnit> OrganizationalUnits => OrganizationalUnitsSet;
        public override DbSet<User> Users => UsersSet;
        public override DbSet<UserRoleAssignment> UserRoleAssignments => UserRoleAssignmentsSet;
        public override DbSet<QualityOfficerAppointment> QualityOfficerAppointments => QualityOfficerAppointmentsSet;
        public override DbSet<IsoStandard> IsoStandards => IsoStandardsSet;
        public override DbSet<IsoClause> IsoClauses => IsoClausesSet;
        public override DbSet<IsoRequirement> IsoRequirements => IsoRequirementsSet;
        public override DbSet<AuditCycle> AuditCycles => AuditCyclesSet;
        public override DbSet<Audit> Audits => AuditsSet;
        public override DbSet<WorkflowTransition> WorkflowTransitions => WorkflowTransitionsSet;
        public override DbSet<EvidenceDocument> EvidenceDocuments => EvidenceDocumentsSet;
        public override DbSet<EvidenceVersion> EvidenceVersions => EvidenceVersionsSet;
        public override DbSet<EvidenceRequirementMapping> EvidenceRequirementMappings => EvidenceRequirementMappingsSet;
        public override DbSet<AuditFinding> AuditFindings => AuditFindingsSet;
        public override DbSet<AuditScopeClassification> AuditScopeClassifications => AuditScopeClassificationsSet;
        public override DbSet<AuditScopeExemption> AuditScopeExemptions => AuditScopeExemptionsSet;
        public override DbSet<AuditScopeSnapshot> AuditScopeSnapshots => AuditScopeSnapshotsSet;
        public override DbSet<CatalogRatification> CatalogRatifications => CatalogRatificationsSet;
        public override DbSet<AuditFindingActionEvent> AuditFindingActionEvents => AuditFindingActionEventsSet;
        public override DbSet<AuditFindingActionProjection> AuditFindingActionProjections => AuditFindingActionProjectionsSet;
        public override DbSet<QualityPolicy> QualityPolicies => QualityPoliciesSet;
        public override DbSet<QualityPolicyVersion> QualityPolicyVersions => QualityPolicyVersionsSet;
        public override DbSet<QualityPolicyRequirementLink> QualityPolicyRequirementLinks => QualityPolicyRequirementLinksSet;
        public override DbSet<QualityPolicyAuditLink> QualityPolicyAuditLinks => QualityPolicyAuditLinksSet;
        public override DbSet<OfficialAuditReport> OfficialAuditReports => OfficialAuditReportsSet;
        public override DbSet<AiAnalysisRun> AiAnalysisRuns => AiAnalysisRunsSet;
        public override DbSet<AiAnalysisRunEvidenceVersion> AiAnalysisRunEvidenceVersions => AiAnalysisRunEvidenceVersionsSet;
        public override DbSet<AiFindingDraft> AiFindingDrafts => AiFindingDraftsSet;
        public override DbSet<AiAgentTrace> AiAgentTraces => AiAgentTracesSet;
        public override DbSet<AiDraftReviewDecision> AiDraftReviewDecisions => AiDraftReviewDecisionsSet;
        public override DbSet<InstitutionalChecklist> InstitutionalChecklists => InstitutionalChecklistsSet;
        public override DbSet<InstitutionalAuditDomain> InstitutionalAuditDomains => InstitutionalAuditDomainsSet;
        public override DbSet<InstitutionalChecklistQuestion> InstitutionalChecklistQuestions => InstitutionalChecklistQuestionsSet;
        public override DbSet<InstitutionalRequiredEvidenceItem> InstitutionalRequiredEvidenceItems => InstitutionalRequiredEvidenceItemsSet;
        public override DbSet<InstitutionalQuestionRequiredEvidence> InstitutionalQuestionRequiredEvidences => InstitutionalQuestionRequiredEvidencesSet;
        public override DbSet<AuditChecklistAssessment> AuditChecklistAssessments => AuditChecklistAssessmentsSet;
        public override DbSet<AuditChecklistEvidenceSlotObservation> AuditChecklistEvidenceSlotObservations => AuditChecklistEvidenceSlotObservationsSet;
        public override DbSet<AuditChecklistEvidenceLink> AuditChecklistEvidenceLinks => AuditChecklistEvidenceLinksSet;
        public override DbSet<AuditChecklistFindingLink> AuditChecklistFindingLinks => AuditChecklistFindingLinksSet;
        public override DbSet<InstitutionalHistoricalRecord> InstitutionalHistoricalRecords => InstitutionalHistoricalRecordsSet;
        public override DbSet<AuditAuthorizationGate> AuditAuthorizationGates => AuditAuthorizationGatesSet;
        public override DbSet<AuditAuthorizationGateEvent> AuditAuthorizationGateEvents => AuditAuthorizationGateEventsSet;
        public override DbSet<InstitutionalCycleConfig> InstitutionalCycleConfigs => InstitutionalCycleConfigsSet;
        public override DbSet<OfficialAuditReportRecommendation> OfficialAuditReportRecommendations => OfficialAuditReportRecommendationsSet;
        public override DbSet<UnitSubmissionRequest> UnitSubmissionRequests => UnitSubmissionRequestsSet;
        public override DbSet<UnitSubmissionRevision> UnitSubmissionRevisions => UnitSubmissionRevisionsSet;
        public override DbSet<UnitSubmissionAttachment> UnitSubmissionAttachments => UnitSubmissionAttachmentsSet;
        public override DbSet<UnitSubmissionAttachmentScanEvent> UnitSubmissionAttachmentScanEvents => UnitSubmissionAttachmentScanEventsSet;
        public override DbSet<UnitSubmissionEvent> UnitSubmissionEvents => UnitSubmissionEventsSet;
        public override DbSet<HealthCenterRepAssignment> HealthCenterRepAssignments => HealthCenterRepAssignmentsSet;
        public override DbSet<EvidenceSecurityScanEvent> EvidenceSecurityScanEvents => EvidenceSecurityScanEventsSet;
        public override DbSet<TrustedSecurityScannerIdentity> TrustedSecurityScannerIdentities => TrustedSecurityScannerIdentitiesSet;

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            // Explicitly keep zero relational / PostgreSQL provider in this test double.
        }

        public override int SaveChanges()
        {
            Store.FixupNavigations();
            return 1;
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess) => SaveChanges();

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Store.FixupNavigations();
            return Task.FromResult(1);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
            => SaveChangesAsync(cancellationToken);

        public void SeedBasicHealthCenterScenario(
            out Guid qmUserId,
            out Guid unitId,
            out Guid standardId,
            out Guid clause1Id,
            out Guid req1Id,
            out Guid req2Id,
            out Guid req3Id)
        {
            qmUserId = Guid.NewGuid();
            unitId = Guid.NewGuid();
            standardId = Guid.NewGuid();
            clause1Id = Guid.NewGuid();
            req1Id = Guid.NewGuid();
            req2Id = Guid.NewGuid();
            req3Id = Guid.NewGuid();

            Store.Users.Add(new User
            {
                Id = qmUserId,
                Username = "qm.zarqa",
                Email = "qm@zu.edu.jo",
                FullNameAr = "أ.د. مدير الجودة",
                FullNameEn = "Quality Manager",
                IsActive = true
            });
            Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = qmUserId,
                RoleName = QualityManagerAuthorizationGuard.QualityManagerRole
            });

            Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = unitId,
                Code = "HEALTH_CENTER",
                NameAr = "المركز الصحي الجامعي",
                NameEn = "University Health Center",
                UnitType = "HealthCenter",
                IsActive = true
            });

            Store.IsoStandards.Add(new IsoStandard
            {
                Id = standardId,
                Code = "ISO 21001:2018",
                TitleAr = "نظام إدارة المؤسسات التعليمية",
                TitleEn = "Educational Organizations Management System",
                VersionYear = 2018,
                IsActive = true
            });

            Store.IsoClauses.Add(new IsoClause
            {
                Id = clause1Id,
                IsoStandardId = standardId,
                ClauseNumber = "4.1",
                TitleAr = "فهم المؤسسة وسياقها",
                TitleEn = "Understanding the organization and its context"
            });

            Store.IsoRequirements.AddRange(new[]
            {
                new IsoRequirement
                {
                    Id = req1Id,
                    IsoClauseId = clause1Id,
                    RequirementCode = "REQ-4.1.1",
                    DescriptionAr = "تحديد القضايا الداخلية والخارجية المؤثرة على خدمات المركز الصحي.",
                    DescriptionEn = "Determine internal and external issues relevant to health center services.",
                    IsMandatory = true
                },
                new IsoRequirement
                {
                    Id = req2Id,
                    IsoClauseId = clause1Id,
                    RequirementCode = "REQ-4.1.2",
                    DescriptionAr = "توثيق إجراءات السلامة السريرية ومكافحة العدوى.",
                    DescriptionEn = "Document clinical safety and infection control procedures.",
                    IsMandatory = true
                },
                new IsoRequirement
                {
                    Id = req3Id,
                    IsoClauseId = clause1Id,
                    RequirementCode = "REQ-4.1.3",
                    DescriptionAr = "متابعة السجلات التدريبية للكوادر الطبية.",
                    DescriptionEn = "Maintain medical staff training records.",
                    IsMandatory = false
                }
            });

            Store.AuditCycles.Add(new AuditCycle
            {
                Id = Guid.NewGuid(),
                Code = "2026-C1",
                NameAr = "الدورة الأولى 2026",
                NameEn = "Cycle 1 - 2026",
                StartDate = DateTime.UtcNow.AddDays(-15),
                EndDate = DateTime.UtcNow.AddDays(45),
                IsActive = true
            });

            Store.FixupNavigations();
        }

        public Guid SeedLeadAuditorUser(Guid? assignedByUserId = null, Guid? scopedUnitId = null)
        {
            var leadUserId = Guid.NewGuid();
            var suffix = leadUserId.ToString("N")[..6];
            Store.Users.Add(new User
            {
                Id = leadUserId,
                Username = $"lead.auditor.{suffix}",
                Email = $"lead.{suffix}@zu.edu.jo",
                FullNameAr = "المدقق الرئيس المعتمد",
                FullNameEn = "Assigned Lead Auditor",
                IsActive = true
            });
            Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = leadUserId,
                RoleName = "ROLE_LEAD_AUDITOR",
                OrganizationalUnitId = scopedUnitId,
                AssignedByUserId = assignedByUserId
            });
            Store.FixupNavigations();
            return leadUserId;
        }
    }

    internal interface IInMemoryQueryableSource
    {
        IQueryable AsSnapshotQueryable();
        Type QueryableType { get; }
    }

    public sealed class FakeDbSet<TEntity> : DbSet<TEntity>, IQueryable<TEntity>, IAsyncEnumerable<TEntity>, IInMemoryQueryableSource
        where TEntity : class
    {
        private readonly List<TEntity> _data;
        private readonly FakeAsyncQueryProvider<TEntity> _provider;
        private readonly Expression _expression;

        public FakeDbSet(List<TEntity> backingList)
        {
            _data = backingList;
            _provider = new FakeAsyncQueryProvider<TEntity>(this);
            _expression = Expression.Constant(this);
        }

        IQueryable IInMemoryQueryableSource.AsSnapshotQueryable() => _data.ToList().AsQueryable();
        Type IInMemoryQueryableSource.QueryableType => typeof(IQueryable<TEntity>);

        public override Microsoft.EntityFrameworkCore.Metadata.IEntityType EntityType => null!;

        Type IQueryable.ElementType => typeof(TEntity);
        Expression IQueryable.Expression => _expression;
        IQueryProvider IQueryable.Provider => _provider;

        public IEnumerator<TEntity> GetEnumerator() => _data.ToList().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => new FakeAsyncEnumerator<TEntity>(_data.ToList().GetEnumerator());

        public override EntityEntry<TEntity> Add(TEntity entity)
        {
            if (!_data.Contains(entity)) _data.Add(entity);
            return null!;
        }

        public override ValueTask<EntityEntry<TEntity>> AddAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (!_data.Contains(entity)) _data.Add(entity);
            return ValueTask.FromResult<EntityEntry<TEntity>>(null!);
        }

        public override void AddRange(params TEntity[] entities) => AddRange((IEnumerable<TEntity>)entities);

        public override void AddRange(IEnumerable<TEntity> entities)
        {
            foreach (var e in entities)
            {
                if (!_data.Contains(e)) _data.Add(e);
            }
        }

        public override Task AddRangeAsync(params TEntity[] entities) => AddRangeAsync((IEnumerable<TEntity>)entities);

        public override Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        {
            AddRange(entities);
            return Task.CompletedTask;
        }

        public override EntityEntry<TEntity> Remove(TEntity entity)
        {
            _data.Remove(entity);
            return null!;
        }

        public override void RemoveRange(params TEntity[] entities) => RemoveRange((IEnumerable<TEntity>)entities);

        public override void RemoveRange(IEnumerable<TEntity> entities)
        {
            foreach (var e in entities.ToList()) _data.Remove(e);
        }

        public override EntityEntry<TEntity> Attach(TEntity entity) => null!;
        public override EntityEntry<TEntity> Update(TEntity entity) => null!;

        public override TEntity? Find(params object?[]? keyValues)
        {
            if (keyValues == null || keyValues.Length == 0 || keyValues[0] == null) return null;
            var target = keyValues[0];
            var keyProp = typeof(TEntity).GetProperties()
                .FirstOrDefault(p => p.GetCustomAttribute<KeyAttribute>() != null || string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase));
            if (keyProp == null) return null;
            return _data.FirstOrDefault(e => Equals(keyProp.GetValue(e), target));
        }

        public override ValueTask<TEntity?> FindAsync(params object?[]? keyValues)
            => ValueTask.FromResult(Find(keyValues));

        public override ValueTask<TEntity?> FindAsync(object?[]? keyValues, CancellationToken cancellationToken)
            => ValueTask.FromResult(Find(keyValues));
    }

    internal sealed class FakeAsyncQueryProvider<TEntity> : IAsyncQueryProvider where TEntity : class
    {
        private readonly FakeDbSet<TEntity> _set;

        public FakeAsyncQueryProvider(FakeDbSet<TEntity> set)
        {
            _set = set;
        }

        public IQueryable CreateQuery(Expression expression)
        {
            var elementType = expression.Type.GetGenericArguments().FirstOrDefault() ?? typeof(TEntity);
            var queryType = typeof(FakeAsyncEnumerable<>).MakeGenericType(elementType);
            return (IQueryable)Activator.CreateInstance(queryType, this, expression)!;
        }

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
            => new FakeAsyncEnumerable<TElement>(this, expression);

        public object? Execute(Expression expression)
        {
            var rewritten = new EfQueryExpressionRewriter().Visit(expression)!;
            var rootSnapshot = ((IInMemoryQueryableSource)_set).AsSnapshotQueryable();
            return rootSnapshot.Provider.Execute(rewritten);
        }

        public TResult Execute<TResult>(Expression expression)
        {
            var rewritten = new EfQueryExpressionRewriter().Visit(expression)!;
            var rootSnapshot = ((IInMemoryQueryableSource)_set).AsSnapshotQueryable();
            return rootSnapshot.Provider.Execute<TResult>(rewritten);
        }

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var resultType = typeof(TResult);
            if (resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var innerType = resultType.GetGenericArguments()[0];
                var rewritten = new EfQueryExpressionRewriter().Visit(expression)!;
                var rootSnapshot = ((IInMemoryQueryableSource)_set).AsSnapshotQueryable();
                var value = rootSnapshot.Provider.Execute(rewritten);
                var fromResult = typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(innerType);
                return (TResult)fromResult.Invoke(null, new[] { value })!;
            }

            if (resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>))
            {
                var elementType = resultType.GetGenericArguments()[0];
                var enumType = typeof(FakeAsyncEnumerable<>).MakeGenericType(elementType);
                return (TResult)Activator.CreateInstance(enumType, this, expression)!;
            }

            return Execute<TResult>(expression);
        }
    }

    internal sealed class FakeAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IOrderedQueryable<T>
    {
        private readonly IAsyncQueryProvider _provider;
        private readonly Expression _expression;

        public FakeAsyncEnumerable(IAsyncQueryProvider provider, Expression expression)
            : base(expression)
        {
            _provider = provider;
            _expression = expression;
        }

        IQueryProvider IQueryable.Provider => _provider;

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            var seq = _provider.Execute<IEnumerable<T>>(_expression) ?? Enumerable.Empty<T>();
            return new FakeAsyncEnumerator<T>(seq.ToList().GetEnumerator());
        }
    }

    internal sealed class FakeAsyncEnumerator<T> : IAsyncEnumerator<T>
    {
        private readonly IEnumerator<T> _inner;
        public FakeAsyncEnumerator(IEnumerator<T> inner) => _inner = inner;
        public T Current => _inner.Current;
        public ValueTask DisposeAsync() { _inner.Dispose(); return ValueTask.CompletedTask; }
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(_inner.MoveNext());
    }

    internal sealed class EfQueryExpressionRewriter : ExpressionVisitor
    {
        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (node.Value is IInMemoryQueryableSource src)
            {
                return Expression.Constant(src.AsSnapshotQueryable(), src.QueryableType);
            }
            return base.VisitConstant(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
            {
                var name = node.Method.Name;
                if (name is nameof(EntityFrameworkQueryableExtensions.Include)
                    or nameof(EntityFrameworkQueryableExtensions.ThenInclude)
                    or nameof(EntityFrameworkQueryableExtensions.AsNoTracking)
                    or nameof(EntityFrameworkQueryableExtensions.AsTracking)
                    or nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution)
                    or nameof(EntityFrameworkQueryableExtensions.TagWith)
                    or nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters)
                    or nameof(EntityFrameworkQueryableExtensions.IgnoreAutoIncludes))
                {
                    return Visit(node.Arguments[0])!;
                }
            }

            return base.VisitMethodCall(node);
        }
    }

    public sealed class InMemoryApiWebApplicationFactory : WebApplicationFactory<Program>
    {
        public InMemoryIsoStore Store { get; } = new();
        public string TempStorageRoot { get; }

        public const string TestJwtSecret = "TestFixture_Dev04_MockKey_AtLeast32BytesLong_2026!";

        public InMemoryApiWebApplicationFactory()
        {
            TempStorageRoot = Path.Combine(Path.GetTempPath(), "zu_iso_dev04_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(TempStorageRoot);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("JwtSettings:SecretKey", TestJwtSecret);
            builder.UseSetting("JwtSettings:Issuer", "ZU.IsoSystem.Api");
            builder.UseSetting("JwtSettings:Audience", "ZU.IsoSystem.Client");
            builder.UseSetting("V1WorkspaceSettings:StorageRootPath", TempStorageRoot);
            builder.UseSetting("EvidenceSettings:EvidenceRootPath", TempStorageRoot);

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<IsoDbContext>>();
                services.RemoveAll<IsoDbContext>();
                services.AddSingleton(Store);
                services.AddScoped<IsoDbContext>(sp => new InMemoryIsoDbContext(sp.GetRequiredService<InMemoryIsoStore>()));
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && Directory.Exists(TempStorageRoot))
            {
                try { Directory.Delete(TempStorageRoot, recursive: true); } catch { }
            }
        }
    }
}
