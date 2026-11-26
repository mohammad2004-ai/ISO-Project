using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Services.Compliance
{
    public sealed class LegacyAuditChecklistBackfillService : ILegacyAuditChecklistBackfillService
    {
        private const string SoleV1ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK";
        private const string SoleV1ChecklistVersion = "1.0";

        private readonly IsoDbContext _db;
        private readonly IJsonStore? _jsonStore;
        private readonly IJsonIntegrityValidator? _integrityValidator;

        public LegacyAuditChecklistBackfillService(
            IsoDbContext db,
            IJsonTransactionManager? transactionManager = null,
            IJsonStore? jsonStore = null,
            IJsonIntegrityValidator? integrityValidator = null)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _ = transactionManager;
            _jsonStore = jsonStore;
            _integrityValidator = integrityValidator;
        }

        public async Task<AuditChecklistBackfillDryRunReport> RunDryRunAsync(CancellationToken cancellationToken = default)
        {
            return await BuildDryRunReportInternalAsync(cancellationToken);
        }

        public async Task<AuditChecklistBackfillExecutionResult> ExecuteApprovedBackfillAsync(
            AuditChecklistBackfillApprovalRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || !request.ExplicitlyApproved)
            {
                throw new TransitionValidationException(
                    "BACKFILL_APPROVAL_REQUIRED",
                    "يتطلب تنفيذ الربط التاريخي لقوائم التدقيق موافقة صريحة (ExplicitlyApproved = true).");
            }

            if (string.IsNullOrWhiteSpace(request.ExpectedDryRunFingerprint))
            {
                throw new TransitionValidationException(
                    "BACKFILL_FINGERPRINT_REQUIRED",
                    "يتطلب تنفيذ الربط التاريخي تمرير بصمة الفحص المسبق (ExpectedDryRunFingerprint).");
            }

            if (request.ApprovingUserId == Guid.Empty)
            {
                throw new TransitionValidationException(
                    "BACKFILL_APPROVER_REQUIRED",
                    "معرف المستخدم المعتمد للتنفيذ مفقود أو غير صالح.");
            }

            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, request.ApprovingUserId);

            if (!_db.IsJsonStorage || !_db.SupportsTransactions)
            {
                throw new InvalidOperationException("LegacyAuditChecklistBackfillService requires a native JSON storage context with transaction support.");
            }

            if (_jsonStore == null || _integrityValidator == null)
            {
                throw new InvalidOperationException("IJsonStore and IJsonIntegrityValidator are required for fail-closed post-commit integrity verification.");
            }

            await using IDbContextTransaction? dbTx = await _db.BeginStorageTransactionAsync(cancellationToken);
            if (dbTx is not IJsonTransactionSession tx || !_db.HasActiveStorageTransaction)
            {
                if (dbTx != null)
                {
                    await dbTx.RollbackAsync(CancellationToken.None);
                }
                throw new InvalidOperationException("Context-owned IJsonTransactionSession could not be established.");
            }

            JsonIsoStateSnapshot detachedPreCommitSnapshot = CloneDetachedSnapshot(_jsonStore.CommittedState);
            List<Guid> boundIds;
            AuditChecklistBackfillDryRunReport freshPlan;
            List<AuditChecklistBackfillItem> eligibleItems;

            try
            {
                // Revalidate active Quality Manager authorization inside the transaction against WorkingState
                await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, request.ApprovingUserId);

                freshPlan = await BuildDryRunReportInternalAsync(cancellationToken);
                if (!string.Equals(freshPlan.DryRunFingerprint, request.ExpectedDryRunFingerprint.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync(cancellationToken);
                    throw new TransitionValidationException(
                        "BACKFILL_FINGERPRINT_MISMATCH",
                        "تغيرت حالة البيانات منذ الفحص المسبق؛ البصمة المعتمدة لا تطابق الحالة الحالية.");
                }

                if (freshPlan.HasBlockingOutcomes)
                {
                    await tx.RollbackAsync(cancellationToken);
                    throw new TransitionValidationException(
                        "BACKFILL_BLOCKING_OUTCOMES_EXIST",
                        "لا يمكن تنفيذ الربط الآلي مع وجود حالات تعارض أو عناصر مفقودة أو حالات تتطلب مراجعة يدوية.");
                }

                eligibleItems = freshPlan.Audits
                    .Where(a => (a.Outcome == AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS ||
                                 a.Outcome == AuditChecklistResolutionOutcome.RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE) &&
                                a.CurrentInstitutionalChecklistId == null &&
                                a.CandidateChecklistId.HasValue)
                    .OrderBy(a => a.AuditId)
                    .ToList();

                boundIds = new List<Guid>(eligibleItems.Count);
                if (eligibleItems.Count == 0)
                {
                    // Idempotent no-op: roll back empty transaction without writing WAL or collection files
                    await tx.RollbackAsync(cancellationToken);
                }
                else
                {
                    var targetMap = eligibleItems.ToDictionary(x => x.AuditId, x => x.CandidateChecklistId!.Value);
                    var targetAuditIds = targetMap.Keys.ToList();
                    var auditsToBind = await _db.Audits
                        .Where(a => targetAuditIds.Contains(a.Id))
                        .OrderBy(a => a.Id)
                        .ToListAsync(cancellationToken);

                    foreach (var audit in auditsToBind)
                    {
                        if (audit.InstitutionalChecklistId.HasValue)
                        {
                            await tx.RollbackAsync(cancellationToken);
                            throw new TransitionValidationException(
                                "BACKFILL_UNEXPECTED_EXISTING_BINDING",
                                $"عملية التدقيق '{audit.Id}' مرتبطة مسبقاً بقائمة تدقيق.");
                        }

                        audit.InstitutionalChecklistId = targetMap[audit.Id];
                        boundIds.Add(audit.Id);
                    }

                    await _db.SaveChangesAsync(cancellationToken);
                    await tx.CommitAsync(cancellationToken);
                }
            }
            catch
            {
                if (!tx.IsCompleted)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                }
                throw;
            }

            var committedAfter = _jsonStore.CommittedState;
            if (boundIds.Count > 0)
            {
                _integrityValidator.ValidateCommit(detachedPreCommitSnapshot, committedAfter);
            }

            var report = _integrityValidator.InspectIntegrity(committedAfter);
            var integritySummary = report.IsValid
                ? "OK (0 integrity errors)"
                : string.Join(" | ", report.Errors);
            if (!report.IsValid)
            {
                throw new InvalidOperationException($"Post-commit integrity inspection failed: {integritySummary}");
            }

            return new AuditChecklistBackfillExecutionResult
            {
                Executed = boundIds.Count > 0,
                ApprovedDryRunFingerprint = freshPlan.DryRunFingerprint,
                ApprovingUserId = request.ApprovingUserId,
                ExecutedAtUtc = DateTime.UtcNow,
                TotalAudits = freshPlan.TotalAudits,
                AlreadyBoundCount = freshPlan.AlreadyBound,
                BoundFromArtifactsCount = eligibleItems.Count(i => i.Outcome == AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS),
                BoundBySoleV1RuleCount = eligibleItems.Count(i => i.Outcome == AuditChecklistResolutionOutcome.RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE),
                NoCatalogueApplicableCount = freshPlan.NoCatalogueApplicable,
                BoundAuditIds = boundIds.OrderBy(id => id).ToList(),
                PostCommitIntegrityPassed = report.IsValid,
                PostCommitIntegritySummary = integritySummary
            };
        }

        private static JsonIsoStateSnapshot CloneDetachedSnapshot(JsonIsoStateSnapshot source)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(source, JsonEntitySerializer.SerializerOptions);
            return JsonSerializer.Deserialize<JsonIsoStateSnapshot>(bytes, JsonEntitySerializer.SerializerOptions)
                ?? throw new InvalidOperationException("Failed to materialize detached pre-commit JSON snapshot.");
        }

        private async Task<AuditChecklistBackfillDryRunReport> BuildDryRunReportInternalAsync(CancellationToken cancellationToken)
        {
            var audits = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .AsNoTracking()
                .OrderBy(a => a.Id)
                .ToListAsync(cancellationToken);

            var checklistsById = (await _db.InstitutionalChecklists.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(c => c.Id);
            var domainsById = (await _db.InstitutionalAuditDomains.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(d => d.Id);
            var questionsById = (await _db.InstitutionalChecklistQuestions.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(q => q.Id);
            var evItemsById = (await _db.InstitutionalRequiredEvidenceItems.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(e => e.Id);

            var assessmentsByAudit = (await _db.AuditChecklistAssessments.AsNoTracking().ToListAsync(cancellationToken))
                .GroupBy(a => a.AuditId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var observationsByAudit = (await _db.AuditChecklistEvidenceSlotObservations.AsNoTracking().ToListAsync(cancellationToken))
                .GroupBy(o => o.AuditId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var evLinksByAudit = (await _db.AuditChecklistEvidenceLinks.AsNoTracking().ToListAsync(cancellationToken))
                .GroupBy(l => l.AuditId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var findingLinksByAudit = (await _db.AuditChecklistFindingLinks.AsNoTracking().ToListAsync(cancellationToken))
                .GroupBy(fl => fl.AuditId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var findingsByAudit = (await _db.AuditFindings.AsNoTracking().ToListAsync(cancellationToken))
                .GroupBy(f => f.AuditId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var recommendationsByAudit = (await _db.OfficialAuditReportRecommendations.AsNoTracking().ToListAsync(cancellationToken))
                .GroupBy(r => r.AuditId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var finalizedReportsByAudit = (await _db.OfficialAuditReports.AsNoTracking()
                    .Where(r => r.ReportStatus == "Finalized")
                    .ToListAsync(cancellationToken))
                .GroupBy(r => r.AuditId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var items = new List<AuditChecklistBackfillItem>(audits.Count);
            foreach (var audit in audits)
            {
                items.Add(EvaluateSingleAudit(
                    audit,
                    checklistsById,
                    domainsById,
                    questionsById,
                    evItemsById,
                    assessmentsByAudit.GetValueOrDefault(audit.Id) ?? new(),
                    observationsByAudit.GetValueOrDefault(audit.Id) ?? new(),
                    evLinksByAudit.GetValueOrDefault(audit.Id) ?? new(),
                    findingLinksByAudit.GetValueOrDefault(audit.Id) ?? new(),
                    findingsByAudit.GetValueOrDefault(audit.Id) ?? new(),
                    recommendationsByAudit.GetValueOrDefault(audit.Id) ?? new(),
                    finalizedReportsByAudit.GetValueOrDefault(audit.Id) ?? new()));
            }

            var fingerprint = ComputeDryRunFingerprint(checklistsById, items);

            return new AuditChecklistBackfillDryRunReport
            {
                TotalAudits = items.Count,
                AlreadyBound = items.Count(i => i.Outcome == AuditChecklistResolutionOutcome.ALREADY_BOUND),
                ResolvableFromArtifacts = items.Count(i => i.Outcome == AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS),
                ResolvableBySoleV1Rule = items.Count(i => i.Outcome == AuditChecklistResolutionOutcome.RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE),
                ConflictingReferences = items.Count(i => i.Outcome == AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES),
                MissingChild = items.Count(i => i.Outcome == AuditChecklistResolutionOutcome.MISSING_CHILD),
                ManualReviewRequired = items.Count(i => i.Outcome == AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED),
                NoCatalogueApplicable = items.Count(i => i.Outcome == AuditChecklistResolutionOutcome.NO_CATALOGUE_APPLICABLE),
                DryRunFingerprint = fingerprint,
                Audits = items
            };
        }

        private static AuditChecklistBackfillItem EvaluateSingleAudit(
            Audit audit,
            IReadOnlyDictionary<Guid, InstitutionalChecklist> checklistsById,
            IReadOnlyDictionary<Guid, InstitutionalAuditDomain> domainsById,
            IReadOnlyDictionary<Guid, InstitutionalChecklistQuestion> questionsById,
            IReadOnlyDictionary<Guid, InstitutionalRequiredEvidenceItem> evItemsById,
            List<AuditChecklistAssessment> assessments,
            List<AuditChecklistEvidenceSlotObservation> observations,
            List<AuditChecklistEvidenceLink> evLinks,
            List<AuditChecklistFindingLink> findingLinks,
            List<AuditFinding> findings,
            List<OfficialAuditReportRecommendation> recommendations,
            List<OfficialAuditReport> finalizedReports)
        {
            var authoritativeIds = new HashSet<Guid>();
            var artifactOnlyIds = new HashSet<Guid>();
            var referenceSources = new SortedSet<string>(StringComparer.Ordinal);
            var missingChildren = new SortedSet<string>(StringComparer.Ordinal);
            var versionMismatches = new List<string>();
            var unitCode = audit.OrganizationalUnit?.Code ?? string.Empty;

            if (audit.InstitutionalChecklistId.HasValue)
            {
                referenceSources.Add($"Audit.InstitutionalChecklistId:{audit.InstitutionalChecklistId.Value}");
                if (!checklistsById.ContainsKey(audit.InstitutionalChecklistId.Value))
                {
                    missingChildren.Add($"InstitutionalChecklist:{audit.InstitutionalChecklistId.Value}");
                }
                else
                {
                    authoritativeIds.Add(audit.InstitutionalChecklistId.Value);
                }
            }

            foreach (var ass in assessments.OrderBy(a => a.Id))
            {
                referenceSources.Add($"Assessment:{ass.Id}:Checklist:{ass.ChecklistId}:Question:{ass.QuestionId}");
                if (!checklistsById.TryGetValue(ass.ChecklistId, out var assChk))
                {
                    missingChildren.Add($"InstitutionalChecklist:{ass.ChecklistId}");
                }
                else
                {
                    authoritativeIds.Add(ass.ChecklistId);
                    artifactOnlyIds.Add(ass.ChecklistId);
                    if (!string.Equals(ass.ChecklistVersion, assChk.Version, StringComparison.Ordinal))
                    {
                        versionMismatches.Add($"Assessment:{ass.Id} expected '{assChk.Version}' got '{ass.ChecklistVersion}'");
                    }
                }

                if (!questionsById.TryGetValue(ass.QuestionId, out var q))
                {
                    missingChildren.Add($"ChecklistQuestion:{ass.QuestionId}");
                }
                else if (!domainsById.TryGetValue(q.DomainId, out var qDom))
                {
                    missingChildren.Add($"AuditDomain:{q.DomainId}");
                }
                else if (!checklistsById.ContainsKey(qDom.ChecklistId))
                {
                    missingChildren.Add($"InstitutionalChecklist:{qDom.ChecklistId}");
                }
                else
                {
                    authoritativeIds.Add(qDom.ChecklistId);
                    artifactOnlyIds.Add(qDom.ChecklistId);
                }
            }

            foreach (var obs in observations.OrderBy(o => o.Id))
            {
                referenceSources.Add($"EvidenceObservation:{obs.Id}:Item:{obs.RequiredEvidenceItemId}");
                if (!evItemsById.TryGetValue(obs.RequiredEvidenceItemId, out var item))
                {
                    missingChildren.Add($"RequiredEvidenceItem:{obs.RequiredEvidenceItemId}");
                }
                else if (!domainsById.TryGetValue(item.DomainId, out var dom))
                {
                    missingChildren.Add($"AuditDomain:{item.DomainId}");
                }
                else if (!checklistsById.ContainsKey(dom.ChecklistId))
                {
                    missingChildren.Add($"InstitutionalChecklist:{dom.ChecklistId}");
                }
                else
                {
                    authoritativeIds.Add(dom.ChecklistId);
                    artifactOnlyIds.Add(dom.ChecklistId);
                }
            }

            // Include both active and inactive evidence links
            foreach (var link in evLinks.OrderBy(l => l.Id))
            {
                referenceSources.Add($"EvidenceLink:{link.Id}:Item:{link.RequiredEvidenceItemId}:Active={link.IsActive}");
                if (!evItemsById.TryGetValue(link.RequiredEvidenceItemId, out var item))
                {
                    missingChildren.Add($"RequiredEvidenceItem:{link.RequiredEvidenceItemId}");
                }
                else if (!domainsById.TryGetValue(item.DomainId, out var dom))
                {
                    missingChildren.Add($"AuditDomain:{item.DomainId}");
                }
                else if (!checklistsById.ContainsKey(dom.ChecklistId))
                {
                    missingChildren.Add($"InstitutionalChecklist:{dom.ChecklistId}");
                }
                else
                {
                    authoritativeIds.Add(dom.ChecklistId);
                    artifactOnlyIds.Add(dom.ChecklistId);
                }
            }

            foreach (var fl in findingLinks.OrderBy(f => f.Id))
            {
                referenceSources.Add($"FindingLink:{fl.Id}:Question:{fl.QuestionId}");
                if (!questionsById.TryGetValue(fl.QuestionId, out var q))
                {
                    missingChildren.Add($"ChecklistQuestion:{fl.QuestionId}");
                }
                else if (!domainsById.TryGetValue(q.DomainId, out var dom))
                {
                    missingChildren.Add($"AuditDomain:{q.DomainId}");
                }
                else if (!checklistsById.ContainsKey(dom.ChecklistId))
                {
                    missingChildren.Add($"InstitutionalChecklist:{dom.ChecklistId}");
                }
                else
                {
                    authoritativeIds.Add(dom.ChecklistId);
                    artifactOnlyIds.Add(dom.ChecklistId);
                }
            }

            foreach (var f in findings.OrderBy(x => x.Id))
            {
                if (!f.ChecklistQuestionId.HasValue) continue;
                referenceSources.Add($"AuditFinding:{f.Id}:Question:{f.ChecklistQuestionId.Value}");
                if (!questionsById.TryGetValue(f.ChecklistQuestionId.Value, out var q))
                {
                    missingChildren.Add($"ChecklistQuestion:{f.ChecklistQuestionId.Value}");
                }
                else if (!domainsById.TryGetValue(q.DomainId, out var dom))
                {
                    missingChildren.Add($"AuditDomain:{q.DomainId}");
                }
                else if (!checklistsById.ContainsKey(dom.ChecklistId))
                {
                    missingChildren.Add($"InstitutionalChecklist:{dom.ChecklistId}");
                }
                else
                {
                    authoritativeIds.Add(dom.ChecklistId);
                    artifactOnlyIds.Add(dom.ChecklistId);
                }
            }

            var finalizedSnapshotConflict = false;
            foreach (var rpt in finalizedReports.OrderBy(r => r.Id))
            {
                referenceSources.Add($"FinalizedReport:{rpt.Id}:Checklist:{rpt.ChecklistId?.ToString() ?? "null"}");
                if (rpt.ChecklistId.HasValue)
                {
                    if (!checklistsById.TryGetValue(rpt.ChecklistId.Value, out var rptChk))
                    {
                        missingChildren.Add($"InstitutionalChecklist:{rpt.ChecklistId.Value}");
                    }
                    else
                    {
                        authoritativeIds.Add(rpt.ChecklistId.Value);
                        artifactOnlyIds.Add(rpt.ChecklistId.Value);
                        if (!string.IsNullOrWhiteSpace(rpt.ChecklistVersion) &&
                            !string.Equals(rpt.ChecklistVersion, rptChk.Version, StringComparison.Ordinal))
                        {
                            versionMismatches.Add($"FinalizedReport:{rpt.Id} expected '{rptChk.Version}' got '{rpt.ChecklistVersion}'");
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(rpt.SnapshotPayloadJson))
                {
                    missingChildren.Add($"FinalizedReportSnapshot:{rpt.Id}");
                    continue;
                }

                try
                {
                    using var doc = JsonDocument.Parse(rpt.SnapshotPayloadJson);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        missingChildren.Add($"FinalizedReportSnapshot:{rpt.Id}");
                        continue;
                    }

                    var hasAppProp = TryGetJsonPropertyIgnoreCase(doc.RootElement, "checklistAppendix", out var appEl);
                    if (hasAppProp && appEl.ValueKind != JsonValueKind.Null)
                    {
                        if (appEl.ValueKind != JsonValueKind.Object ||
                            !TryGetJsonPropertyIgnoreCase(appEl, "checklistId", out var chkIdEl) ||
                            chkIdEl.ValueKind != JsonValueKind.String ||
                            !Guid.TryParse(chkIdEl.GetString(), out var appChkId))
                        {
                            missingChildren.Add($"FinalizedReportAppendix:{rpt.Id}");
                            continue;
                        }

                        if (!checklistsById.TryGetValue(appChkId, out var appChk))
                        {
                            missingChildren.Add($"InstitutionalChecklist:{appChkId}");
                            continue;
                        }

                        authoritativeIds.Add(appChkId);
                        artifactOnlyIds.Add(appChkId);

                        string? appVer = null;
                        if (TryGetJsonPropertyIgnoreCase(appEl, "checklistVersion", out var appVerEl) &&
                            appVerEl.ValueKind == JsonValueKind.String)
                        {
                            appVer = appVerEl.GetString();
                            if (!string.IsNullOrWhiteSpace(appVer) &&
                                !string.Equals(appVer, appChk.Version, StringComparison.Ordinal))
                            {
                                versionMismatches.Add($"FinalizedReportAppendix:{rpt.Id} expected '{appChk.Version}' got '{appVer}'");
                            }
                        }

                        if (!rpt.ChecklistId.HasValue ||
                            rpt.ChecklistId.Value != appChkId ||
                            (!string.IsNullOrWhiteSpace(rpt.ChecklistVersion) && !string.Equals(rpt.ChecklistVersion, appVer, StringComparison.Ordinal)))
                        {
                            finalizedSnapshotConflict = true;
                        }
                    }
                    else if (rpt.ChecklistId.HasValue)
                    {
                        finalizedSnapshotConflict = true;
                    }
                }
                catch (JsonException)
                {
                    missingChildren.Add($"FinalizedReportSnapshot:{rpt.Id}");
                }
            }

            // Recommendation-only references are non-authoritative: checked only for missing children & auxiliary consistency
            var recommendationChecklistIds = new HashSet<Guid>();
            foreach (var rec in recommendations.OrderBy(r => r.Id))
            {
                if (!rec.ChecklistQuestionId.HasValue) continue;
                referenceSources.Add($"Recommendation(NonAuthoritative):{rec.Id}:Question:{rec.ChecklistQuestionId.Value}");
                if (!questionsById.TryGetValue(rec.ChecklistQuestionId.Value, out var q))
                {
                    missingChildren.Add($"ChecklistQuestion:{rec.ChecklistQuestionId.Value}");
                }
                else if (!domainsById.TryGetValue(q.DomainId, out var dom))
                {
                    missingChildren.Add($"AuditDomain:{q.DomainId}");
                }
                else if (!checklistsById.ContainsKey(dom.ChecklistId))
                {
                    missingChildren.Add($"InstitutionalChecklist:{dom.ChecklistId}");
                }
                else
                {
                    recommendationChecklistIds.Add(dom.ChecklistId);
                }
            }

            AuditChecklistBackfillItem MakeItem(
                AuditChecklistResolutionOutcome outcome,
                string reasonCode,
                string reason,
                Guid? candidateId = null,
                string? candidateVersion = null,
                IReadOnlyList<Guid>? conflictingIds = null) => new()
                {
                    AuditId = audit.Id,
                    OrganizationalUnitCode = unitCode,
                    CurrentStatus = audit.CurrentStatus,
                    CurrentInstitutionalChecklistId = audit.InstitutionalChecklistId,
                    ArtifactDerivedChecklistIds = artifactOnlyIds.OrderBy(id => id).ToList(),
                    Outcome = outcome,
                    ReasonCode = reasonCode,
                    Reason = reason,
                    CandidateChecklistId = candidateId,
                    CandidateChecklistVersion = candidateVersion,
                    ReferenceSources = referenceSources.ToList(),
                    MissingChildIdentifiers = missingChildren.ToList(),
                    ConflictingChecklistIds = conflictingIds ?? Array.Empty<Guid>(),
                    VersionMismatchDetails = versionMismatches.Count > 0 ? string.Join("; ", versionMismatches) : null
                };

            if (missingChildren.Count > 0)
            {
                return MakeItem(
                    AuditChecklistResolutionOutcome.MISSING_CHILD,
                    "CHECKLIST_CHILD_MISSING",
                    $"عناصر مرجعية مفقودة أو لقطة تقرير معتمد تالفة: {string.Join(", ", missingChildren)}.");
            }

            if (versionMismatches.Count > 0 || finalizedSnapshotConflict || authoritativeIds.Count > 1)
            {
                var allConflictIds = authoritativeIds.OrderBy(id => id).ToList();
                return MakeItem(
                    AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                    versionMismatches.Count > 0 ? "CHECKLIST_VERSION_MISMATCH" : "CHECKLIST_BINDING_CONFLICT",
                    versionMismatches.Count > 0
                        ? $"تعارض إصدارات قائمة التدقيق: {string.Join("; ", versionMismatches)}."
                        : "تعارض في مراجع قائمة التدقيق المؤسسية المكتشفة عبر السجلات أو التقرير المعتمد.",
                    conflictingIds: allConflictIds);
            }

            if (authoritativeIds.Count == 1)
            {
                var resolved = checklistsById[authoritativeIds.Single()];
                if (recommendationChecklistIds.Any(id => id != resolved.Id))
                {
                    var conflictIds = authoritativeIds.Concat(recommendationChecklistIds).Distinct().OrderBy(id => id).ToList();
                    return MakeItem(
                        AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                        "CHECKLIST_BINDING_CONFLICT",
                        "تعارض بين التوصيات والمرجع المؤسسي المستقل لعملية التدقيق.",
                        conflictingIds: conflictIds);
                }

                var outcome = audit.InstitutionalChecklistId.HasValue
                    ? AuditChecklistResolutionOutcome.ALREADY_BOUND
                    : AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS;
                return MakeItem(
                    outcome,
                    outcome.ToString(),
                    outcome == AuditChecklistResolutionOutcome.ALREADY_BOUND
                        ? "عملية التدقيق مرتبطة مسبقاً وجميع المراجع متطابقة."
                        : "تم استنتاج الربط التاريخي بشكل حتمي من السجلات المعتمدة.",
                    candidateId: resolved.Id,
                    candidateVersion: resolved.Version);
            }

            if (finalizedReports.Count > 0)
            {
                return MakeItem(
                    AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED,
                    "FINALIZED_REPORT_CHECKLIST_UNBOUND",
                    "يوجد تقرير رسمي معتمد دون مرجع قائمة تدقيق موثق؛ يتطلب مراجعة يدوية.");
            }

            if (checklistsById.Count == 0)
            {
                return MakeItem(
                    AuditChecklistResolutionOutcome.NO_CATALOGUE_APPLICABLE,
                    "NO_CATALOGUE_APPLICABLE",
                    "لا توجد قائمة تدقيق مؤسسية في المخزن.");
            }

            if (checklistsById.Count == 1)
            {
                var sole = checklistsById.Values.Single();
                if (string.Equals(sole.ChecklistCode, SoleV1ChecklistCode, StringComparison.Ordinal) &&
                    string.Equals(sole.Version, SoleV1ChecklistVersion, StringComparison.Ordinal))
                {
                    if (recommendationChecklistIds.Any(id => id != sole.Id))
                    {
                        return MakeItem(
                            AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                            "CHECKLIST_BINDING_CONFLICT",
                            "تعارض بين التوصيات وقائمة التدقيق الوحيدة المعتمدة.",
                            conflictingIds: recommendationChecklistIds.Append(sole.Id).Distinct().OrderBy(id => id).ToList());
                    }

                    return MakeItem(
                        AuditChecklistResolutionOutcome.RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE,
                        nameof(AuditChecklistResolutionOutcome.RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE),
                        "تدقيق صفري الآثار في مخزن يحتوي حصراً على قائمة V1 الوحيدة المعتمدة.",
                        candidateId: sole.Id,
                        candidateVersion: sole.Version);
                }
            }

            return MakeItem(
                AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED,
                "MULTIPLE_CATALOGUES_MANUAL_REVIEW_REQUIRED",
                "تعذر الاستنتاج الحتمي في مخزن متعدد القوائم دون آثار موثقة؛ يتطلب مراجعة يدوية.");
        }

        private static string ComputeDryRunFingerprint(
            IReadOnlyDictionary<Guid, InstitutionalChecklist> checklistsById,
            IReadOnlyList<AuditChecklistBackfillItem> items)
        {
            var payload = JsonSerializer.Serialize(new
            {
                Catalogues = checklistsById.Values
                    .OrderBy(c => c.Id)
                    .Select(c => new { c.Id, c.ChecklistCode, c.Version })
                    .ToList(),
                Items = items
                    .OrderBy(i => i.AuditId)
                    .Select(i => new
                    {
                        i.AuditId,
                        i.CurrentInstitutionalChecklistId,
                        i.ArtifactDerivedChecklistIds,
                        Outcome = i.Outcome.ToString(),
                        i.ReasonCode,
                        i.CandidateChecklistId,
                        i.CandidateChecklistVersion,
                        i.ReferenceSources,
                        i.MissingChildIdentifiers,
                        i.ConflictingChecklistIds,
                        i.VersionMismatchDetails
                    })
                    .ToList()
            });

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        }

        private static bool TryGetJsonPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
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
    }
}
