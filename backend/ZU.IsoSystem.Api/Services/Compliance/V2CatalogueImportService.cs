using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    public sealed class V2CatalogueImportService : IV2CatalogueImportService
    {
        public const string TargetChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK";
        public const string TargetVersion = "2.0";
        public const string ExpectedCatalogueId = "ZU_INTERNAL_AUDIT_CATALOGUE_ISO21001_2025";
        public const string ExpectedPdfFileName = "كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf";
        public const string ExpectedPdfSha256 = "b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3";
        public const string ExpectedSourceJsonSha256 = "c36746f99ef8174d24873c1eb408a8a0a81a27a500b7bf9fff222ba5b775c23c";
        public const int ExpectedPdfPageCount = 10;
        public const long ExpectedPdfFileSizeBytes = 396258;
        public const string DefaultRelativeSourceJsonPath = "docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json";

        private static readonly (string UnitCode, int Domains, int Questions, int Evidence)[] ExpectedEntityProfiles =
        {
            ("COLLEGES", 4, 8, 8),
            ("LIBRARY", 4, 7, 7),
            ("COMPUTER_CENTER", 3, 6, 6),
            ("HEALTH_CENTER", 4, 7, 8),
            ("ADMISSIONS_REGISTRATION", 4, 6, 8),
            ("PROCUREMENT", 4, 6, 8),
            ("SCIENTIFIC_RESEARCH", 4, 5, 6),
            ("PRESIDENCY_DIWAN", 3, 3, 4)
        };

        private readonly IsoDbContext _db;
        private readonly ILegacyAuditChecklistBackfillService _backfillService;
        private readonly IJsonStore? _jsonStore;
        private readonly IJsonIntegrityValidator? _integrityValidator;

        public V2CatalogueImportService(
            IsoDbContext db,
            ILegacyAuditChecklistBackfillService backfillService,
            IJsonStore? jsonStore = null,
            IJsonIntegrityValidator? integrityValidator = null)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _backfillService = backfillService ?? throw new ArgumentNullException(nameof(backfillService));
            _jsonStore = jsonStore;
            _integrityValidator = integrityValidator;
        }

        public static Guid DeriveDeterministicGuid(string entityType, string sourceCode)
        {
            var input = $"ZU_ISO_V2_CATALOGUE|{TargetChecklistCode}|{TargetVersion}|{entityType}|{sourceCode}";
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            var bytes = new byte[16];
            Array.Copy(hash, bytes, 16);
            bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
            return new Guid(bytes, bigEndian: true);
        }

        public async Task<V2CatalogueImportDryRunReport> RunDryRunAsync(
            V2CatalogueImportRequest? request = null,
            CancellationToken cancellationToken = default)
        {
            var (report, _) = await BuildDryRunInternalAsync(request?.SourceJsonPath, cancellationToken);
            return report;
        }

        public async Task<V2CatalogueImportExecutionResult> ExecuteApprovedImportAndActivationAsync(
            V2CatalogueImportApprovalRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || !request.ExplicitlyApproved)
            {
                throw new TransitionValidationException(
                    "V2_IMPORT_APPROVAL_REQUIRED",
                    "يتطلب استيراد وتفعيل قائمة التدقيق V2 موافقة صريحة (ExplicitlyApproved = true).");
            }

            if (string.IsNullOrWhiteSpace(request.ExpectedDryRunFingerprint))
            {
                throw new TransitionValidationException(
                    "V2_IMPORT_FINGERPRINT_REQUIRED",
                    "يتطلب استيراد وتفعيل قائمة التدقيق V2 تمرير بصمة الفحص المسبق (ExpectedDryRunFingerprint).");
            }

            if (request.ApprovingUserId == Guid.Empty)
            {
                throw new TransitionValidationException(
                    "V2_IMPORT_APPROVER_REQUIRED",
                    "معرف المستخدم المعتمد للاستيراد مفقود أو غير صالح.");
            }

            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, request.ApprovingUserId);

            if (!_db.IsJsonStorage || !_db.SupportsTransactions)
            {
                throw new InvalidOperationException("V2CatalogueImportService requires a native JSON storage context with transaction support.");
            }

            if (_jsonStore == null || _integrityValidator == null)
            {
                throw new InvalidOperationException("IJsonStore and IJsonIntegrityValidator are required for fail-closed V2 activation.");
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

            var detachedPreCommit = CloneDetachedSnapshot(_jsonStore.CommittedState);
            V2CatalogueImportDryRunReport freshPlan;
            Guid? deactivatedV1Id = null;

            try
            {
                await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, request.ApprovingUserId);

                var (plan, materialized) = await BuildDryRunInternalAsync(request.SourceJsonPath, cancellationToken);
                freshPlan = plan;

                if (!string.Equals(freshPlan.DryRunFingerprint, request.ExpectedDryRunFingerprint.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync(cancellationToken);
                    throw new TransitionValidationException(
                        "V2_IMPORT_FINGERPRINT_MISMATCH",
                        "تغيرت حالة البيانات أو المصدر منذ الفحص المسبق؛ البصمة المعتمدة لا تطابق الحالة الحالية.");
                }

                if (freshPlan.V2AlreadyActiveAndExactMatch)
                {
                    await tx.RollbackAsync(cancellationToken);
                    var integrityNoOp = _integrityValidator.InspectIntegrity(_jsonStore.CommittedState);
                    if (!integrityNoOp.IsValid)
                    {
                        throw new InvalidOperationException($"Integrity check failed: {string.Join(" | ", integrityNoOp.Errors)}");
                    }

                    return new V2CatalogueImportExecutionResult
                    {
                        Executed = false,
                        IdempotentNoOp = true,
                        ApprovedDryRunFingerprint = freshPlan.DryRunFingerprint,
                        ApprovingUserId = request.ApprovingUserId,
                        ExecutedAtUtc = DateTime.UtcNow,
                        ImportedChecklistId = freshPlan.TargetChecklistId,
                        DeactivatedV1ChecklistId = null,
                        ImportedDomainsCount = 0,
                        ImportedQuestionsCount = 0,
                        ImportedEvidenceItemsCount = 0,
                        PostCommitIntegrityPassed = integrityNoOp.IsValid,
                        PostCommitIntegritySummary = "OK (Idempotent no-op; V2 already active and exact match)",
                        ImportManifest = freshPlan.ImportManifest
                    };
                }

                if (!freshPlan.ActivationGatePassed || materialized == null)
                {
                    await tx.RollbackAsync(cancellationToken);
                    throw new TransitionValidationException(
                        "V2_ACTIVATION_GATE_BLOCKED",
                        $"تعذر تفعيل القائمة V2 بسبب فشل بوابة التفعيل: {string.Join(" | ", freshPlan.ActivationGateBlockingReasons)}");
                }

                var v1Active = await _db.InstitutionalChecklists
                    .SingleAsync(c => c.ChecklistCode == TargetChecklistCode && c.Version == "1.0" && c.IsActive, cancellationToken);
                v1Active.IsActive = false;
                deactivatedV1Id = v1Active.Id;

                _db.InstitutionalChecklists.Add(materialized.Checklist);
                _db.InstitutionalAuditDomains.AddRange(materialized.Domains);
                _db.InstitutionalChecklistQuestions.AddRange(materialized.Questions);
                _db.InstitutionalRequiredEvidenceItems.AddRange(materialized.EvidenceItems);

                await _db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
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
            _integrityValidator.ValidateCommit(detachedPreCommit, committedAfter);
            var postReport = _integrityValidator.InspectIntegrity(committedAfter);
            var summary = postReport.IsValid
                ? "OK (0 integrity errors)"
                : string.Join(" | ", postReport.Errors);
            if (!postReport.IsValid)
            {
                throw new InvalidOperationException($"Post-commit integrity inspection failed: {summary}");
            }

            return new V2CatalogueImportExecutionResult
            {
                Executed = true,
                IdempotentNoOp = false,
                ApprovedDryRunFingerprint = freshPlan.DryRunFingerprint,
                ApprovingUserId = request.ApprovingUserId,
                ExecutedAtUtc = DateTime.UtcNow,
                ImportedChecklistId = freshPlan.TargetChecklistId,
                DeactivatedV1ChecklistId = deactivatedV1Id,
                ImportedDomainsCount = freshPlan.UniqueDomainsCount,
                ImportedQuestionsCount = freshPlan.UniqueQuestionsCount,
                ImportedEvidenceItemsCount = freshPlan.UniqueEvidenceItemsCount,
                PostCommitIntegrityPassed = postReport.IsValid,
                PostCommitIntegritySummary = summary,
                ImportManifest = freshPlan.ImportManifest
            };
        }

        private async Task<(V2CatalogueImportDryRunReport Report, MaterializedV2Catalogue? Materialized)> BuildDryRunInternalAsync(
            string? requestedSourceJsonPath,
            CancellationToken cancellationToken)
        {
            var resolvedPath = ResolveSourceJsonPath(requestedSourceJsonPath);
            var validationErrors = new List<string>();
            string sourceJsonSha256 = string.Empty;
            SourceCatalogueRoot? source = null;

            if (!File.Exists(resolvedPath))
            {
                validationErrors.Add($"Source JSON file not found at '{resolvedPath}'.");
            }
            else
            {
                var rawBytes = await File.ReadAllBytesAsync(resolvedPath, cancellationToken);
                sourceJsonSha256 = Convert.ToHexString(SHA256.HashData(rawBytes)).ToLowerInvariant();
                if (!string.Equals(sourceJsonSha256, ExpectedSourceJsonSha256, StringComparison.OrdinalIgnoreCase))
                {
                    validationErrors.Add(
                        $"Source JSON SHA-256 mismatch: expected '{ExpectedSourceJsonSha256}', actual '{sourceJsonSha256}'.");
                }
                try
                {
                    source = JsonSerializer.Deserialize<SourceCatalogueRoot>(rawBytes, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = false
                    });
                    if (source == null)
                    {
                        validationErrors.Add("Source JSON deserialized to null.");
                    }
                }
                catch (JsonException ex)
                {
                    validationErrors.Add($"Invalid source JSON syntax: {ex.Message}");
                }
            }

            MaterializedV2Catalogue? materialized = null;
            var profileSummaries = new List<V2EntityProfileValidationSummary>();
            int commonDom = 0, commonQ = 0, commonEv = 0;
            int entDom = 0, entQ = 0, entEv = 0;
            int missingEnQ = 0, missingEnEv = 0;
            bool allIsoNull = true;
            bool libraryAnomalyPreserved = false;
            var hcV2Proj = new V2HealthCenterProjectionSummary();
            var collegesV2Proj = new V2HealthCenterProjectionSummary();

            if (source != null)
            {
                ValidateAndMaterializeSource(
                    source,
                    validationErrors,
                    out materialized,
                    profileSummaries,
                    ref commonDom, ref commonQ, ref commonEv,
                    ref entDom, ref entQ, ref entEv,
                    ref missingEnQ, ref missingEnEv,
                    ref allIsoNull,
                    ref libraryAnomalyPreserved,
                    out hcV2Proj,
                    out collegesV2Proj);
            }

            var existingChecklists = await _db.InstitutionalChecklists
                .AsNoTracking()
                .OrderBy(c => c.ChecklistCode)
                .ThenBy(c => c.Version)
                .ThenBy(c => c.Id)
                .ToListAsync(cancellationToken);

            var existingSummaries = existingChecklists
                .Select(c => new V2ExistingCatalogueSummary
                {
                    Id = c.Id,
                    ChecklistCode = c.ChecklistCode,
                    Version = c.Version,
                    Status = c.Status,
                    IsActive = c.IsActive,
                    SourceSha256 = c.SourceSha256
                })
                .ToList();

            var v1Checklists = existingChecklists
                .Where(c => string.Equals(c.ChecklistCode, TargetChecklistCode, StringComparison.Ordinal) &&
                            string.Equals(c.Version, "1.0", StringComparison.Ordinal))
                .ToList();

            V2HealthCenterProjectionSummary? hcV1Proj = null;
            if (v1Checklists.Count == 1)
            {
                var v1Id = v1Checklists[0].Id;
                var v1Domains = await _db.InstitutionalAuditDomains
                    .AsNoTracking()
                    .Where(d => d.ChecklistId == v1Id && (d.DomainScope == "Shared" || d.ApplicableUnitCode == "HEALTH_CENTER"))
                    .ToListAsync(cancellationToken);
                var v1DomIds = v1Domains.Select(d => d.Id).ToHashSet();
                var v1QCount = await _db.InstitutionalChecklistQuestions.AsNoTracking().CountAsync(q => v1DomIds.Contains(q.DomainId), cancellationToken);
                var v1EvCount = await _db.InstitutionalRequiredEvidenceItems.AsNoTracking().CountAsync(e => v1DomIds.Contains(e.DomainId), cancellationToken);
                hcV1Proj = new V2HealthCenterProjectionSummary
                {
                    DomainCount = v1Domains.Count,
                    QuestionCount = v1QCount,
                    EvidenceItemCount = v1EvCount
                };
            }

            var auditInventory = await _backfillService.RunDryRunAsync(cancellationToken);
            var blockingReasons = new List<string>(validationErrors);

            var activeChecklists = existingChecklists.Where(c => c.IsActive).ToList();
            if (activeChecklists.Count > 1)
            {
                blockingReasons.Add($"MULTIPLE_ACTIVE_CHECKLISTS: Found {activeChecklists.Count} active checklists.");
            }

            if (v1Checklists.Count != 1)
            {
                blockingReasons.Add($"V1_BASELINE_MISSING_OR_DUPLICATE: Expected 1 V1 '1.0' checklist, found {v1Checklists.Count}.");
            }
            else if (!string.Equals(v1Checklists[0].Status, "Approved", StringComparison.Ordinal))
            {
                blockingReasons.Add($"V1_BASELINE_INVALID_STATUS: Expected V1 status 'Approved', found '{v1Checklists[0].Status}'.");
            }

            var existingV2 = existingChecklists
                .Where(c => string.Equals(c.ChecklistCode, TargetChecklistCode, StringComparison.Ordinal) &&
                            string.Equals(c.Version, TargetVersion, StringComparison.Ordinal))
                .ToList();

            bool v2ExactMatch = false;
            if (existingV2.Count > 1)
            {
                blockingReasons.Add($"V2_DUPLICATE_VERSIONS: Found {existingV2.Count} V2 '2.0' records.");
            }
            else if (existingV2.Count == 1)
            {
                var v2 = existingV2[0];
                if (materialized == null)
                {
                    blockingReasons.Add("V2_EXISTS_BUT_SOURCE_INVALID.");
                }
                else
                {
                    var matchFailure = await CheckExistingV2ExactMatchAsync(v2, materialized, cancellationToken);
                    if (matchFailure != null)
                    {
                        blockingReasons.Add($"V2_EXISTS_WITH_MISMATCH: {matchFailure}");
                    }
                    else if (!v2.IsActive)
                    {
                        blockingReasons.Add("V2_EXISTS_INACTIVE: V2 '2.0' already exists in inactive state; will not silently reactivate.");
                    }
                    else if (activeChecklists.Count == 1 && activeChecklists[0].Id == v2.Id)
                    {
                        v2ExactMatch = true;
                    }
                    else
                    {
                        blockingReasons.Add("V2_ACTIVE_STATE_INCONSISTENT.");
                    }
                }
            }
            else
            {
                if (v1Checklists.Count == 1 && !v1Checklists[0].IsActive)
                {
                    blockingReasons.Add("V1_BASELINE_NOT_ACTIVE: Expected V1 '1.0' to be active before V2 activation.");
                }
            }

            // Full audit inventory gate (all audits must be ALREADY_BOUND; zero blocking outcomes)
            if (auditInventory.ConflictingReferences > 0)
            {
                blockingReasons.Add($"AUDIT_GATE_CONFLICTING_REFERENCES: {auditInventory.ConflictingReferences} audit(s) have conflicting references.");
            }
            if (auditInventory.MissingChild > 0)
            {
                blockingReasons.Add($"AUDIT_GATE_MISSING_CHILD: {auditInventory.MissingChild} audit(s) have missing child references.");
            }
            if (auditInventory.ManualReviewRequired > 0)
            {
                blockingReasons.Add($"AUDIT_GATE_MANUAL_REVIEW_REQUIRED: {auditInventory.ManualReviewRequired} audit(s) require manual review.");
            }
            if (existingChecklists.Count > 0)
            {
                var nonBound = auditInventory.Audits
                    .Where(a => a.Outcome != AuditChecklistResolutionOutcome.ALREADY_BOUND)
                    .ToList();
                if (nonBound.Count > 0)
                {
                    blockingReasons.Add($"AUDIT_GATE_NOT_ALL_ALREADY_BOUND: {nonBound.Count} audit(s) are not ALREADY_BOUND (outcomes: {string.Join(", ", nonBound.Select(a => $"{a.AuditId}:{a.Outcome}"))}).");
                }
            }

            var targetChecklistId = materialized?.Checklist.Id ?? DeriveDeterministicGuid("CHECKLIST", TargetChecklistCode);
            var manifest = new V2CatalogueImportManifest
            {
                TargetChecklistCode = TargetChecklistCode,
                TargetVersion = TargetVersion,
                SourceSelectionStatus = source?.Source?.SourceSelectionStatus ?? "UNKNOWN",
                CoverStatusAr = source?.Source?.CoverStatusAr ?? string.Empty,
                InstitutionalRatificationReference = source?.Source?.InstitutionalRatificationReference,
                EnglishTranslationStatus = source?.ImportRules?.EnglishTranslationStatus ?? "NOT_PROVIDED_BY_SOURCE",
                QuestionEvidenceMappingStatus = source?.ImportRules?.QuestionEvidenceRelationship ?? "EVIDENCE_BUNDLE_AT_DOMAIN_LEVEL; per-question expansion requires validation",
                CollegeUxDecisionStatus = "REQUIRED_PER_SUPERVISOR_DIRECTION",
                SourceHistoricalCollegeUiStatus = source?.Entities?.FirstOrDefault(e => e.UnitCode == "COLLEGES")?.UiStatus,
                IdDerivationScheme = "RFC 9562 UUIDv8 (big-endian) from SHA-256('ZU_ISO_V2_CATALOGUE|ZU_OFFICIAL_INTERNAL_AUDIT_BOOK|2.0|<EntityType>|<SourceCode>') first 16 bytes; uniqueness guaranteed by deterministic naming scheme over the catalogue inventory",
                SourceJsonSha256 = sourceJsonSha256,
                SourcePdfSha256 = source?.Source?.Sha256 ?? string.Empty
            };

            var fingerprint = ComputeDryRunFingerprint(
                sourceJsonSha256,
                targetChecklistId,
                existingSummaries,
                auditInventory.DryRunFingerprint,
                blockingReasons,
                v2ExactMatch);

            var report = new V2CatalogueImportDryRunReport
            {
                SourceJsonPath = resolvedPath,
                SourceJsonSha256 = sourceJsonSha256,
                SourceCatalogueId = source?.CatalogueId ?? string.Empty,
                SourcePdfFileName = source?.Source?.FileName ?? string.Empty,
                SourcePdfSha256 = source?.Source?.Sha256 ?? string.Empty,
                SourcePdfPageCount = source?.Source?.PdfPageCount ?? 0,
                SourcePdfFileSizeBytes = source?.Source?.FileSizeBytes ?? 0,
                TargetChecklistCode = TargetChecklistCode,
                TargetVersion = TargetVersion,
                TargetChecklistId = targetChecklistId,
                ExistingCatalogues = existingSummaries,
                SourceValidationPassed = validationErrors.Count == 0,
                ValidationErrors = validationErrors,
                CommonDomainsCount = commonDom,
                CommonQuestionsCount = commonQ,
                CommonEvidenceItemsCount = commonEv,
                EntitySpecificDomainsCount = entDom,
                EntitySpecificQuestionsCount = entQ,
                EntitySpecificEvidenceItemsCount = entEv,
                UniqueDomainsCount = commonDom + entDom,
                UniqueQuestionsCount = commonQ + entQ,
                UniqueEvidenceItemsCount = commonEv + entEv,
                EntityProfileSummaries = profileSummaries,
                QuestionsWithMissingEnTranslation = missingEnQ,
                EvidenceItemsWithMissingEnTranslation = missingEnEv,
                AllIsoClauseHintsNull = allIsoNull,
                LibraryAnomalyPreserved = libraryAnomalyPreserved,
                InferredQuestionEvidenceLinksCount = 0,
                HealthCenterV2Projection = hcV2Proj,
                CollegesV2Projection = collegesV2Proj,
                HealthCenterV1Projection = hcV1Proj,
                AuditInventory = auditInventory,
                ActivationGatePassed = blockingReasons.Count == 0 && !v2ExactMatch,
                ActivationGateBlockingReasons = blockingReasons,
                V2AlreadyActiveAndExactMatch = v2ExactMatch,
                DryRunFingerprint = fingerprint,
                ImportManifest = manifest
            };

            return (report, materialized);
        }

        private async Task<string?> CheckExistingV2ExactMatchAsync(
            InstitutionalChecklist existingV2,
            MaterializedV2Catalogue expected,
            CancellationToken cancellationToken)
        {
            if (existingV2.Id != expected.Checklist.Id)
                return $"Checklist ID mismatch ({existingV2.Id} != {expected.Checklist.Id}).";
            if (!string.Equals(existingV2.Status, expected.Checklist.Status, StringComparison.Ordinal))
                return $"Checklist Status mismatch ('{existingV2.Status}' != '{expected.Checklist.Status}').";
            if (!string.Equals(existingV2.SourceDocumentName, expected.Checklist.SourceDocumentName, StringComparison.Ordinal) ||
                !string.Equals(existingV2.SourceSha256, expected.Checklist.SourceSha256, StringComparison.Ordinal))
                return "Checklist source metadata mismatch.";

            var storedDomains = (await _db.InstitutionalAuditDomains.AsNoTracking()
                .Where(d => d.ChecklistId == existingV2.Id)
                .OrderBy(d => d.SequenceOrder)
                .ToListAsync(cancellationToken));
            if (storedDomains.Count != expected.Domains.Count)
                return $"Domain count mismatch ({storedDomains.Count} != {expected.Domains.Count}).";

            for (int i = 0; i < expected.Domains.Count; i++)
            {
                var a = storedDomains[i];
                var b = expected.Domains[i];
                if (a.Id != b.Id ||
                    !string.Equals(a.DomainCode, b.DomainCode, StringComparison.Ordinal) ||
                    !string.Equals(a.DomainScope, b.DomainScope, StringComparison.Ordinal) ||
                    !string.Equals(a.ApplicableUnitCode, b.ApplicableUnitCode, StringComparison.Ordinal) ||
                    a.SequenceOrder != b.SequenceOrder ||
                    !string.Equals(a.TitleAr, b.TitleAr, StringComparison.Ordinal) ||
                    !string.Equals(a.TitleEn, b.TitleEn, StringComparison.Ordinal) ||
                    !string.Equals(a.OfficialSourceSection, b.OfficialSourceSection, StringComparison.Ordinal))
                {
                    return $"Domain mismatch at sequence {i + 1} ('{b.DomainCode}').";
                }
            }

            var storedDomIds = storedDomains.Select(d => d.Id).ToHashSet();
            var storedQuestions = (await _db.InstitutionalChecklistQuestions.AsNoTracking()
                .Where(q => storedDomIds.Contains(q.DomainId))
                .OrderBy(q => q.SequenceGlobal)
                .ToListAsync(cancellationToken));
            if (storedQuestions.Count != expected.Questions.Count)
                return $"Question count mismatch ({storedQuestions.Count} != {expected.Questions.Count}).";

            for (int i = 0; i < expected.Questions.Count; i++)
            {
                var a = storedQuestions[i];
                var b = expected.Questions[i];
                if (a.Id != b.Id || a.DomainId != b.DomainId ||
                    !string.Equals(a.QuestionCode, b.QuestionCode, StringComparison.Ordinal) ||
                    a.SequenceInDomain != b.SequenceInDomain || a.SequenceGlobal != b.SequenceGlobal ||
                    !string.Equals(a.QuestionTextAr, b.QuestionTextAr, StringComparison.Ordinal) ||
                    !string.Equals(a.QuestionTextEn, b.QuestionTextEn, StringComparison.Ordinal) ||
                    a.IsoClauseHint != null)
                {
                    return $"Question mismatch at sequence {i + 1} ('{b.QuestionCode}').";
                }
            }

            var storedEv = (await _db.InstitutionalRequiredEvidenceItems.AsNoTracking()
                .Where(e => storedDomIds.Contains(e.DomainId))
                .OrderBy(e => e.Id)
                .ToListAsync(cancellationToken));
            var expectedEvOrdered = expected.EvidenceItems.OrderBy(e => e.Id).ToList();
            if (storedEv.Count != expectedEvOrdered.Count)
                return $"Evidence count mismatch ({storedEv.Count} != {expectedEvOrdered.Count}).";

            for (int i = 0; i < expectedEvOrdered.Count; i++)
            {
                var a = storedEv[i];
                var b = expectedEvOrdered[i];
                if (a.Id != b.Id || a.DomainId != b.DomainId ||
                    !string.Equals(a.EvidenceCode, b.EvidenceCode, StringComparison.Ordinal) ||
                    a.SequenceInDomain != b.SequenceInDomain ||
                    !string.Equals(a.EvidenceNameAr, b.EvidenceNameAr, StringComparison.Ordinal) ||
                    !string.Equals(a.EvidenceNameEn, b.EvidenceNameEn, StringComparison.Ordinal) ||
                    a.IsoClauseHint != null)
                {
                    return $"Evidence mismatch ('{b.EvidenceCode}').";
                }
            }

            var inferredLinks = await _db.InstitutionalQuestionRequiredEvidences.AsNoTracking()
                .CountAsync(l => storedQuestions.Select(q => q.Id).Contains(l.QuestionId), cancellationToken);
            if (inferredLinks != 0)
                return $"Unexpected inferred question-evidence links ({inferredLinks}).";

            return null;
        }

        private static void ValidateAndMaterializeSource(
            SourceCatalogueRoot source,
            List<string> errors,
            out MaterializedV2Catalogue? materialized,
            List<V2EntityProfileValidationSummary> profileSummaries,
            ref int commonDom, ref int commonQ, ref int commonEv,
            ref int entDom, ref int entQ, ref int entEv,
            ref int missingEnQ, ref int missingEnEv,
            ref bool allIsoNull,
            ref bool libraryAnomalyPreserved,
            out V2HealthCenterProjectionSummary hcProj,
            out V2HealthCenterProjectionSummary collegesProj)
        {
            materialized = null;
            hcProj = new V2HealthCenterProjectionSummary();
            collegesProj = new V2HealthCenterProjectionSummary();

            if (!string.Equals(source.CatalogueId, ExpectedCatalogueId, StringComparison.Ordinal))
                errors.Add($"Unexpected catalogue_id '{source.CatalogueId}'.");
            if (source.Source == null)
            {
                errors.Add("Missing 'source' metadata object.");
                return;
            }
            if (!string.Equals(source.Source.FileName, ExpectedPdfFileName, StringComparison.Ordinal))
                errors.Add($"Unexpected source.file_name '{source.Source.FileName}'.");
            if (!string.Equals(source.Source.Sha256, ExpectedPdfSha256, StringComparison.OrdinalIgnoreCase))
                errors.Add($"Unexpected source.sha256 '{source.Source.Sha256}'.");
            if (source.Source.PdfPageCount != ExpectedPdfPageCount)
                errors.Add($"Unexpected source.pdf_page_count '{source.Source.PdfPageCount}'.");
            if (source.Source.FileSizeBytes != ExpectedPdfFileSizeBytes)
                errors.Add($"Unexpected source.file_size_bytes '{source.Source.FileSizeBytes}'.");

            var publishedUtc = DateTime.TryParseExact(
                source.Source.SelectedByProjectOwnerOn,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsedDate)
                ? parsedDate
                : new DateTime(2026, 11, 22, 0, 0, 0, DateTimeKind.Utc);

            var checklist = new InstitutionalChecklist
            {
                Id = DeriveDeterministicGuid("CHECKLIST", TargetChecklistCode),
                ChecklistCode = TargetChecklistCode,
                Version = TargetVersion,
                TitleAr = source.Source.CoverTitle ?? string.Empty,
                TitleEn = string.Empty,
                SourceDocumentName = source.Source.FileName ?? string.Empty,
                SourceFormCode = string.Empty,
                SourceSha256 = source.Source.Sha256,
                Status = "Approved",
                IsActive = true,
                PublishedAtUtc = publishedUtc,
                CreatedAtUtc = publishedUtc
            };

            var domains = new List<InstitutionalAuditDomain>();
            var questions = new List<InstitutionalChecklistQuestion>();
            var evidenceItems = new List<InstitutionalRequiredEvidenceItem>();
            var seenDomainCodes = new HashSet<string>(StringComparer.Ordinal);
            var seenQuestionCodes = new HashSet<string>(StringComparer.Ordinal);
            var seenEvidenceCodes = new HashSet<string>(StringComparer.Ordinal);
            int domainSeq = 0;
            int globalQuestionSeq = 0;
            int localMissingEnQ = 0;
            int localMissingEnEv = 0;

            void ProcessDomain(SourceDomain d, string scope, string? unitCode, ref int dCount, ref int qCount, ref int eCount)
            {
                if (string.IsNullOrWhiteSpace(d.Code))
                {
                    errors.Add("Encountered domain with empty code.");
                    return;
                }
                if (!seenDomainCodes.Add(d.Code))
                    errors.Add($"Duplicate domain code '{d.Code}'.");

                dCount++;
                domainSeq++;
                var domEntity = new InstitutionalAuditDomain
                {
                    Id = DeriveDeterministicGuid("DOMAIN", d.Code),
                    ChecklistId = checklist.Id,
                    DomainCode = d.Code,
                    DomainScope = scope,
                    ApplicableUnitCode = unitCode,
                    SequenceOrder = domainSeq,
                    TitleAr = d.NameAr ?? string.Empty,
                    TitleEn = string.Empty,
                    OfficialSourceSection = $"PDF p.{d.SourcePagePdf} | {d.Code}",
                    CreatedAtUtc = publishedUtc
                };
                domains.Add(domEntity);

                int qSeqInDom = 0;
                foreach (var q in d.Questions ?? new List<SourceQuestion>())
                {
                    if (string.IsNullOrWhiteSpace(q.Code))
                    {
                        errors.Add($"Domain '{d.Code}' contains question with empty code.");
                        continue;
                    }
                    if (!seenQuestionCodes.Add(q.Code))
                        errors.Add($"Duplicate question code '{q.Code}'.");
                    if (string.IsNullOrWhiteSpace(q.TranslationEn)) localMissingEnQ++;

                    qCount++;
                    qSeqInDom++;
                    globalQuestionSeq++;
                    questions.Add(new InstitutionalChecklistQuestion
                    {
                        Id = DeriveDeterministicGuid("QUESTION", q.Code),
                        DomainId = domEntity.Id,
                        QuestionCode = q.Code,
                        SequenceInDomain = qSeqInDom,
                        SequenceGlobal = globalQuestionSeq,
                        QuestionTextAr = q.TextAr ?? string.Empty,
                        QuestionTextEn = q.TranslationEn ?? string.Empty,
                        IsoClauseHint = null,
                        IsMandatory = true,
                        CreatedAtUtc = publishedUtc
                    });
                }

                int eSeqInDom = 0;
                foreach (var e in d.EvidenceItems ?? new List<SourceEvidenceItem>())
                {
                    if (string.IsNullOrWhiteSpace(e.Code))
                    {
                        errors.Add($"Domain '{d.Code}' contains evidence item with empty code.");
                        continue;
                    }
                    if (!seenEvidenceCodes.Add(e.Code))
                        errors.Add($"Duplicate evidence code '{e.Code}'.");
                    if (string.IsNullOrWhiteSpace(e.TranslationEn)) localMissingEnEv++;

                    eCount++;
                    eSeqInDom++;
                    evidenceItems.Add(new InstitutionalRequiredEvidenceItem
                    {
                        Id = DeriveDeterministicGuid("EVIDENCE", e.Code),
                        DomainId = domEntity.Id,
                        EvidenceCode = e.Code,
                        SequenceInDomain = eSeqInDom,
                        EvidenceNameAr = e.NameAr ?? string.Empty,
                        EvidenceNameEn = e.TranslationEn ?? string.Empty,
                        IsoClauseHint = null,
                        CreatedAtUtc = publishedUtc
                    });
                }
            }

            foreach (var d in source.CommonDomains ?? new List<SourceDomain>())
            {
                ProcessDomain(d, "Shared", null, ref commonDom, ref commonQ, ref commonEv);
            }

            if (commonDom != 9 || commonQ != 24 || commonEv != 28)
                errors.Add($"Common catalogue counts mismatch: expected 9/24/28, got {commonDom}/{commonQ}/{commonEv}.");

            var entities = source.Entities ?? new List<SourceEntityProfile>();
            if (entities.Count != ExpectedEntityProfiles.Length)
            {
                errors.Add($"Expected {ExpectedEntityProfiles.Length} entity profiles, got {entities.Count}.");
            }
            else
            {
                for (int i = 0; i < ExpectedEntityProfiles.Length; i++)
                {
                    var expectedProf = ExpectedEntityProfiles[i];
                    var actualProf = entities[i];
                    if (!string.Equals(actualProf.UnitCode, expectedProf.UnitCode, StringComparison.Ordinal))
                    {
                        errors.Add($"Entity profile order mismatch at index {i}: expected '{expectedProf.UnitCode}', got '{actualProf.UnitCode}'.");
                    }

                    int pDom = 0, pQ = 0, pEv = 0;
                    foreach (var d in actualProf.Domains ?? new List<SourceDomain>())
                    {
                        ProcessDomain(d, "UnitSpecific", actualProf.UnitCode, ref pDom, ref pQ, ref pEv);
                    }

                    entDom += pDom;
                    entQ += pQ;
                    entEv += pEv;
                    if (pDom != expectedProf.Domains || pQ != expectedProf.Questions || pEv != expectedProf.Evidence)
                    {
                        errors.Add($"Entity '{actualProf.UnitCode}' counts mismatch: expected {expectedProf.Domains}/{expectedProf.Questions}/{expectedProf.Evidence}, got {pDom}/{pQ}/{pEv}.");
                    }

                    if (string.Equals(actualProf.UnitCode, "HEALTH_CENTER", StringComparison.Ordinal))
                    {
                        hcProj = new V2HealthCenterProjectionSummary
                        {
                            DomainCount = commonDom + pDom,
                            QuestionCount = commonQ + pQ,
                            EvidenceItemCount = commonEv + pEv
                        };
                    }
                    else if (string.Equals(actualProf.UnitCode, "COLLEGES", StringComparison.Ordinal))
                    {
                        collegesProj = new V2HealthCenterProjectionSummary
                        {
                            DomainCount = commonDom + pDom,
                            QuestionCount = commonQ + pQ,
                            EvidenceItemCount = commonEv + pEv
                        };
                    }

                    profileSummaries.Add(new V2EntityProfileValidationSummary
                    {
                        UnitCode = actualProf.UnitCode ?? string.Empty,
                        NameAr = actualProf.NameAr ?? string.Empty,
                        SourcePagePdf = actualProf.SourcePagePdf,
                        UiStatus = actualProf.UiStatus,
                        DomainCount = pDom,
                        QuestionCount = pQ,
                        EvidenceItemCount = pEv
                    });
                }
            }

            missingEnQ = localMissingEnQ;
            missingEnEv = localMissingEnEv;

            if (domains.Count != 39 || questions.Count != 72 || evidenceItems.Count != 83)
                errors.Add($"Total V2 catalogue counts mismatch: expected 39/72/83, got {domains.Count}/{questions.Count}/{evidenceItems.Count}.");

            // Verify Library LIB-03 and LIB-04 duplicate labels preserved separately
            var lib03 = domains.FirstOrDefault(d => d.DomainCode == "LIB-03");
            var lib04 = domains.FirstOrDefault(d => d.DomainCode == "LIB-04");
            if (lib03 != null && lib04 != null)
            {
                var lib03Labels = evidenceItems.Where(e => e.DomainId == lib03.Id).Select(e => e.EvidenceNameAr).ToList();
                var lib04Labels = evidenceItems.Where(e => e.DomainId == lib04.Id).Select(e => e.EvidenceNameAr).ToList();
                libraryAnomalyPreserved =
                    lib03Labels.Contains("اشتراكات") && lib03Labels.Contains("تقارير التحديث") &&
                    lib04Labels.Contains("اشتراكات") && lib04Labels.Contains("تقارير التحديث");
            }
            if (!libraryAnomalyPreserved)
                errors.Add("Library LIB-03 / LIB-04 duplicate evidence labels ('اشتراكات', 'تقارير التحديث') not preserved.");

            allIsoNull = questions.All(q => q.IsoClauseHint == null) && evidenceItems.All(e => e.IsoClauseHint == null);
            if (!allIsoNull)
                errors.Add("All imported V2 IsoClauseHint values must be null.");

            if (errors.Count == 0)
            {
                materialized = new MaterializedV2Catalogue(checklist, domains, questions, evidenceItems);
            }
        }

        private static string ResolveSourceJsonPath(string? requestedPath)
        {
            if (!string.IsNullOrWhiteSpace(requestedPath))
                return Path.GetFullPath(requestedPath);

            foreach (var startDir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var dir = new DirectoryInfo(startDir);
                while (dir != null)
                {
                    var candidate = Path.Combine(dir.FullName, DefaultRelativeSourceJsonPath);
                    if (File.Exists(candidate))
                        return candidate;
                    dir = dir.Parent;
                }
            }

            return Path.GetFullPath(DefaultRelativeSourceJsonPath);
        }

        private static string ComputeDryRunFingerprint(
            string sourceJsonSha256,
            Guid targetChecklistId,
            IReadOnlyList<V2ExistingCatalogueSummary> existingCatalogues,
            string auditInventoryFingerprint,
            IReadOnlyList<string> blockingReasons,
            bool v2ExactMatch)
        {
            var payload = JsonSerializer.Serialize(new
            {
                SourceJsonSha256 = sourceJsonSha256,
                TargetChecklistCode = TargetChecklistCode,
                TargetVersion = TargetVersion,
                TargetChecklistId = targetChecklistId,
                ExistingCatalogues = existingCatalogues,
                AuditInventoryFingerprint = auditInventoryFingerprint,
                BlockingReasons = blockingReasons,
                V2AlreadyActiveAndExactMatch = v2ExactMatch
            });
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        }

        private static JsonIsoStateSnapshot CloneDetachedSnapshot(JsonIsoStateSnapshot source)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(source, JsonEntitySerializer.SerializerOptions);
            return JsonSerializer.Deserialize<JsonIsoStateSnapshot>(bytes, JsonEntitySerializer.SerializerOptions)
                ?? throw new InvalidOperationException("Failed to materialize detached pre-commit JSON snapshot.");
        }

        private sealed record MaterializedV2Catalogue(
            InstitutionalChecklist Checklist,
            List<InstitutionalAuditDomain> Domains,
            List<InstitutionalChecklistQuestion> Questions,
            List<InstitutionalRequiredEvidenceItem> EvidenceItems);

        private sealed class SourceCatalogueRoot
        {
            [JsonPropertyName("catalogue_id")] public string? CatalogueId { get; set; }
            [JsonPropertyName("source")] public SourceMetadata? Source { get; set; }
            [JsonPropertyName("import_rules")] public SourceImportRules? ImportRules { get; set; }
            [JsonPropertyName("common_domains")] public List<SourceDomain>? CommonDomains { get; set; }
            [JsonPropertyName("entities")] public List<SourceEntityProfile>? Entities { get; set; }
        }

        private sealed class SourceMetadata
        {
            [JsonPropertyName("file_name")] public string? FileName { get; set; }
            [JsonPropertyName("cover_title")] public string? CoverTitle { get; set; }
            [JsonPropertyName("cover_status_ar")] public string? CoverStatusAr { get; set; }
            [JsonPropertyName("pdf_page_count")] public int PdfPageCount { get; set; }
            [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
            [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
            [JsonPropertyName("selected_by_project_owner_on")] public string? SelectedByProjectOwnerOn { get; set; }
            [JsonPropertyName("source_selection_status")] public string? SourceSelectionStatus { get; set; }
            [JsonPropertyName("institutional_ratification_reference")] public string? InstitutionalRatificationReference { get; set; }
        }

        private sealed class SourceImportRules
        {
            [JsonPropertyName("english_translation_status")] public string? EnglishTranslationStatus { get; set; }
            [JsonPropertyName("question_evidence_relationship")] public string? QuestionEvidenceRelationship { get; set; }
        }

        private sealed class SourceEntityProfile
        {
            [JsonPropertyName("unit_code")] public string? UnitCode { get; set; }
            [JsonPropertyName("name_ar")] public string? NameAr { get; set; }
            [JsonPropertyName("source_page_pdf")] public int SourcePagePdf { get; set; }
            [JsonPropertyName("ui_status")] public string? UiStatus { get; set; }
            [JsonPropertyName("domains")] public List<SourceDomain>? Domains { get; set; }
        }

        private sealed class SourceDomain
        {
            [JsonPropertyName("code")] public string? Code { get; set; }
            [JsonPropertyName("name_ar")] public string? NameAr { get; set; }
            [JsonPropertyName("source_page_pdf")] public int SourcePagePdf { get; set; }
            [JsonPropertyName("questions")] public List<SourceQuestion>? Questions { get; set; }
            [JsonPropertyName("evidence_items")] public List<SourceEvidenceItem>? EvidenceItems { get; set; }
        }

        private sealed class SourceQuestion
        {
            [JsonPropertyName("code")] public string? Code { get; set; }
            [JsonPropertyName("text_ar")] public string? TextAr { get; set; }
            [JsonPropertyName("translation_en")] public string? TranslationEn { get; set; }
        }

        private sealed class SourceEvidenceItem
        {
            [JsonPropertyName("code")] public string? Code { get; set; }
            [JsonPropertyName("name_ar")] public string? NameAr { get; set; }
            [JsonPropertyName("translation_en")] public string? TranslationEn { get; set; }
        }
    }
}
