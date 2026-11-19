using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Controllers;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.Concurrency;
using ZU.IsoSystem.Api.Infrastructure.Migrations;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Tests
{
    public class AdversarialRemediationTests
    {
        private static IsoDbContext CreateModelInspectionContext()
        {
            var options = new DbContextOptionsBuilder<IsoDbContext>()
                .UseNpgsql("Host=localhost;Database=model_inspection_only;Username=none;Password=none")
                .Options;
            return new IsoDbContext(options);
        }
        // =====================================================================
        // STAGE A & B — CAP State Machine & Projection Rebuild Adversarial Tests
        // =====================================================================

        [Fact]
        public void CapStateMachine_FullLegalLifecycle_TransitionsDeterministically()
        {
            var assigneeId = Guid.NewGuid();
            var evidenceVersionId = Guid.NewGuid();

            // 1. NotAssigned -> Assigned
            using var assignPayload = JsonDocument.Parse(JsonSerializer.Serialize(new { assignedToUserId = assigneeId }));
            var (state1, assignee1) = CapService.ValidateAndComputeTransition(
                CapStates.NotAssigned, null, CapEventTypes.ActionAssigned, assignPayload.RootElement);
            Assert.Equal(CapStates.Assigned, state1);
            Assert.Equal(assigneeId, assignee1);

            // 2. Assigned -> PlanSubmitted
            using var planPayload = JsonDocument.Parse(JsonSerializer.Serialize(new { actionPlanDetails = "تحليل السبب الجذري وتحديث الإجراء التشغيلي" }));
            var (state2, assignee2) = CapService.ValidateAndComputeTransition(
                state1, assignee1, CapEventTypes.ActionPlanSubmitted, planPayload.RootElement);
            Assert.Equal(CapStates.PlanSubmitted, state2);
            Assert.Equal(assigneeId, assignee2);

            // 3. PlanSubmitted -> PlanRejected
            using var rejectPlanPayload = JsonDocument.Parse(JsonSerializer.Serialize(new { reviewNotes = "يرجى تحديد جدول زمني واضح للتنفيذ" }));
            var (state3, assignee3) = CapService.ValidateAndComputeTransition(
                state2, assignee2, CapEventTypes.ActionPlanRejected, rejectPlanPayload.RootElement);
            Assert.Equal(CapStates.PlanRejected, state3);

            // 4. PlanRejected -> PlanSubmitted (resubmission)
            using var resubmitPlanPayload = JsonDocument.Parse(JsonSerializer.Serialize(new { actionPlanDetails = "خطة مصححة مع جدول زمني مفصل" }));
            var (state4, assignee4) = CapService.ValidateAndComputeTransition(
                state3, assignee3, CapEventTypes.ActionPlanSubmitted, resubmitPlanPayload.RootElement);
            Assert.Equal(CapStates.PlanSubmitted, state4);

            // 5. PlanSubmitted -> PlanApproved
            using var approvePlanPayload = JsonDocument.Parse("{}");
            var (state5, assignee5) = CapService.ValidateAndComputeTransition(
                state4, assignee4, CapEventTypes.ActionPlanApproved, approvePlanPayload.RootElement);
            Assert.Equal(CapStates.PlanApproved, state5);

            // 6. PlanApproved -> EvidenceSubmitted
            using var submitEvPayload = JsonDocument.Parse(JsonSerializer.Serialize(new { evidenceVersionId }));
            var (state6, assignee6) = CapService.ValidateAndComputeTransition(
                state5, assignee5, CapEventTypes.VerificationEvidenceSubmitted, submitEvPayload.RootElement);
            Assert.Equal(CapStates.EvidenceSubmitted, state6);

            // 7. EvidenceSubmitted -> EvidenceRejected
            using var rejectEvPayload = JsonDocument.Parse(JsonSerializer.Serialize(new { reviewNotes = "الدليل غير موقع رسمياً" }));
            var (state7, assignee7) = CapService.ValidateAndComputeTransition(
                state6, assignee6, CapEventTypes.VerificationEvidenceRejected, rejectEvPayload.RootElement);
            Assert.Equal(CapStates.EvidenceRejected, state7);

            // 8. EvidenceRejected -> EvidenceSubmitted (resubmission)
            var newEvVersionId = Guid.NewGuid();
            using var resubmitEvPayload = JsonDocument.Parse(JsonSerializer.Serialize(new { evidenceVersionId = newEvVersionId }));
            var (state8, assignee8) = CapService.ValidateAndComputeTransition(
                state7, assignee7, CapEventTypes.VerificationEvidenceSubmitted, resubmitEvPayload.RootElement);
            Assert.Equal(CapStates.EvidenceSubmitted, state8);

            // 9. EvidenceSubmitted -> Closed
            using var closePayload = JsonDocument.Parse("{}");
            var (state9, assignee9) = CapService.ValidateAndComputeTransition(
                state8, assignee8, CapEventTypes.ActionVerifiedAndClosed, closePayload.RootElement);
            Assert.Equal(CapStates.Closed, state9);
            Assert.Equal(assigneeId, assignee9);
        }

        [Theory]
        [InlineData(CapStates.NotAssigned, CapEventTypes.ActionPlanSubmitted)]
        [InlineData(CapStates.NotAssigned, CapEventTypes.ActionPlanApproved)]
        [InlineData(CapStates.NotAssigned, CapEventTypes.ActionVerifiedAndClosed)]
        [InlineData(CapStates.Assigned, CapEventTypes.ActionAssigned)]
        [InlineData(CapStates.Assigned, CapEventTypes.ActionPlanApproved)]
        [InlineData(CapStates.Assigned, CapEventTypes.VerificationEvidenceSubmitted)]
        [InlineData(CapStates.Assigned, CapEventTypes.ActionVerifiedAndClosed)]
        [InlineData(CapStates.PlanSubmitted, CapEventTypes.VerificationEvidenceSubmitted)]
        [InlineData(CapStates.PlanSubmitted, CapEventTypes.ActionVerifiedAndClosed)]
        [InlineData(CapStates.PlanApproved, CapEventTypes.ActionVerifiedAndClosed)]
        [InlineData(CapStates.Closed, CapEventTypes.ActionAssigned)]
        [InlineData(CapStates.Closed, CapEventTypes.ActionPlanSubmitted)]
        [InlineData(CapStates.Closed, CapEventTypes.ActionVerifiedAndClosed)]
        public void CapStateMachine_IllegalTransitions_AreStrictlyRejectedInBothLiveAndRebuildModes(
            string currentState, string attemptedEventType)
        {
            var dummyAssignee = Guid.NewGuid();
            using var payload = JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                assignedToUserId = dummyAssignee,
                actionPlanDetails = "Plan",
                evidenceVersionId = Guid.NewGuid(),
                reviewNotes = "Notes"
            }));

            // Live mode rejection
            var liveEx = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(currentState, dummyAssignee, attemptedEventType, payload.RootElement, isRebuild: false));
            Assert.Equal(CapErrorCodes.IllegalStateTransition, liveEx.ErrorCode);

            // Projection Rebuild mode rejection (Stage B must enforce identical legal transitions!)
            var rebuildEx = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(currentState, dummyAssignee, attemptedEventType, payload.RootElement, isRebuild: true));
            Assert.Equal(CapErrorCodes.IllegalStateTransition, rebuildEx.ErrorCode);
        }

        [Fact]
        public void CapStateMachine_UnknownOrMalformedEventTypes_AreRejected()
        {
            using var payload = JsonDocument.Parse("{}");

            var exLive = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(CapStates.NotAssigned, null, "InventedEventType", payload.RootElement, isRebuild: false));
            Assert.Equal(CapErrorCodes.UnknownEventType, exLive.ErrorCode);

            var exRebuild = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(CapStates.NotAssigned, null, "InventedEventType", payload.RootElement, isRebuild: true));
            Assert.Equal(CapErrorCodes.CorruptedHistoricalEvent, exRebuild.ErrorCode);
        }

        // =====================================================================
        // STAGE E — Eliminate False Success Defaults Adversarial Tests
        // =====================================================================

        [Fact]
        public void Entities_DefaultValues_NeverContainFalseSuccessDefaults()
        {
            var version = new EvidenceVersion();
            Assert.Equal("PendingValidation", version.TechnicalValidationStatus);
            Assert.NotEqual("Passed", version.TechnicalValidationStatus);
            Assert.NotEqual("Validated", version.TechnicalValidationStatus);

            Assert.Equal("PendingScan", version.FileSecurityScanStatus);
            Assert.NotEqual("Passed", version.FileSecurityScanStatus);

            Assert.Equal("Active", version.LifecycleStatus);
            Assert.Null(version.SupersededByVersionId);

            var mapping = new EvidenceRequirementMapping();
            Assert.Equal("NotEvaluated", mapping.SufficiencyStatus);
            Assert.NotEqual("Sufficient", mapping.SufficiencyStatus);
            Assert.Equal("Active", mapping.MappingOperationalStatus);
            Assert.True(mapping.IsActive);

            var scopeCls = new AuditScopeClassification();
            Assert.Equal("NotClassified", scopeCls.ApplicabilityStatus);
            Assert.NotEqual("Applicable", scopeCls.ApplicabilityStatus);

            var ratification = new CatalogRatification();
            Assert.Equal("PendingRatification", ratification.RatificationStatus);
            Assert.NotEqual("Ratified", ratification.RatificationStatus);

            var capProj = new AuditFindingActionProjection();
            Assert.Equal(CapStates.NotAssigned, capProj.CurrentActionState);
            Assert.Equal(0, capProj.LatestSequenceNumber);
        }

        // =====================================================================
        // STAGE G — Deterministic Lock Key Derivation Adversarial Tests
        // =====================================================================

        [Fact]
        public void DeterministicLockKeyProvider_ProducesCrossCallReproducibleAndNamespaceIsolatedKeys()
        {
            var entityId = Guid.Parse("11111111-2222-3333-4444-555555555555");

            var keyCap1 = DeterministicLockKeyProvider.DeriveInt64LockKey(DeterministicLockKeyProvider.NamespaceCapFinding, entityId);
            var keyCap2 = DeterministicLockKeyProvider.DeriveInt64LockKey(DeterministicLockKeyProvider.NamespaceCapFinding, entityId);
            Assert.Equal(keyCap1, keyCap2);

            // Different namespace for the exact same Guid must produce a distinct lock key
            var keyAudit = DeterministicLockKeyProvider.DeriveInt64LockKey(DeterministicLockKeyProvider.NamespaceAuditWorkflow, entityId);
            Assert.NotEqual(keyCap1, keyAudit);

            // Empty Guid must be rejected
            Assert.Throws<ArgumentException>(() =>
                DeterministicLockKeyProvider.DeriveInt64LockKey(DeterministicLockKeyProvider.NamespaceCapFinding, Guid.Empty));
        }

        [Fact]
        public void DeterministicLockKeyProvider_OrdersGuidPairsCanonicallyRegardlessOfInputOrder()
        {
            var idSmall = Guid.Parse("00000000-0000-0000-0000-000000000001");
            var idLarge = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

            var order1 = DeterministicLockKeyProvider.OrderPairDeterministically(idSmall, idLarge);
            var order2 = DeterministicLockKeyProvider.OrderPairDeterministically(idLarge, idSmall);

            Assert.Equal(idSmall, order1.First);
            Assert.Equal(idLarge, order1.Second);
            Assert.Equal(order1, order2);
        }

        // =====================================================================
        // STAGE C — Catalog Fingerprint Reproducibility Tests
        // =====================================================================

        [Fact]
        public void ComputeCatalogFingerprint_IsOrderIndependentAndSensitiveToAnyMutation()
        {
            var standard = new IsoStandard
            {
                Id = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
                Code = "ISO 9001:2015",
                VersionYear = 2015,
                IsActive = true
            };

            var req1 = new IsoRequirement
            {
                Id = Guid.Parse("00000001-0000-0000-0000-000000000001"),
                RequirementCode = "4.1",
                IsMandatory = true
            };
            var req2 = new IsoRequirement
            {
                Id = Guid.Parse("00000002-0000-0000-0000-000000000002"),
                RequirementCode = "4.2",
                IsMandatory = true
            };

            var fpOrderA = AuditService.ComputeCatalogFingerprint(standard, new[] { req1, req2 });
            var fpOrderB = AuditService.ComputeCatalogFingerprint(standard, new[] { req2, req1 });
            Assert.Equal(fpOrderA, fpOrderB);
            Assert.Equal(64, fpOrderA.Length);

            // Mutating a requirement code changes the fingerprint
            var req2Mutated = new IsoRequirement
            {
                Id = req2.Id,
                RequirementCode = "4.2.1",
                IsMandatory = true
            };
            var fpMutated = AuditService.ComputeCatalogFingerprint(standard, new[] { req1, req2Mutated });
            Assert.NotEqual(fpOrderA, fpMutated);
        }

        // =====================================================================
        // STAGE F — Consolidated PostgreSQL 18 DDL Lexical & Structural Verification
        // =====================================================================

        [Fact]
        public void ConsolidatedMigrationSql_PassesLexicalScannerAndContainsAllStageInvariants()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var sqlPath = Path.Combine(repoRoot, "database", "migrations", "V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql");
            Assert.True(File.Exists(sqlPath), $"Expected migration file at {sqlPath}");

            var sqlContent = File.ReadAllText(sqlPath, Encoding.UTF8);

            // 1. Verify lexical integrity (no unterminated dollar quotes, strings, or block comments)
            SqlPayloadLexicalScanner.ScanAndValidate(sqlContent);

            // 2. Verify Stage D trigger guards OLD references with IF TG_OP = 'UPDATE'
            Assert.Contains("IF TG_OP = 'UPDATE' THEN", sqlContent, StringComparison.Ordinal);
            Assert.Contains("BEFORE INSERT OR UPDATE ON public.evidence_versions", sqlContent, StringComparison.Ordinal);
            Assert.Contains("EVIDENCE_SELF_SUPERSESSION_FORBIDDEN", sqlContent, StringComparison.Ordinal);
            Assert.Contains("EVIDENCE_SUPERSESSION_CYCLE_DETECTED", sqlContent, StringComparison.Ordinal);
            Assert.Contains("EVIDENCE_SUPERSESSION_CROSS_DOCUMENT_FORBIDDEN", sqlContent, StringComparison.Ordinal);
            Assert.Contains("EVIDENCE_SUPERSESSION_CROSS_AUDIT_FORBIDDEN", sqlContent, StringComparison.Ordinal);

            // 3. Verify Stage E safe defaults in SQL (no false 'Passed' or 'Validated' defaults)
            Assert.Contains("DEFAULT 'PendingValidation'", sqlContent, StringComparison.Ordinal);
            Assert.Contains("DEFAULT 'PendingScan'", sqlContent, StringComparison.Ordinal);
            Assert.Contains("DEFAULT 'NotEvaluated'", sqlContent, StringComparison.Ordinal);
            Assert.Contains("DEFAULT 'NotClassified'", sqlContent, StringComparison.Ordinal);
            Assert.DoesNotContain("DEFAULT 'Passed'", sqlContent, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DEFAULT 'Validated'", sqlContent, StringComparison.OrdinalIgnoreCase);

            // 4. Verify Stage A & B CAP Event Store & Projection constraints in SQL
            Assert.Contains("CREATE TABLE IF NOT EXISTS public.audit_finding_action_events", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CREATE TABLE IF NOT EXISTS public.audit_finding_action_projections", sqlContent, StringComparison.Ordinal);
            Assert.Contains("uq_cap_event_finding_sequence", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CAP_FINDING_AUDIT_MISMATCH", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CAP_ILLEGAL_STATE_TRANSITION", sqlContent, StringComparison.Ordinal);
        }

        [Fact]
        public void EfCoreModel_StageF_ContainsAllRequiredEntitiesIndexesDefaultsAndDeleteBehaviors()
        {
            using var context = CreateModelInspectionContext();
            var model = context.Model;

            // 1. Verify all new entities are registered in IsoDbContext
            var evEntity = model.FindEntityType(typeof(EvidenceVersion));
            var mapEntity = model.FindEntityType(typeof(EvidenceRequirementMapping));
            var scopeClsEntity = model.FindEntityType(typeof(AuditScopeClassification));
            var scopeExEntity = model.FindEntityType(typeof(AuditScopeExemption));
            var ratEntity = model.FindEntityType(typeof(CatalogRatification));
            var capEvEntity = model.FindEntityType(typeof(AuditFindingActionEvent));
            var capProjEntity = model.FindEntityType(typeof(AuditFindingActionProjection));

            Assert.NotNull(evEntity);
            Assert.NotNull(mapEntity);
            Assert.NotNull(scopeClsEntity);
            Assert.NotNull(scopeExEntity);
            Assert.NotNull(ratEntity);
            Assert.NotNull(capEvEntity);
            Assert.NotNull(capProjEntity);

            // 2. Verify EF Core default values match safe defaults (never 'Passed' or 'Validated')
            Assert.Equal("PendingValidation", evEntity!.FindProperty(nameof(EvidenceVersion.TechnicalValidationStatus))?.GetDefaultValue());
            Assert.Equal("PendingScan", evEntity.FindProperty(nameof(EvidenceVersion.FileSecurityScanStatus))?.GetDefaultValue());
            Assert.Equal("Active", evEntity.FindProperty(nameof(EvidenceVersion.LifecycleStatus))?.GetDefaultValue());

            Assert.Equal("NotEvaluated", mapEntity!.FindProperty(nameof(EvidenceRequirementMapping.SufficiencyStatus))?.GetDefaultValue());
            Assert.Equal("Active", mapEntity.FindProperty(nameof(EvidenceRequirementMapping.MappingOperationalStatus))?.GetDefaultValue());

            Assert.Equal("NotClassified", scopeClsEntity!.FindProperty(nameof(AuditScopeClassification.ApplicabilityStatus))?.GetDefaultValue());
            Assert.Equal("PendingRatification", ratEntity!.FindProperty(nameof(CatalogRatification.RatificationStatus))?.GetDefaultValue());
            Assert.Equal("NotAssigned", capProjEntity!.FindProperty(nameof(AuditFindingActionProjection.CurrentActionState))?.GetDefaultValue());

            // 3. Verify unique indexes on AuditScopeClassification, AuditFindingActionEvent, and CatalogRatification
            Assert.Contains(scopeClsEntity.GetIndexes(), idx =>
                idx.IsUnique && idx.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(AuditScopeClassification.AuditId), nameof(AuditScopeClassification.IsoRequirementId) }));
            Assert.Contains(scopeClsEntity.GetIndexes(), idx =>
                idx.IsUnique && idx.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(AuditScopeClassification.AuditId), nameof(AuditScopeClassification.RequirementCode) }));

            Assert.Contains(capEvEntity!.GetIndexes(), idx =>
                idx.IsUnique && idx.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(AuditFindingActionEvent.FindingId), nameof(AuditFindingActionEvent.SequenceNumber) }));
            Assert.Contains(capEvEntity.GetIndexes(), idx =>
                idx.IsUnique && idx.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(AuditFindingActionEvent.IdempotencyKey) }));

            // 4. Verify Restrict delete behavior on EvidenceVersion supersession self-FK
            var supersessionFk = evEntity.GetForeignKeys()
                .FirstOrDefault(fk => fk.Properties.Any(p => p.Name == nameof(EvidenceVersion.SupersededByVersionId)));
            Assert.NotNull(supersessionFk);
            Assert.Equal(DeleteBehavior.Restrict, supersessionFk!.DeleteBehavior);
        }

        [Fact]
        public void CapStateMachine_MissingAssigneeOrMissingPayloadFields_AreRejectedDeterministically()
        {
            // ActionAssigned without assignedToUserId
            using var emptyJson = JsonDocument.Parse("{}");
            var ex1 = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(CapStates.NotAssigned, null, CapEventTypes.ActionAssigned, emptyJson.RootElement));
            Assert.Equal(CapErrorCodes.InvalidPayload, ex1.ErrorCode);

            // ActionPlanSubmitted without actionPlanDetails
            var ex2 = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(CapStates.Assigned, Guid.NewGuid(), CapEventTypes.ActionPlanSubmitted, emptyJson.RootElement));
            Assert.Equal(CapErrorCodes.InvalidPayload, ex2.ErrorCode);

            // ActionPlanRejected without reviewNotes
            var ex3 = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(CapStates.PlanSubmitted, Guid.NewGuid(), CapEventTypes.ActionPlanRejected, emptyJson.RootElement));
            Assert.Equal(CapErrorCodes.InvalidPayload, ex3.ErrorCode);

            // VerificationEvidenceSubmitted without evidenceVersionId
            var ex4 = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(CapStates.PlanApproved, Guid.NewGuid(), CapEventTypes.VerificationEvidenceSubmitted, emptyJson.RootElement));
            Assert.Equal(CapErrorCodes.InvalidPayload, ex4.ErrorCode);

            // VerificationEvidenceRejected without reviewNotes
            var ex5 = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(CapStates.EvidenceSubmitted, Guid.NewGuid(), CapEventTypes.VerificationEvidenceRejected, emptyJson.RootElement));
            Assert.Equal(CapErrorCodes.InvalidPayload, ex5.ErrorCode);
        }

        // =====================================================================
        // STAGE G — ZU-ISO-REMEDIATION-FLASH-01 Verified Adversarial Tests
        // =====================================================================

        [Theory]
        [InlineData(CapEventTypes.ActionAssigned)]
        [InlineData(CapEventTypes.ActionPlanSubmitted)]
        [InlineData(CapEventTypes.ActionPlanRejected)]
        [InlineData(CapEventTypes.ActionPlanApproved)]
        [InlineData(CapEventTypes.VerificationEvidenceSubmitted)]
        [InlineData(CapEventTypes.VerificationEvidenceRejected)]
        [InlineData(CapEventTypes.ActionVerifiedAndClosed)]
        public void CapService_V1RoleAuthorization_StrictlyRestrictedToQualityManager_AndRejectsQualityOfficer(string eventType)
        {
            var authMethod = typeof(CapService).GetMethod("AuthorizeEventActor", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(authMethod);

            // 1. Quality Manager must succeed for all legal event types
            authMethod.Invoke(null, new object[] { eventType, new[] { "ROLE_QUALITY_MANAGER" } });

            // 2. Quality Officer must be rejected with 403 / UNAUTHORIZED_ACTOR for all events in V1
            var exQo = Assert.Throws<TargetInvocationException>(() =>
                authMethod.Invoke(null, new object[] { eventType, new[] { "ROLE_QUALITY_OFFICER" } }));
            Assert.IsType<CapDomainException>(exQo.InnerException);
            Assert.Equal(CapErrorCodes.UnauthorizedActor, ((CapDomainException)exQo.InnerException).ErrorCode);
            Assert.Equal(403, ((CapDomainException)exQo.InnerException).HttpStatusCode);

            // 3. Other unprivileged roles must be rejected
            var exOther = Assert.Throws<TargetInvocationException>(() =>
                authMethod.Invoke(null, new object[] { eventType, new[] { "ROLE_STUDENT", "ROLE_DEAN" } }));
            Assert.IsType<CapDomainException>(exOther.InnerException);
            Assert.Equal(CapErrorCodes.UnauthorizedActor, ((CapDomainException)exOther.InnerException).ErrorCode);

            // 4. Empty roles must be rejected
            var exEmpty = Assert.Throws<TargetInvocationException>(() =>
                authMethod.Invoke(null, new object[] { eventType, Array.Empty<string>() }));
            Assert.IsType<CapDomainException>(exEmpty.InnerException);
            Assert.Equal(CapErrorCodes.UnauthorizedActor, ((CapDomainException)exEmpty.InnerException).ErrorCode);
        }

        [Fact]
        public void CapController_Endpoints_EnforceQualityManagerAuthorizationAttribute()
        {
            var submitMethod = typeof(CapController).GetMethod(nameof(CapController.SubmitEvent));
            Assert.NotNull(submitMethod);
            var submitAuth = submitMethod.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(submitAuth);
            Assert.Equal("ROLE_QUALITY_MANAGER", submitAuth.Roles);

            var rebuildMethod = typeof(CapController).GetMethod(nameof(CapController.RebuildProjection));
            Assert.NotNull(rebuildMethod);
            var rebuildAuth = rebuildMethod.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(rebuildAuth);
            Assert.Equal("ROLE_QUALITY_MANAGER", rebuildAuth.Roles);
        }

        [Fact]
        public void EvidenceController_LifecycleEndpoints_AreDefinedWithExpectedHttpRoutes()
        {
            var supersedeMethod = typeof(EvidenceController).GetMethod(nameof(EvidenceController.SupersedeVersion));
            Assert.NotNull(supersedeMethod);
            var supersedePost = supersedeMethod.GetCustomAttribute<HttpPostAttribute>();
            Assert.NotNull(supersedePost);
            Assert.Equal("versions/supersede", supersedePost.Template);

            var revokeMethod = typeof(EvidenceController).GetMethod(nameof(EvidenceController.RevokeVersion));
            Assert.NotNull(revokeMethod);
            var revokePost = revokeMethod.GetCustomAttribute<HttpPostAttribute>();
            Assert.NotNull(revokePost);
            Assert.Equal("versions/revoke", revokePost.Template);
        }

        [Fact]
        public void EvidenceLifecycle_StatusConstants_AreCentralizedAndMutuallyConsistent()
        {
            // Technical Validation Statuses
            Assert.Equal("PendingValidation", TechnicalValidationStatuses.PendingValidation);
            Assert.Equal("Validated", TechnicalValidationStatuses.Validated);
            Assert.Equal("FailedValidation", TechnicalValidationStatuses.FailedValidation);

            // File Security Scan Statuses
            Assert.Equal("PendingScan", FileSecurityScanStatuses.PendingScan);
            Assert.Equal("Passed", FileSecurityScanStatuses.Passed);
            Assert.Equal("Failed", FileSecurityScanStatuses.Failed);
            Assert.Equal("Quarantined", FileSecurityScanStatuses.Quarantined);

            // Evidence Lifecycle Statuses
            Assert.Equal("Active", EvidenceLifecycleStatuses.Active);
            Assert.Equal("Superseded", EvidenceLifecycleStatuses.Superseded);
            Assert.Equal("Revoked", EvidenceLifecycleStatuses.Revoked);

            // Mapping Operational Statuses
            Assert.Equal("Active", MappingOperationalStatuses.Active);
            Assert.Equal("SupersededByRevision", MappingOperationalStatuses.SupersededByRevision);
            Assert.Equal("RevokedByRemediation", MappingOperationalStatuses.RevokedByRemediation);
        }

        [Fact]
        public void EvidenceSupersession_DeterministicOrdering_OrdersConsistentlyRegardlessOfInputOrder()
        {
            var id1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
            var id2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

            var (firstA, secondA) = DeterministicLockKeyProvider.OrderPairDeterministically(id1, id2);
            var (firstB, secondB) = DeterministicLockKeyProvider.OrderPairDeterministically(id2, id1);

            Assert.Equal(id1, firstA);
            Assert.Equal(id2, secondA);
            Assert.Equal(firstA, firstB);
            Assert.Equal(secondA, secondB);
        }

        [Fact]
        public void FindingLocks_DeterministicKeyDerivation_IsStableAndDistinctAcrossNamespaces()
        {
            var id = Guid.Parse("33333333-3333-3333-3333-333333333333");

            var keyFinding = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding, id);
            var keyAudit = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceAuditWorkflow, id);

            // Derivation must be repeatable
            var keyFindingRepeat = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding, id);
            Assert.Equal(keyFinding, keyFindingRepeat);

            // Distinct namespaces with the same Guid MUST produce different 64-bit lock keys
            Assert.NotEqual(keyFinding, keyAudit);
        }

        // =====================================================================
        // STAGE H — ZU-ISO-FLASH-REMEDIATION-02 Final Authorization & Idempotency Tests
        // =====================================================================

        private class FakeEvidenceService : IEvidenceService
        {
            public Task<EvidenceDocumentDto> CreateDocumentAsync(CreateEvidenceDocumentRequest request, Guid callerUserId, bool isQualityManager)
            {
                if (!isQualityManager)
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية تعريف وثائق الأدلة في الإصدار الأول.");
                return Task.FromResult(new EvidenceDocumentDto { Id = Guid.NewGuid(), DocumentCode = request.DocumentCode });
            }

            public Task<List<EvidenceDocumentDto>> GetDocumentsAsync(Guid? organizationalUnitId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => Task.FromResult(new List<EvidenceDocumentDto> { new EvidenceDocumentDto { Id = Guid.NewGuid(), DocumentCode = "DOC-01" } });

            public Task<EvidenceDocumentDto?> GetDocumentByIdAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => Task.FromResult<EvidenceDocumentDto?>(new EvidenceDocumentDto { Id = documentId, DocumentCode = "DOC-01" });

            public Task<List<EvidenceVersionDto>> GetDocumentVersionsAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => Task.FromResult(new List<EvidenceVersionDto>());

            public Task<List<EvidenceVersionDto>> GetAuditVersionsAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => Task.FromResult(new List<EvidenceVersionDto>());

            public Task<EvidenceVersionDto> UploadVersionAsync(UploadEvidenceVersionRequest request, IFormFile file, Guid callerUserId, bool isQualityManager, bool isQualityOfficer = false)
            {
                if (!isQualityManager)
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية رفع الأدلة في الإصدار الأول.");
                return Task.FromResult(new EvidenceVersionDto { Id = Guid.NewGuid(), VersionNumber = 1 });
            }

            public Task<AuditEvidenceSummaryDto> GetAuditEvidenceAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => Task.FromResult(new AuditEvidenceSummaryDto { AuditId = auditId });

            public Task<(Stream FileStream, string MimeType, string OriginalFileName)> DownloadVersionAsync(Guid versionId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
                => Task.FromResult<(Stream, string, string)>((new MemoryStream(new byte[] { 1, 2, 3 }), "application/pdf", "test.pdf"));

            public Task<EvidenceRequirementMappingDto> MapRequirementAsync(CreateEvidenceRequirementMappingRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer = false)
            {
                if (!isQualityManager)
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية ربط الأدلة بالمتطلبات في الإصدار الأول.");
                return Task.FromResult(new EvidenceRequirementMappingDto { Id = Guid.NewGuid() });
            }

            public Task<EvidenceRequirementMappingDto> EvaluateSufficiencyAsync(Guid mappingId, EvaluateEvidenceSufficiencyRequest request, Guid callerUserId, bool isQualityManager)
            {
                if (!isQualityManager)
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية تقييم كفاية الأدلة في الإصدار الأول.");
                return Task.FromResult(new EvidenceRequirementMappingDto { Id = mappingId, SufficiencyStatus = request.SufficiencyStatus });
            }

            public Task<EvidenceVersionDto> SupersedeVersionAsync(SupersedeEvidenceVersionRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer = false)
            {
                if (!isQualityManager)
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية استبدال نسخ الأدلة في الإصدار الأول.");
                return Task.FromResult(new EvidenceVersionDto { Id = request.OldVersionId, LifecycleStatus = "Superseded" });
            }

            public Task<EvidenceVersionDto> RevokeVersionAsync(RevokeEvidenceVersionRequest request, Guid callerUserId, bool isQualityManager)
            {
                if (!isQualityManager)
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "إلغاء نسخ الأدلة (Revocation) مقصور على مدير الجودة حصراً.");
                return Task.FromResult(new EvidenceVersionDto { Id = request.VersionId, LifecycleStatus = "Revoked" });
            }

            public Task<EvidenceVersionDto> RecordSecurityScanResultAsync(Guid versionId, string scanStatus, string? notes, Guid callerUserId, bool isQualityManager)
                => throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ScannerAuthorizationRequired, "Scanner authority required.");

            public Task<EvidenceVersionDto> RecordAuthoritativeSecurityScanResultAsync(Guid versionId, RecordSecurityScanResultRequest request, string scannerIdentity, bool isAuthorizedScannerService)
            {
                if (!isAuthorizedScannerService)
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ScannerAuthorizationRequired, "Scanner authority required.");
                return Task.FromResult(new EvidenceVersionDto { Id = versionId, FileSecurityScanStatus = request.ScanStatus });
            }
        }

        private static EvidenceController CreateEvidenceControllerWithUser(string role, Guid userId)
        {
            var fakeService = new FakeEvidenceService();
            var controller = new EvidenceController(fakeService, NullLogger<EvidenceController>.Instance);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            };

            return controller;
        }

        private static IFormFile CreateDummyFormFile()
        {
            var content = "dummy file content"u8.ToArray();
            var stream = new MemoryStream(content);
            return new FormFile(stream, 0, content.Length, "file", "document.pdf")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };
        }

        [Fact]
        public async Task EvidenceController_QualityOfficer_StrictlyRejectedFromAllOperationalWritesWith403()
        {
            var userId = Guid.NewGuid();
            var controller = CreateEvidenceControllerWithUser("ROLE_QUALITY_OFFICER", userId);

            // 1. CreateDocument
            var createRes = await controller.CreateDocument(new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = Guid.NewGuid(),
                DocumentCode = "DOC-01",
                Title = "Test Document",
                Category = "Policies"
            });
            var objCreate = Assert.IsType<ObjectResult>(createRes.Result);
            Assert.Equal(403, objCreate.StatusCode);
            var errCreate = Assert.IsType<ErrorResponseDto>(objCreate.Value);
            Assert.Equal(EvidenceErrorCodes.ForbiddenRole, errCreate.ErrorCode);

            // 2. UploadVersion
            var uploadRes = await controller.UploadVersion(new UploadEvidenceVersionRequest
            {
                AuditId = Guid.NewGuid(),
                EvidenceDocumentId = Guid.NewGuid(),
                RevisionReason = "Regular update"
            }, CreateDummyFormFile());
            var objUpload = Assert.IsType<ObjectResult>(uploadRes.Result);
            Assert.Equal(403, objUpload.StatusCode);
            var errUpload = Assert.IsType<ErrorResponseDto>(objUpload.Value);
            Assert.Equal(EvidenceErrorCodes.ForbiddenRole, errUpload.ErrorCode);

            // 3. MapRequirement
            var mapRes = await controller.MapRequirement(new CreateEvidenceRequirementMappingRequest
            {
                AuditId = Guid.NewGuid(),
                IsoRequirementId = Guid.NewGuid(),
                EvidenceVersionId = Guid.NewGuid()
            });
            var objMap = Assert.IsType<ObjectResult>(mapRes.Result);
            Assert.Equal(403, objMap.StatusCode);
            var errMap = Assert.IsType<ErrorResponseDto>(objMap.Value);
            Assert.Equal(EvidenceErrorCodes.ForbiddenRole, errMap.ErrorCode);

            // 4. SupersedeVersion
            var supersedeRes = await controller.SupersedeVersion(new SupersedeEvidenceVersionRequest
            {
                OldVersionId = Guid.NewGuid(),
                NewVersionId = Guid.NewGuid(),
                Reason = "Superseded by newer revision"
            });
            var objSupersede = Assert.IsType<ObjectResult>(supersedeRes.Result);
            Assert.Equal(403, objSupersede.StatusCode);
            var errSupersede = Assert.IsType<ErrorResponseDto>(objSupersede.Value);
            Assert.Equal(EvidenceErrorCodes.ForbiddenRole, errSupersede.ErrorCode);

            // 5. RevokeVersion
            var revokeRes = await controller.RevokeVersion(new RevokeEvidenceVersionRequest
            {
                VersionId = Guid.NewGuid(),
                Reason = "Revoked due to error"
            });
            var objRevoke = Assert.IsType<ObjectResult>(revokeRes.Result);
            Assert.Equal(403, objRevoke.StatusCode);
            var errRevoke = Assert.IsType<ErrorResponseDto>(objRevoke.Value);
            Assert.Equal(EvidenceErrorCodes.ForbiddenRole, errRevoke.ErrorCode);

            // 6. EvaluateSufficiency
            var evalRes = await controller.EvaluateSufficiency(Guid.NewGuid(), new EvaluateEvidenceSufficiencyRequest
            {
                SufficiencyStatus = "Sufficient"
            });
            var objEval = Assert.IsType<ObjectResult>(evalRes.Result);
            Assert.Equal(403, objEval.StatusCode);
            var errEval = Assert.IsType<ErrorResponseDto>(objEval.Value);
            Assert.Equal(EvidenceErrorCodes.ForbiddenRole, errEval.ErrorCode);
        }

        [Fact]
        public async Task EvidenceController_LeadAuditor_StrictlyRejectedFromOperationalWritesWith403()
        {
            var userId = Guid.NewGuid();
            var controller = CreateEvidenceControllerWithUser("ROLE_LEAD_AUDITOR", userId);

            // 1. CreateDocument
            var createRes = await controller.CreateDocument(new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = Guid.NewGuid(),
                DocumentCode = "DOC-01",
                Title = "Test Document",
                Category = "Policies"
            });
            var objCreate = Assert.IsType<ObjectResult>(createRes.Result);
            Assert.Equal(403, objCreate.StatusCode);

            // 2. UploadVersion
            var uploadRes = await controller.UploadVersion(new UploadEvidenceVersionRequest
            {
                AuditId = Guid.NewGuid(),
                EvidenceDocumentId = Guid.NewGuid(),
                RevisionReason = "Regular update"
            }, CreateDummyFormFile());
            var objUpload = Assert.IsType<ObjectResult>(uploadRes.Result);
            Assert.Equal(403, objUpload.StatusCode);

            // 3. MapRequirement
            var mapRes = await controller.MapRequirement(new CreateEvidenceRequirementMappingRequest
            {
                AuditId = Guid.NewGuid(),
                IsoRequirementId = Guid.NewGuid(),
                EvidenceVersionId = Guid.NewGuid()
            });
            var objMap = Assert.IsType<ObjectResult>(mapRes.Result);
            Assert.Equal(403, objMap.StatusCode);

            // 4. SupersedeVersion
            var supersedeRes = await controller.SupersedeVersion(new SupersedeEvidenceVersionRequest
            {
                OldVersionId = Guid.NewGuid(),
                NewVersionId = Guid.NewGuid(),
                Reason = "Supersession"
            });
            var objSupersede = Assert.IsType<ObjectResult>(supersedeRes.Result);
            Assert.Equal(403, objSupersede.StatusCode);

            // 5. EvaluateSufficiency in V1 is reserved to Quality Manager (sole operational pilot actor)
            var evalRes = await controller.EvaluateSufficiency(Guid.NewGuid(), new EvaluateEvidenceSufficiencyRequest
            {
                SufficiencyStatus = "Sufficient"
            });
            var objEval = Assert.IsType<ObjectResult>(evalRes.Result);
            Assert.Equal(403, objEval.StatusCode);
        }

        [Fact]
        public async Task EvidenceController_QualityManager_CanExecuteAllOperationalWrites()
        {
            var userId = Guid.NewGuid();
            var controller = CreateEvidenceControllerWithUser("ROLE_QUALITY_MANAGER", userId);

            // 1. CreateDocument -> 201 CreatedAtAction
            var createRes = await controller.CreateDocument(new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = Guid.NewGuid(),
                DocumentCode = "DOC-01",
                Title = "Test Document",
                Category = "Policies"
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createRes.Result);
            Assert.Equal(201, createdResult.StatusCode);

            // 2. UploadVersion -> 200 Ok
            var uploadRes = await controller.UploadVersion(new UploadEvidenceVersionRequest
            {
                AuditId = Guid.NewGuid(),
                EvidenceDocumentId = Guid.NewGuid(),
                RevisionReason = "Initial upload"
            }, CreateDummyFormFile());
            var okUpload = Assert.IsType<OkObjectResult>(uploadRes.Result);
            Assert.Equal(200, okUpload.StatusCode);

            // 3. MapRequirement -> 200 Ok
            var mapRes = await controller.MapRequirement(new CreateEvidenceRequirementMappingRequest
            {
                AuditId = Guid.NewGuid(),
                IsoRequirementId = Guid.NewGuid(),
                EvidenceVersionId = Guid.NewGuid()
            });
            var okMap = Assert.IsType<OkObjectResult>(mapRes.Result);
            Assert.Equal(200, okMap.StatusCode);

            // 4. SupersedeVersion -> 200 Ok
            var supersedeRes = await controller.SupersedeVersion(new SupersedeEvidenceVersionRequest
            {
                OldVersionId = Guid.NewGuid(),
                NewVersionId = Guid.NewGuid(),
                Reason = "Update"
            });
            var okSupersede = Assert.IsType<OkObjectResult>(supersedeRes.Result);
            Assert.Equal(200, okSupersede.StatusCode);

            // 5. RevokeVersion -> 200 Ok
            var revokeRes = await controller.RevokeVersion(new RevokeEvidenceVersionRequest
            {
                VersionId = Guid.NewGuid(),
                Reason = "Correction"
            });
            var okRevoke = Assert.IsType<OkObjectResult>(revokeRes.Result);
            Assert.Equal(200, okRevoke.StatusCode);

            // 6. EvaluateSufficiency -> 200 Ok
            var evalRes = await controller.EvaluateSufficiency(Guid.NewGuid(), new EvaluateEvidenceSufficiencyRequest
            {
                SufficiencyStatus = "Sufficient"
            });
            var okEval = Assert.IsType<OkObjectResult>(evalRes.Result);
            Assert.Equal(200, okEval.StatusCode);
        }

        [Theory]
        [InlineData("ROLE_QUALITY_MANAGER")]
        [InlineData("ROLE_LEAD_AUDITOR")]
        [InlineData("ROLE_QUALITY_OFFICER")]
        public async Task EvidenceController_AuthorizedRoles_RetainReadVisibility(string role)
        {
            var userId = Guid.NewGuid();
            var controller = CreateEvidenceControllerWithUser(role, userId);

            // 1. GetDocuments
            var docsRes = await controller.GetDocuments(null);
            var okDocs = Assert.IsType<OkObjectResult>(docsRes.Result);
            Assert.Equal(200, okDocs.StatusCode);

            // 2. GetDocumentById
            var docRes = await controller.GetDocumentById(Guid.NewGuid());
            var okDoc = Assert.IsType<OkObjectResult>(docRes.Result);
            Assert.Equal(200, okDoc.StatusCode);

            // 3. GetAuditEvidence
            var auditRes = await controller.GetAuditEvidence(Guid.NewGuid());
            var okAudit = Assert.IsType<OkObjectResult>(auditRes.Result);
            Assert.Equal(200, okAudit.StatusCode);

            // 4. DownloadVersion
            var downloadRes = await controller.DownloadVersion(Guid.NewGuid());
            Assert.IsType<FileStreamResult>(downloadRes);
        }

        [Fact]
        public async Task EvidenceController_UnprivilegedRole_RejectedFromReadEndpointsWithForbid()
        {
            var userId = Guid.NewGuid();
            var controller = CreateEvidenceControllerWithUser("ROLE_STUDENT", userId);

            var docsRes = await controller.GetDocuments(null);
            Assert.IsType<ForbidResult>(docsRes.Result);

            var docRes = await controller.GetDocumentById(Guid.NewGuid());
            Assert.IsType<ForbidResult>(docRes.Result);

            var auditRes = await controller.GetAuditEvidence(Guid.NewGuid());
            Assert.IsType<ForbidResult>(auditRes.Result);

            var downloadRes = await controller.DownloadVersion(Guid.NewGuid());
            Assert.IsType<ForbidResult>(downloadRes);
        }

        [Fact]
        public void CapService_UniqueConstraintClassifier_AdversariallyDistinguishesConstraints()
        {
            // 1. Positive Production: Genuine Npgsql.PostgresException with SQLSTATE 23505 and Idempotency Key index
            var pgExIdem = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"idx_cap_events_idempotency\"",
                "ERROR", "ERROR", "23505",
                constraintName: "idx_cap_events_idempotency");
            var dbExPgIdem = new DbUpdateException("Db update failed", pgExIdem);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPgIdem));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, CapService.ClassifyCapUniqueConstraintViolation(dbExPgIdem));

            // 2. Positive Production: Genuine Npgsql.PostgresException with SQLSTATE 23505 and Finding Sequence constraint
            var pgExSeq = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_cap_event_finding_sequence\"",
                "ERROR", "ERROR", "23505",
                constraintName: "uq_cap_event_finding_sequence");
            var dbExPgSeq = new DbUpdateException("Db update failed", pgExSeq);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPgSeq));
            Assert.Equal(CapService.CapUniqueViolationType.FindingSequenceCollision, CapService.ClassifyCapUniqueConstraintViolation(dbExPgSeq));

            // 3. Positive Test Adapter: Simulated exceptions with Data["SqlState"] = "23505" via TestSimulatedCapExceptionAdapter
            var exIdemSim = new DbUpdateException("DB error", new Exception());
            exIdemSim.Data["SqlState"] = "23505";
            exIdemSim.Data["ConstraintName"] = "idx_cap_events_idempotency";
            Assert.True(TestSimulatedCapExceptionAdapter.IsSimulatedPostgreSqlUniqueViolation(exIdemSim));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, TestSimulatedCapExceptionAdapter.ClassifySimulatedUniqueViolation(exIdemSim));

            var exSeqSim = new DbUpdateException("DB error", new Exception());
            exSeqSim.Data["SqlState"] = "23505";
            exSeqSim.Data["ConstraintName"] = "uq_cap_event_finding_sequence";
            Assert.True(TestSimulatedCapExceptionAdapter.IsSimulatedPostgreSqlUniqueViolation(exSeqSim));
            Assert.Equal(CapService.CapUniqueViolationType.FindingSequenceCollision, TestSimulatedCapExceptionAdapter.ClassifySimulatedUniqueViolation(exSeqSim));

            // 4. Negative Production: Exception.Data simulated SQLSTATE is strictly REJECTED by production classifier
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exIdemSim));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exIdemSim));
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exSeqSim));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exSeqSim));

            // 5. Unrelated constraint name (e.g. uq_users_email)
            var pgExOther = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_users_email\"",
                "ERROR", "ERROR", "23505",
                constraintName: "uq_users_email");
            var dbExPgOther = new DbUpdateException("Db update failed", pgExOther);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPgOther));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExPgOther));

            // 6. Unrelated English error without constraint name must NOT match as unique violation
            var exBroadString = new DbUpdateException("duplicate key value violates unique constraint", new Exception("duplicate"));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exBroadString));

            // 7. DEF-02-CORR-13: Constraint name alone WITHOUT SQLSTATE 23505 must NOT be classified
            var exConstraintOnly = new DbUpdateException("DB error", new Exception());
            exConstraintOnly.Data["ConstraintName"] = "idx_cap_events_idempotency";
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exConstraintOnly));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exConstraintOnly));
        }

        [Fact]
        public void CapService_CanonicalPayloadComparison_HandlesOrderDifferencesAndRejectsValueMismatches()
        {
            var areEqualMethod = typeof(CapService).GetMethod("ArePayloadsCanonicallyEqual", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(areEqualMethod);

            // Identical JSON strings
            var json1 = "{\"assignedToUserId\":\"11111111-1111-1111-1111-111111111111\",\"actionPlanDetails\":\"Plan A\"}";
            var json2 = "{\"actionPlanDetails\":\"Plan A\",\"assignedToUserId\":\"11111111-1111-1111-1111-111111111111\"}";
            var resultEqual = (bool)areEqualMethod.Invoke(null, new object[] { json1, json2 })!;
            Assert.True(resultEqual);

            // Mismatched value
            var jsonMismatch = "{\"actionPlanDetails\":\"Plan B\",\"assignedToUserId\":\"11111111-1111-1111-1111-111111111111\"}";
            var resultMismatch = (bool)areEqualMethod.Invoke(null, new object[] { json1, jsonMismatch })!;
            Assert.False(resultMismatch);

            // Extra property
            var jsonExtra = "{\"actionPlanDetails\":\"Plan A\",\"assignedToUserId\":\"11111111-1111-1111-1111-111111111111\",\"extra\":\"val\"}";
            var resultExtra = (bool)areEqualMethod.Invoke(null, new object[] { json1, jsonExtra })!;
            Assert.False(resultExtra);
        }

        // =====================================================================
        // FLASH-03: CAP Replay Semantics, Audit Lifecycle & V1 Pilot Unit Scope
        // =====================================================================

        [Fact]
        public void CapService_IdempotentReplay_PreservesHistoricalEventTransition_EvenAfterSubsequentEventsAdvanceProjection()
        {
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assigneeId = Guid.NewGuid();
            var now = DateTime.UtcNow;

            var event1 = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                Payload = JsonSerializer.Serialize(new { assignedToUserId = assigneeId }),
                OccurredAtUtc = now,
                IdempotencyKey = "key-assign-01"
            };

            var event2 = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 2,
                EventType = CapEventTypes.ActionPlanSubmitted,
                ActorUserId = actorId,
                Payload = JsonSerializer.Serialize(new { actionPlanDetails = "خطة معالجة جذرية معتمدة من مدير الجودة" }),
                OccurredAtUtc = now.AddMinutes(5),
                IdempotencyKey = "key-plan-02"
            };

            var event3 = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 3,
                EventType = CapEventTypes.ActionPlanApproved,
                ActorUserId = actorId,
                Payload = "{}",
                OccurredAtUtc = now.AddMinutes(10),
                IdempotencyKey = "key-approve-03"
            };

            var fullStream = new List<AuditFindingActionEvent> { event1, event2, event3 };

            // 1. Replay sequence 1: Must return (NotAssigned -> Assigned) with assigneeId
            var hist1 = CapService.ReconstructHistoricalEventStateFromEvents(fullStream.Take(1).ToList(), 1);
            Assert.Equal(CapStates.NotAssigned, hist1.PreviousState);
            Assert.Equal(CapStates.Assigned, hist1.CurrentState);
            Assert.Equal(assigneeId, hist1.AssignedToUserId);

            // 2. Replay sequence 2: Must return (Assigned -> PlanSubmitted)
            var hist2 = CapService.ReconstructHistoricalEventStateFromEvents(fullStream.Take(2).ToList(), 2);
            Assert.Equal(CapStates.Assigned, hist2.PreviousState);
            Assert.Equal(CapStates.PlanSubmitted, hist2.CurrentState);
            Assert.Equal(assigneeId, hist2.AssignedToUserId);

            // 3. Replay sequence 3: Must return (PlanSubmitted -> PlanApproved)
            var hist3 = CapService.ReconstructHistoricalEventStateFromEvents(fullStream, 3);
            Assert.Equal(CapStates.PlanSubmitted, hist3.PreviousState);
            Assert.Equal(CapStates.PlanApproved, hist3.CurrentState);
            Assert.Equal(assigneeId, hist3.AssignedToUserId);

            // 4. CRITICAL FLASH-03 / DEF-FLASH-01 Proof:
            // Replaying sequence 1 preserves historical event state (NotAssigned -> Assigned)
            // and is NOT distorted by the latest projection state ("PlanApproved")!
            Assert.NotEqual(hist3.CurrentState, hist1.CurrentState);

            // 5. Sequence Gap Invariant: Missing sequence 2 throws SequenceGapOrOutOfOrder
            var gappedStream = new List<AuditFindingActionEvent> { event1, event3 }; // Seq 1 and Seq 3 without 2
            var exGap = Assert.Throws<CapDomainException>(() =>
                CapService.ReconstructHistoricalEventStateFromEvents(gappedStream, 2));
            Assert.Equal(CapErrorCodes.SequenceGapOrOutOfOrder, exGap.ErrorCode);
            Assert.Equal(409, exGap.HttpStatusCode);

            // 6. Invalid Target Sequence Invariant
            var exZero = Assert.Throws<CapDomainException>(() =>
                CapService.ReconstructHistoricalEventStateFromEvents(fullStream, 0));
            Assert.Equal(CapErrorCodes.SequenceGapOrOutOfOrder, exZero.ErrorCode);

            var exExceed = Assert.Throws<CapDomainException>(() =>
                CapService.ReconstructHistoricalEventStateFromEvents(fullStream, 5));
            Assert.Equal(CapErrorCodes.SequenceGapOrOutOfOrder, exExceed.ErrorCode);
        }

        [Fact]
        public void EvidenceService_AuditLifecycleAndScope_ErrorCodesAreStandardized()
        {
            Assert.Equal("EVIDENCE_AUDIT_CLOSED_EVALUATION_FORBIDDEN", EvidenceErrorCodes.AuditClosedEvaluationForbidden);
            Assert.Equal("EVIDENCE_AUDIT_NOT_IN_EVALUATION_STATE", EvidenceErrorCodes.AuditNotInEvaluationState);
            Assert.Equal("EVIDENCE_SCOPE_VIOLATION", EvidenceErrorCodes.ScopeViolation);
            Assert.Equal("AUDIT_SCOPE_VIOLATION", AuditTransitionErrorCodes.ScopeViolation);

            var exClosed = new EvidenceValidationException(
                EvidenceErrorCodes.AuditClosedEvaluationForbidden,
                "لا يمكن تقييم كفاية الدليل لعملية تدقيق مغلقة.");
            Assert.Equal("EVIDENCE_AUDIT_CLOSED_EVALUATION_FORBIDDEN", exClosed.ErrorCode);

            var exScope = new EvidenceAccessDeniedException(
                EvidenceErrorCodes.ScopeViolation,
                "نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي.");
            Assert.Equal("EVIDENCE_SCOPE_VIOLATION", exScope.ErrorCode);

            var exAuditScope = new AuditScopeException("نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي.");
            Assert.Equal("AUDIT_SCOPE_VIOLATION", exAuditScope.ErrorCode);
        }

        [Fact]
        public async Task AuditsController_ScopeViolation_Returns403Forbidden()
        {
            var fakeAuditService = new FakeAuditServiceForScope();
            var fakeAuthService = new FakeAuthServiceForScope();
            var controller = new AuditsController(fakeAuditService, fakeAuthService);

            var userId = Guid.NewGuid();
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, "ROLE_QUALITY_MANAGER")
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            };

            // 1. CreateAudit with non-HEALTH_CENTER unit throws AuditScopeException -> 403 Forbidden
            var createRes = await controller.CreateAudit(new CreateAuditRequest
            {
                OrganizationalUnitId = Guid.NewGuid(),
                IsoStandardId = Guid.NewGuid(),
                LeadAuditorUserId = Guid.NewGuid(),
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(2),
                ScopeDescription = "IT audit outside pilot"
            });

            var statusObj = Assert.IsType<ObjectResult>(createRes.Result);
            Assert.Equal(403, statusObj.StatusCode);
            var errDto = Assert.IsType<ErrorResponseDto>(statusObj.Value);
            Assert.Equal(AuditTransitionErrorCodes.ScopeViolation, errDto.ErrorCode);

            // 2. TransitionAudit on non-HEALTH_CENTER audit throws TransitionValidationException(ScopeViolation) -> 403 Forbidden
            var transRes = await controller.TransitionAudit(Guid.NewGuid(), new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "Advancing non-pilot audit",
                IdempotencyKey = "key-scope-trans-01"
            });

            var transObj = Assert.IsType<ObjectResult>(transRes.Result);
            Assert.Equal(403, transObj.StatusCode);
            var transErrDto = Assert.IsType<ErrorResponseDto>(transObj.Value);
            Assert.Equal(AuditTransitionErrorCodes.ScopeViolation, transErrDto.ErrorCode);
        }

        [Fact]
        public void InstitutionalGovernance_QualityOfficerEndpoints_PreserveUniversityWideScope()
        {
            var appointMethod = typeof(QualityOfficersController).GetMethod(nameof(QualityOfficersController.AppointOfficer));
            Assert.NotNull(appointMethod);
            var appointAuth = appointMethod.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(appointAuth);
            Assert.Equal("ROLE_QUALITY_MANAGER", appointAuth.Roles);

            var removeMethod = typeof(QualityOfficersController).GetMethod(nameof(QualityOfficersController.RemoveOfficer));
            Assert.NotNull(removeMethod);
            var removeAuth = removeMethod.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(removeAuth);
            Assert.Equal("ROLE_QUALITY_MANAGER", removeAuth.Roles);

            var candidatesMethod = typeof(QualityOfficersController).GetMethod(nameof(QualityOfficersController.GetCandidates));
            Assert.NotNull(candidatesMethod);
            var candidatesAuth = candidatesMethod.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(candidatesAuth);
            Assert.Equal("ROLE_QUALITY_MANAGER", candidatesAuth.Roles);
        }

        private class FakeAuthServiceForScope : IAuthService
        {
            public Task<AuthTokenResponseDto?> AuthenticateUserAsync(LoginRequestDto request) => Task.FromResult<AuthTokenResponseDto?>(null);
            public Task<AuthTokenResponseDto?> AuthenticateDevUserAsync(DevLoginRequestDto request, string? devSecretHeader) => Task.FromResult<AuthTokenResponseDto?>(null);
            public Task<bool> IsUserActiveAsync(Guid userId) => Task.FromResult(true);
            public Task<Guid?> GetActiveOfficerUnitIdAsync(Guid userId) => Task.FromResult<Guid?>(null);
        }

        private class FakeAuditServiceForScope : IAuditService
        {
            public Task<List<AuditItemDto>> GetAuditsAsync(AuditFilterDto? filter = null) => Task.FromResult(new List<AuditItemDto>());
            public Task<AuditDetailDto?> GetAuditByIdAsync(Guid id) => Task.FromResult<AuditDetailDto?>(null);

            public Task<AuditItemDto> CreateAuditAsync(CreateAuditRequest request, Guid currentUserId)
            {
                throw new AuditScopeException("نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي (HEALTH_CENTER).");
            }

            public Task<AuditDetailDto> AssignLeadAuditorAsync(Guid auditId, AssignLeadAuditorRequest request, Guid callerUserId)
            {
                throw new AuditScopeException("نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي (HEALTH_CENTER).");
            }

            public Task<TransitionResult> TransitionAuditAsync(Guid auditId, TransitionAuditRequest request, Guid callerUserId)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.ScopeViolation,
                    "نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي (HEALTH_CENTER).");
            }

            public Task<TransitionResult> ExecuteT04AssessmentToQualityReviewAsync(Guid auditId, TransitionAuditRequest request, Guid callerUserId)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.ScopeViolation,
                    "نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي (HEALTH_CENTER).");
            }

            public Task ValidateT04ScopeCoverageAsync(Guid auditId) => Task.CompletedTask;
            public Task<List<AuditTransitionHistoryDto>> GetAuditTransitionsAsync(Guid auditId) => Task.FromResult(new List<AuditTransitionHistoryDto>());
            public Task<List<AuditFindingItemDto>> GetAuditFindingsAsync(Guid auditId) => Task.FromResult(new List<AuditFindingItemDto>());
            public Task<AuditFindingItemDto> LogAuditFindingAsync(Guid auditId, LogAuditFindingRequest request, Guid callerUserId) => throw new AuditScopeException("V1 Scope");
            public Task<IsoStandardCatalogDto?> GetStandardCatalogAsync(Guid standardId) => Task.FromResult<IsoStandardCatalogDto?>(null);
            public Task<CatalogRatificationDto> RatifyStandardCatalogAsync(Guid standardId, RatifyStandardCatalogRequest request, Guid callerUserId) => throw new AuditScopeException("V1 Scope");
            public Task<AuditScopeDto> GetAuditScopeAsync(Guid auditId) => Task.FromResult(new AuditScopeDto { AuditId = auditId });
            public Task<AuditScopeDto> UpsertAuditScopeClassificationsAsync(Guid auditId, UpsertAuditScopeRequest request, Guid callerUserId) => throw new AuditScopeException("V1 Scope");
            public Task<AuditScopeExemptionDto> AuthorizeScopeExemptionAsync(Guid auditId, AuthorizeScopeExemptionRequest request, Guid callerUserId) => throw new AuditScopeException("V1 Scope");
            public Task<AuditScopeSnapshotDto> RatifyAuditScopeAsync(Guid auditId, RatifyAuditScopeRequest? request, Guid callerUserId) => throw new AuditScopeException("V1 Scope");
        }

        // =====================================================================
        // ARGON-DEF-02: CAP PostgreSQL Transaction-Scoped Advisory Locking
        //               & Database Security Hardening Verification
        // =====================================================================

        private sealed class FakeDbContextTransaction : IDbContextTransaction
        {
            private readonly Action _onCommit;
            private readonly Action _onRollback;
            private readonly Action _onDispose;

            public Guid TransactionId { get; } = Guid.NewGuid();
            public bool IsCommitted { get; private set; }
            public bool IsRolledBack { get; private set; }
            public bool IsDisposed { get; private set; }
            public bool ShouldFailRollback { get; set; }
            public Exception? RollbackException { get; set; }

            public FakeDbContextTransaction(Action onCommit, Action onRollback, Action onDispose)
            {
                _onCommit = onCommit;
                _onRollback = onRollback;
                _onDispose = onDispose;
            }

            public void Commit()
            {
                IsCommitted = true;
                _onCommit();
            }

            public Task CommitAsync(CancellationToken cancellationToken = default)
            {
                Commit();
                return Task.CompletedTask;
            }

            public void Rollback()
            {
                if (ShouldFailRollback)
                {
                    throw RollbackException ?? new InvalidOperationException("Simulated connection drop during transaction rollback");
                }
                IsRolledBack = true;
                _onRollback();
            }

            public Task RollbackAsync(CancellationToken cancellationToken = default)
            {
                Rollback();
                return Task.CompletedTask;
            }

            public void Dispose()
            {
                if (!IsDisposed)
                {
                    IsDisposed = true;
                    _onDispose();
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }

        private sealed class InstrumentedRelationalCapService : CapService
        {
            private readonly bool _isRelational;
            private bool _hasActiveTransaction;

            public List<string> LifecycleTrace { get; } = new();
            public List<long> AcquiredLockKeys { get; } = new();
            public FakeDbContextTransaction? LastCreatedTransaction { get; private set; }

            public InstrumentedRelationalCapService(
                IsoDbContext context,
                bool isRelational,
                bool startWithAmbientTransaction = false)
                : base(context)
            {
                _isRelational = isRelational;
                _hasActiveTransaction = startWithAmbientTransaction;
            }

            protected override bool IsRelationalDatabase() => _isRelational;

            protected override bool HasActiveDatabaseTransaction() => _hasActiveTransaction;

            protected override Task<IDbContextTransaction> BeginDatabaseTransactionAsync(CancellationToken cancellationToken)
            {
                LifecycleTrace.Add("BEGIN_TX");
                _hasActiveTransaction = true;
                LastCreatedTransaction = new FakeDbContextTransaction(
                    onCommit: () => LifecycleTrace.Add("COMMIT_TX"),
                    onRollback: () =>
                    {
                        LifecycleTrace.Add("ROLLBACK_TX");
                        _hasActiveTransaction = false;
                    },
                    onDispose: () =>
                    {
                        LifecycleTrace.Add("DISPOSE_TX");
                        _hasActiveTransaction = false;
                    });
                return Task.FromResult<IDbContextTransaction>(LastCreatedTransaction);
            }

            protected override Task ExecuteAdvisoryXactLockSqlAsync(long lockKey, CancellationToken cancellationToken)
            {
                LifecycleTrace.Add($"PG_ADVISORY_XACT_LOCK:{lockKey}");
                AcquiredLockKeys.Add(lockKey);
                return Task.CompletedTask;
            }

            public Task InvokeAcquireDatabaseLockDirectlyAsync(long lockKey, CancellationToken cancellationToken = default)
                => AcquireDatabaseLockIfRelationalAsync(lockKey, cancellationToken);
        }

        [Fact]
        public async Task CapService_AcquireDatabaseLockIfRelationalAsync_ThrowsInvalidOperationException_WhenRelationalTransactionIsMissing()
        {
            using var context = CreateModelInspectionContext();
            var service = new InstrumentedRelationalCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false);

            var lockKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                Guid.NewGuid());

            // Must NEVER silently skip when relational and no transaction is active!
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.InvokeAcquireDatabaseLockDirectlyAsync(lockKey));

            Assert.Contains("pg_advisory_xact_lock", ex.Message, StringComparison.Ordinal);
            Assert.Empty(service.AcquiredLockKeys);
        }

        [Fact]
        public async Task CapService_AcquireDatabaseLockIfRelationalAsync_ExecutesAdvisoryLock_WhenRelationalTransactionIsActive()
        {
            using var context = CreateModelInspectionContext();
            var service = new InstrumentedRelationalCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true);

            var findingId = Guid.NewGuid();
            var expectedKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);

            await service.InvokeAcquireDatabaseLockDirectlyAsync(expectedKey);

            Assert.Single(service.AcquiredLockKeys);
            Assert.Equal(expectedKey, service.AcquiredLockKeys[0]);
            Assert.Contains($"PG_ADVISORY_XACT_LOCK:{expectedKey}", service.LifecycleTrace);
        }

        [Fact]
        public async Task CapService_RebuildProjectionAsync_EstablishesOwnedTransactionBeforeAcquiringAdvisoryLock_WhenNoAmbientTransactionExists()
        {
            using var context = CreateModelInspectionContext();
            var service = new InstrumentedRelationalCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false);

            var findingId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var expectedKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);

            // RebuildProjectionAsync will begin the transaction, acquire the advisory lock, and then attempt to query _context.AuditFindings
            // (which fails fast because model_inspection_only has no live DB, after BEGIN_TX and PG_ADVISORY_XACT_LOCK have already executed in order).
            await Assert.ThrowsAnyAsync<Exception>(() =>
                service.RebuildProjectionAsync(
                    findingId,
                    auditId,
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // Prove exact deterministic ordering:
            // 1. Transaction opened first ("BEGIN_TX")
            // 2. Advisory lock acquired second ("PG_ADVISORY_XACT_LOCK:<key>") while transaction is active
            // 3. Transaction disposed cleanly without committing on exception ("DISPOSE_TX")
            Assert.Equal(3, service.LifecycleTrace.Count);
            Assert.Equal("BEGIN_TX", service.LifecycleTrace[0]);
            Assert.Equal($"PG_ADVISORY_XACT_LOCK:{expectedKey}", service.LifecycleTrace[1]);
            Assert.Equal("DISPOSE_TX", service.LifecycleTrace[2]);
            Assert.NotNull(service.LastCreatedTransaction);
            Assert.False(service.LastCreatedTransaction!.IsCommitted);
            Assert.True(service.LastCreatedTransaction.IsDisposed);
        }

        [Fact]
        public async Task CapService_RebuildProjectionAsync_ParticipatesInAmbientTransaction_WithoutCreatingNestedTransaction()
        {
            using var context = CreateModelInspectionContext();
            var service = new InstrumentedRelationalCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true);

            var findingId = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var expectedKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);

            await Assert.ThrowsAnyAsync<Exception>(() =>
                service.RebuildProjectionAsync(
                    findingId,
                    auditId,
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // When an ambient transaction already exists, BeginDatabaseTransactionAsync must NOT be called,
            // and PG_ADVISORY_XACT_LOCK must execute directly inside the ambient transaction!
            Assert.Single(service.LifecycleTrace);
            Assert.Equal($"PG_ADVISORY_XACT_LOCK:{expectedKey}", service.LifecycleTrace[0]);
            Assert.Null(service.LastCreatedTransaction);
        }

        [Fact]
        public async Task CapService_SubmitEventAsync_EstablishesOwnedTransactionBeforeAcquiringAdvisoryLock_WhenNoAmbientTransactionExists()
        {
            using var context = CreateModelInspectionContext();
            var service = new InstrumentedRelationalCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false);

            var findingId = Guid.Parse("cccccccc-dddd-eeee-ffff-111111111111");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var expectedKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);

            var request = new SubmitCapEventRequest
            {
                FindingId = findingId,
                AuditId = auditId,
                EventType = CapEventTypes.ActionAssigned,
                AssignedToUserId = Guid.NewGuid(),
                IdempotencyKey = "key-submit-tx-01"
            };

            await Assert.ThrowsAnyAsync<Exception>(() =>
                service.SubmitEventAsync(
                    request,
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // Prove exact deterministic ordering in SubmitEventAsync:
            // 1. Transaction opened first ("BEGIN_TX")
            // 2. Advisory lock acquired second ("PG_ADVISORY_XACT_LOCK:<key>") while transaction is active
            // 3. Transaction disposed cleanly without committing on exception ("DISPOSE_TX")
            Assert.Equal(3, service.LifecycleTrace.Count);
            Assert.Equal("BEGIN_TX", service.LifecycleTrace[0]);
            Assert.Equal($"PG_ADVISORY_XACT_LOCK:{expectedKey}", service.LifecycleTrace[1]);
            Assert.Equal("DISPOSE_TX", service.LifecycleTrace[2]);
            Assert.NotNull(service.LastCreatedTransaction);
            Assert.False(service.LastCreatedTransaction!.IsCommitted);
            Assert.True(service.LastCreatedTransaction.IsDisposed);
        }

        [Fact]
        public async Task CapService_SubmitEventAsync_ParticipatesInAmbientTransaction_WithoutCreatingNestedTransaction()
        {
            using var context = CreateModelInspectionContext();
            var service = new InstrumentedRelationalCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true);

            var findingId = Guid.Parse("dddddddd-eeee-ffff-1111-222222222222");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var expectedKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);

            var request = new SubmitCapEventRequest
            {
                FindingId = findingId,
                AuditId = auditId,
                EventType = CapEventTypes.ActionAssigned,
                AssignedToUserId = Guid.NewGuid(),
                IdempotencyKey = "key-submit-ambient-01"
            };

            await Assert.ThrowsAnyAsync<Exception>(() =>
                service.SubmitEventAsync(
                    request,
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // When an ambient transaction already exists, BeginDatabaseTransactionAsync must NOT be called,
            // and PG_ADVISORY_XACT_LOCK must execute directly inside the ambient transaction!
            Assert.Single(service.LifecycleTrace);
            Assert.Equal($"PG_ADVISORY_XACT_LOCK:{expectedKey}", service.LifecycleTrace[0]);
            Assert.Null(service.LastCreatedTransaction);
        }

        [Fact]
        public async Task CapService_NonRelationalProvider_SkipsRelationalTransactionAndAdvisoryLockCleanly()
        {
            using var context = CreateModelInspectionContext();
            var service = new InstrumentedRelationalCapService(
                context,
                isRelational: false,
                startWithAmbientTransaction: false);

            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();

            await Assert.ThrowsAnyAsync<Exception>(() =>
                service.RebuildProjectionAsync(
                    findingId,
                    auditId,
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Empty(service.LifecycleTrace);
            Assert.Empty(service.AcquiredLockKeys);
            Assert.Null(service.LastCreatedTransaction);
        }

        [Fact]
        public void CapService_SubmitAndRebuild_ShareIdenticalDeterministicFindingLockKey()
        {
            var findingId = Guid.NewGuid();
            var submitKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);
            var rebuildKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                DeterministicLockKeyProvider.NamespaceCapFinding,
                findingId);

            Assert.Equal(submitKey, rebuildKey);
            Assert.NotEqual(0L, submitKey);
        }

        [Fact]
        public void ConsolidatedMigrationSql_ContainsArgonDef02CapDatabaseSecurityHardening()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var sqlPath = Path.Combine(repoRoot, "database", "migrations", "V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql");
            Assert.True(File.Exists(sqlPath), $"Expected migration file at {sqlPath}");

            var sqlContent = File.ReadAllText(sqlPath, Encoding.UTF8);

            // 1. Must pass full lexical validation
            SqlPayloadLexicalScanner.ScanAndValidate(sqlContent);

            // 2. Verify SECURITY DEFINER and explicit search_path hardening
            Assert.Contains("SECURITY DEFINER", sqlContent, StringComparison.Ordinal);
            Assert.Contains("SET search_path = pg_catalog, pg_temp", sqlContent, StringComparison.Ordinal);

            // 3. Verify both event store and projection integrity triggers and functions exist
            Assert.Contains("CREATE OR REPLACE FUNCTION public.fn_enforce_cap_event_store_integrity()", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CREATE TRIGGER trg_enforce_cap_event_store_integrity", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CREATE OR REPLACE FUNCTION public.fn_enforce_cap_projection_integrity()", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CREATE TRIGGER trg_enforce_cap_projection_integrity", sqlContent, StringComparison.Ordinal);
            Assert.Contains("BEFORE INSERT OR UPDATE OR DELETE ON public.audit_finding_action_projections", sqlContent, StringComparison.Ordinal);

            // 4. Verify controlled SECURITY DEFINER entry points for CAP event submission and projection rebuild
            Assert.Contains("CREATE OR REPLACE FUNCTION public.fn_submit_cap_event(", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CREATE OR REPLACE FUNCTION public.fn_rebuild_finding_action_projection(", sqlContent, StringComparison.Ordinal);
            Assert.Contains("PERFORM pg_catalog.pg_advisory_xact_lock(", sqlContent, StringComparison.Ordinal);

            // 5. Verify explicit REVOKE and GRANT privilege hardening for PUBLIC and application roles
            Assert.Contains("REVOKE ALL ON TABLE public.audit_finding_action_events FROM PUBLIC;", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON TABLE public.audit_finding_action_projections FROM PUBLIC;", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON FUNCTION public.fn_submit_cap_event(UUID, UUID, VARCHAR, UUID, VARCHAR, JSONB) FROM PUBLIC;", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON FUNCTION public.fn_rebuild_finding_action_projection(UUID, UUID) FROM PUBLIC;", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE UPDATE, DELETE, TRUNCATE ON TABLE public.audit_finding_action_events FROM", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE DELETE, TRUNCATE ON TABLE public.audit_finding_action_projections FROM", sqlContent, StringComparison.Ordinal);
            Assert.Contains("ARRAY['zu_iso_user', 'zu_iso_test_user']", sqlContent, StringComparison.Ordinal);

            // 6. Verify V1 pilot scope and ROLE_QUALITY_MANAGER enforcement in database trigger
            Assert.Contains("CAP_ORGANIZATIONAL_SCOPE_VIOLATION", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CAP_UNAUTHORIZED_ACTOR", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CAP_DIRECT_BYPASS_REJECTED", sqlContent, StringComparison.Ordinal);

            // 7. Verify ZU-ISO-ARGON-DEF-02-CORRECTION-01 additions
            Assert.Contains("CREATE OR REPLACE FUNCTION public.fn_derive_int64_lock_key(", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CREATE OR REPLACE FUNCTION public.fn_validate_and_compute_cap_transition(", sqlContent, StringComparison.Ordinal);
            Assert.Contains("CAP_UNKNOWN_EVENT_TYPE", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE CREATE ON SCHEMA public FROM PUBLIC;", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON FUNCTION public.fn_derive_int64_lock_key(INT, UUID) FROM PUBLIC;", sqlContent, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL ON FUNCTION public.fn_validate_and_compute_cap_transition(VARCHAR, UUID, VARCHAR, JSONB, BOOLEAN) FROM PUBLIC;", sqlContent, StringComparison.Ordinal);
        }

        // =====================================================================
        // ZU-ISO-ARGON-DEF-02-CORRECTION-01:
        //   DEF-02-CORR-01: Owned vs. Ambient Relational Transaction 23505 Recovery
        //   DEF-02-CORR-02: Unified SHA-256 Deterministic Lock-Key Derivation
        //   DEF-02-CORR-03: Complete Projection Integrity (All 6 Security Fields)
        //   DEF-02-CORR-04: Reject Unknown Event Types at Database Boundary
        //   DEF-02-CORR-05: C# / SQL State-Machine & Payload Validation Parity
        // =====================================================================

        /// <summary>
        /// Exact C# reference emulation of PostgreSQL's `public.fn_derive_int64_lock_key(p_lock_namespace INT, p_entity_id UUID)`:
        /// 1. `v_ns_hex := pg_catalog.lpad(pg_catalog.to_hex((p_lock_namespace::bigint) & 4294967295), 8, '0');`
        /// 2. `v_uuid_hex := pg_catalog.replace(p_entity_id::text, '-', '');`
        /// 3. `v_input := pg_catalog.decode(v_ns_hex || v_uuid_hex, 'hex');`
        /// 4. `v_digest := pg_catalog.sha256(v_input);`
        /// 5. `v_first8_hex := pg_catalog.substr(pg_catalog.encode(v_digest, 'hex'), 1, 16);`
        /// 6. `RETURN ('x' || v_first8_hex)::bit(64)::bigint;`
        /// </summary>
        private static (string InputHex, string DigestHex, long LockKey) EmulatePostgresqlFnDeriveInt64LockKey(int lockNamespace, Guid entityId)
        {
            long nsUnsigned32 = ((long)lockNamespace) & 4294967295L;
            string nsHex = nsUnsigned32.ToString("x8");
            string uuidHex = entityId.ToString("D").Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();
            string inputHex = nsHex + uuidHex;

            byte[] inputBytes = Convert.FromHexString(inputHex);
            byte[] digestBytes = System.Security.Cryptography.SHA256.HashData(inputBytes);
            string digestHex = Convert.ToHexString(digestBytes).ToLowerInvariant();

            string first8Hex = digestHex.Substring(0, 16);
            ulong unsigned64 = Convert.ToUInt64(first8Hex, 16);
            long signed64 = unchecked((long)unsigned64);

            return (inputHex, digestHex, signed64);
        }

        [Fact]
        public void Def02Corr02_DeterministicLockKey_FixedVectorsMatchExactCanonicalInputDigestAndBigEndianInt64BetweenCSharpAndPostgresql()
        {
            // Fixed Test Vector 1
            var id1 = Guid.Parse("11111111-2222-3333-4444-555555555555");
            // Fixed Test Vector 2
            var id2 = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
            // Fixed Test Vector 3 (asymmetric hex nibbles across all 16 bytes to catch any mixed-endian / little-endian UUID bug)
            var id3 = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");

            var vectors = new (Guid EntityId, string ExpectedInputHex, long ExpectedKey)[]
            {
                (id1, "1001000111111111222233334444555555555555", -8064384110855110924L),
                (id2, "10010001aaaaaaaabbbbccccddddeeeeeeeeeeee", -2320987625352059142L),
                (id3, "100100010123456789abcdef0123456789abcdef", 6743235059296401531L)
            };

            Span<byte> canonicalInput = stackalloc byte[20];
            foreach (var (entityId, expectedInputHex, _) in vectors)
            {
                // 1. Verify exact 20-byte canonical input buffer produced by C#
                DeterministicLockKeyProvider.WriteCanonicalInputBytes(
                    DeterministicLockKeyProvider.NamespaceCapFinding,
                    entityId,
                    canonicalInput);
                string csharpInputHex = Convert.ToHexString(canonicalInput).ToLowerInvariant();
                Assert.Equal(expectedInputHex, csharpInputHex);

                // 2. Compare C# DeriveInt64LockKey against PostgreSQL fn_derive_int64_lock_key emulation
                long csharpKey = DeterministicLockKeyProvider.DeriveInt64LockKey(
                    DeterministicLockKeyProvider.NamespaceCapFinding,
                    entityId);
                var pgEmulated = EmulatePostgresqlFnDeriveInt64LockKey(
                    DeterministicLockKeyProvider.NamespaceCapFinding,
                    entityId);

                Assert.Equal(expectedInputHex, pgEmulated.InputHex);
                Assert.Equal(pgEmulated.LockKey, csharpKey);
            }
        }

        public static class TestSimulatedCapExceptionAdapter
        {
            public static bool IsSimulatedPostgreSqlUniqueViolation(DbUpdateException ex)
            {
                if (ex == null) return false;

                // If genuine Npgsql.PostgresException, production classifier handles it directly
                if (CapService.IsPostgreSqlUniqueViolation(ex)) return true;

                // Explicit test simulation seam: inspection of test-only simulated metadata
                var simSqlState = (ex.Data["SimulatedSqlState"] as string)
                    ?? (ex.Data["SqlState"] as string)
                    ?? (ex.InnerException?.Data["SimulatedSqlState"] as string)
                    ?? (ex.InnerException?.Data["SqlState"] as string);

                return string.Equals(simSqlState, "23505", StringComparison.OrdinalIgnoreCase);
            }

            public static CapService.CapUniqueViolationType ClassifySimulatedUniqueViolation(DbUpdateException ex)
            {
                if (ex == null) return CapService.CapUniqueViolationType.None;

                // If genuine Npgsql.PostgresException, production classifier handles it directly
                var prodClassification = CapService.ClassifyCapUniqueConstraintViolation(ex);
                if (prodClassification != CapService.CapUniqueViolationType.None) return prodClassification;

                // Explicit test simulation seam: requires verified simulated SQLSTATE 23505
                if (!IsSimulatedPostgreSqlUniqueViolation(ex)) return CapService.CapUniqueViolationType.None;

                var simConstraint = (ex.Data["ConstraintName"] as string)
                    ?? (ex.InnerException?.Data["ConstraintName"] as string);

                if (string.IsNullOrEmpty(simConstraint)) return CapService.CapUniqueViolationType.None;

                if (string.Equals(simConstraint, "idx_cap_events_idempotency", StringComparison.Ordinal))
                {
                    return CapService.CapUniqueViolationType.IdempotencyKeyConflict;
                }

                if (string.Equals(simConstraint, "uq_cap_event_finding_sequence", StringComparison.Ordinal))
                {
                    return CapService.CapUniqueViolationType.FindingSequenceCollision;
                }

                return CapService.CapUniqueViolationType.None;
            }
        }

        private class SimulatedConflictCapService : CapService
        {
            private readonly bool _isRelational;
            private bool _hasActiveTransaction;
            private bool _isTransactionAborted;
            private readonly Func<Exception?> _persistBehavior;
            private readonly AuditFinding? _finding;
            private readonly List<AuditFindingActionEvent> _existingEvents;
            private readonly AuditFindingActionEvent? _winningConcurrentEvent;
            private readonly List<AuditFindingActionEvent> _postWinStreamUpToTarget;
            private readonly AuditFindingActionProjection? _existingProjection;
            private readonly EvidenceVersion? _evidenceVersion;

            public List<string> LifecycleTrace { get; } = new();
            public FakeDbContextTransaction? LastOwnedTransaction { get; private set; }
            public int PostFailureQueryCount { get; private set; }
            public bool ShouldFailRollback { get; set; }
            public Exception? RollbackException { get; set; }
            public bool ShouldFailCleanup { get; set; }
            public Exception? CleanupException { get; set; }

            public SimulatedConflictCapService(
                IsoDbContext context,
                bool isRelational,
                bool startWithAmbientTransaction,
                Func<Exception?> persistBehavior,
                AuditFinding? finding,
                List<AuditFindingActionEvent>? existingEvents = null,
                AuditFindingActionEvent? winningConcurrentEvent = null,
                List<AuditFindingActionEvent>? postWinStreamUpToTarget = null,
                AuditFindingActionProjection? existingProjection = null,
                EvidenceVersion? evidenceVersion = null)
                : base(context)
            {
                _isRelational = isRelational;
                _hasActiveTransaction = startWithAmbientTransaction;
                _persistBehavior = persistBehavior;
                _finding = finding;
                _existingEvents = existingEvents ?? new List<AuditFindingActionEvent>();
                _winningConcurrentEvent = winningConcurrentEvent;
                _postWinStreamUpToTarget = postWinStreamUpToTarget ?? new List<AuditFindingActionEvent>();
                _existingProjection = existingProjection;
                _evidenceVersion = evidenceVersion;
            }

            protected override bool IsRelationalDatabase() => _isRelational;

            protected override bool HasActiveDatabaseTransaction() => _hasActiveTransaction;

            protected override Task<IDbContextTransaction> BeginDatabaseTransactionAsync(CancellationToken cancellationToken)
            {
                LifecycleTrace.Add("BEGIN_TX");
                _hasActiveTransaction = true;
                _isTransactionAborted = false;
                LastOwnedTransaction = new FakeDbContextTransaction(
                    onCommit: () =>
                    {
                        if (_isTransactionAborted)
                            throw new InvalidOperationException("25P02: current transaction is aborted, commands ignored until end of transaction block");
                        LifecycleTrace.Add("COMMIT_TX");
                    },
                    onRollback: () =>
                    {
                        LifecycleTrace.Add("ROLLBACK_TX");
                        _hasActiveTransaction = false;
                        _isTransactionAborted = false;
                    },
                    onDispose: () =>
                    {
                        LifecycleTrace.Add("DISPOSE_TX");
                        _hasActiveTransaction = false;
                        _isTransactionAborted = false;
                    })
                {
                    ShouldFailRollback = ShouldFailRollback,
                    RollbackException = RollbackException
                };
                return Task.FromResult<IDbContextTransaction>(LastOwnedTransaction);
            }

            protected override Task ExecuteAdvisoryXactLockSqlAsync(long lockKey, CancellationToken cancellationToken)
            {
                if (_isTransactionAborted)
                    throw new InvalidOperationException("25P02: current transaction is aborted, commands ignored until end of transaction block");
                LifecycleTrace.Add($"PG_ADVISORY_XACT_LOCK:{lockKey}");
                return Task.CompletedTask;
            }

            protected override Task<int> PersistChangesAsync(CancellationToken cancellationToken)
            {
                LifecycleTrace.Add("PERSIST_CHANGES");
                var ex = _persistBehavior();
                if (ex != null)
                {
                    if (_isRelational && _hasActiveTransaction)
                    {
                        // Simulate PostgreSQL entering SQLSTATE 25P02 aborted transaction state upon constraint violation
                        _isTransactionAborted = true;
                        LifecycleTrace.Add("PG_TX_ENTERED_25P02_ABORTED_STATE");
                    }
                    throw ex;
                }
                return Task.FromResult(1);
            }

            private void EnsureTransactionNotAbortedOnQuery(string operationName)
            {
                if (_isTransactionAborted)
                {
                    PostFailureQueryCount++;
                    LifecycleTrace.Add($"ILLEGAL_QUERY_ON_ABORTED_TX:{operationName}");
                    throw new InvalidOperationException($"25P02: current transaction is aborted during {operationName}");
                }
            }

            protected override Task<AuditFindingActionEvent?> FindEventByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(FindEventByIdempotencyKeyAsync));
                LifecycleTrace.Add($"FIND_BY_IDEMPOTENCY_KEY:{idempotencyKey}");
                if (_isTransactionAborted == false && LastOwnedTransaction?.IsRolledBack == true && _winningConcurrentEvent != null)
                {
                    return Task.FromResult<AuditFindingActionEvent?>(_winningConcurrentEvent);
                }

                var preExisting = _existingEvents.FirstOrDefault(e => e.IdempotencyKey == idempotencyKey);
                return Task.FromResult(preExisting);
            }

            protected override Task<List<AuditFindingActionEvent>> LoadEventsUpToSequenceAsync(Guid findingId, int targetSequenceNumber, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(LoadEventsUpToSequenceAsync));
                LifecycleTrace.Add($"LOAD_EVENTS_UP_TO_SEQ:{targetSequenceNumber}");
                return Task.FromResult(_postWinStreamUpToTarget.Where(e => e.SequenceNumber <= targetSequenceNumber).OrderBy(e => e.SequenceNumber).ToList());
            }

            protected override Task<User?> FindActiveUserAsync(Guid userId, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(FindActiveUserAsync));
                return Task.FromResult<User?>(new User { Id = userId, IsActive = true, Username = "qm" });
            }

            protected override Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(IsActiveUserAsync));
                return Task.FromResult(true);
            }

            protected override Task<AuditFinding?> LoadFindingWithUnitAsync(Guid findingId, bool asNoTracking, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(LoadFindingWithUnitAsync));
                return Task.FromResult(_finding);
            }

            protected override Task<List<AuditFindingActionEvent>> LoadFindingEventsAsync(Guid findingId, bool asNoTracking, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(LoadFindingEventsAsync));
                return Task.FromResult(_existingEvents.OrderBy(e => e.SequenceNumber).ToList());
            }

            protected override Task<AuditFindingActionProjection?> LoadProjectionAsync(Guid findingId, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(LoadProjectionAsync));
                return Task.FromResult(_existingProjection);
            }

            protected override Task<EvidenceVersion?> FindEvidenceVersionAsync(Guid evidenceVersionId, CancellationToken cancellationToken)
            {
                EnsureTransactionNotAbortedOnQuery(nameof(FindEvidenceVersionAsync));
                return Task.FromResult(_evidenceVersion);
            }

            protected override bool CheckIsPostgreSqlUniqueViolation(DbUpdateException ex)
            {
                return TestSimulatedCapExceptionAdapter.IsSimulatedPostgreSqlUniqueViolation(ex);
            }

            protected override CapUniqueViolationType CheckCapUniqueConstraintViolation(DbUpdateException ex)
            {
                return TestSimulatedCapExceptionAdapter.ClassifySimulatedUniqueViolation(ex);
            }

            protected override void PerformInvocationFailureCleanup(
                AuditFindingActionEvent? newEvent,
                AuditFindingActionProjection? projection,
                EntityInvocationSnapshot projectionSnapshot,
                AuditFinding? finding,
                EntityInvocationSnapshot findingSnapshot)
            {
                if (ShouldFailCleanup)
                {
                    throw CleanupException ?? new InvalidOperationException("Simulated tracking cleanup failure");
                }
                base.PerformInvocationFailureCleanup(newEvent, projection, projectionSnapshot, finding, findingSnapshot);
            }
        }

        private static AuditFinding CreatePilotHealthCenterFinding(Guid findingId, Guid auditId)
        {
            var unitId = Guid.NewGuid();
            var unit = new OrganizationalUnit
            {
                Id = unitId,
                Code = "HEALTH_CENTER",
                NameAr = "المركز الصحي"
            };
            var audit = new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                OrganizationalUnit = unit
            };
            return new AuditFinding
            {
                Id = findingId,
                AuditId = auditId,
                Audit = audit
            };
        }

        [Fact]
        public async Task Def02Corr01_OwnedTransaction_OnIdempotency23505_RollsBackAbortedTransactionBeforeQueryingAndReturnsHistoricalReplay()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.Parse("11111111-2222-3333-4444-555555555555");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assigneeId = Guid.NewGuid();
            var idempotencyKey = "idem-owned-tx-race-01";
            var winningPayload = JsonSerializer.Serialize(new { assignedToUserId = assigneeId });

            var winningEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                Payload = winningPayload,
                OccurredAtUtc = DateTime.UtcNow,
                IdempotencyKey = idempotencyKey
            };

            // Simulate that after event 1 won, event 2 (ActionPlanSubmitted) also occurred before our replay recovery query runs,
            // proving that historical state (NotAssigned -> Assigned) is reconstructed cleanly after ROLLBACK_TX!
            var subsequentEvent2 = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 2,
                EventType = CapEventTypes.ActionPlanSubmitted,
                ActorUserId = actorId,
                Payload = JsonSerializer.Serialize(new { actionPlanDetails = "Plan submitted" }),
                OccurredAtUtc = DateTime.UtcNow.AddSeconds(5),
                IdempotencyKey = "idem-owned-tx-seq-02"
            };

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId),
                existingEvents: new List<AuditFindingActionEvent>(),
                winningConcurrentEvent: winningEvent,
                postWinStreamUpToTarget: new List<AuditFindingActionEvent> { winningEvent, subsequentEvent2 });

            var response = await service.SubmitEventAsync(
                new SubmitCapEventRequest
                {
                    FindingId = findingId,
                    AuditId = auditId,
                    EventType = CapEventTypes.ActionAssigned,
                    AssignedToUserId = assigneeId,
                    IdempotencyKey = idempotencyKey
                },
                actorId,
                new[] { "ROLE_QUALITY_MANAGER" });

            // 1. Must never query on an aborted transaction (PostFailureQueryCount == 0)
            Assert.Equal(0, service.PostFailureQueryCount);

            // 2. Verify ROLLBACK_TX happened BEFORE the post-failure FIND_BY_IDEMPOTENCY_KEY and LOAD_EVENTS_UP_TO_SEQ queries
            int abortIdx = service.LifecycleTrace.IndexOf("PG_TX_ENTERED_25P02_ABORTED_STATE");
            int rollbackIdx = service.LifecycleTrace.IndexOf("ROLLBACK_TX");
            int recoveryQueryIdx = service.LifecycleTrace.LastIndexOf($"FIND_BY_IDEMPOTENCY_KEY:{idempotencyKey}");
            int loadSeqIdx = service.LifecycleTrace.IndexOf("LOAD_EVENTS_UP_TO_SEQ:1");

            Assert.True(abortIdx >= 0);
            Assert.True(rollbackIdx > abortIdx, "ROLLBACK_TX must execute immediately after 23505 before any recovery SELECT.");
            Assert.True(recoveryQueryIdx > rollbackIdx, "Recovery query must execute only after ROLLBACK_TX has cleared the 25P02 aborted state.");
            Assert.True(loadSeqIdx > recoveryQueryIdx);

            // 3. Response must be an authentic historical idempotent replay
            Assert.True(response.IsIdempotentReplay);
            Assert.Equal(winningEvent.Id, response.EventId);
            Assert.Equal(1, response.SequenceNumber);
            Assert.Equal(CapStates.NotAssigned, response.PreviousState);
            Assert.Equal(CapStates.Assigned, response.CurrentState);
            Assert.Equal(assigneeId, response.AssignedToUserId);
        }

        [Fact]
        public async Task Def02Corr01_OwnedTransaction_OnIdempotency23505WithMismatchedPayload_RollsBackAndThrowsIdempotencyConflict409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.Parse("22222222-3333-4444-5555-666666666666");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var winningAssignee = Guid.NewGuid();
            var conflictingAssignee = Guid.NewGuid();
            var idempotencyKey = "idem-owned-conflict-01";

            var winningEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                Payload = JsonSerializer.Serialize(new { assignedToUserId = winningAssignee }),
                OccurredAtUtc = DateTime.UtcNow,
                IdempotencyKey = idempotencyKey
            };

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId),
                existingEvents: new List<AuditFindingActionEvent>(),
                winningConcurrentEvent: winningEvent,
                postWinStreamUpToTarget: new List<AuditFindingActionEvent> { winningEvent });

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = conflictingAssignee,
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.IdempotencyConflict, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.Equal(0, service.PostFailureQueryCount);
            Assert.NotNull(service.LastOwnedTransaction);
            Assert.True(service.LastOwnedTransaction!.IsRolledBack);
        }

        [Fact]
        public async Task Def02Corr01_AmbientCallerOwnedTransaction_OnIdempotency23505_NeverRollsBackCallerTxNeverQueriesAbortedTxAndThrowsAmbientTransactionAborted409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.Parse("33333333-4444-5555-6666-777777777777");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assigneeId = Guid.NewGuid();
            var idempotencyKey = "idem-ambient-tx-abort-01";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true, // Caller owns the ambient transaction!
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = assigneeId,
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Must fail deterministically with CAP_AMBIENT_TRANSACTION_ABORTED (409) and preserve inner DbUpdateException
            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.IsType<DbUpdateException>(ex.InnerException);

            // 2. Must NEVER have created or rolled back an owned transaction
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("BEGIN_TX", service.LifecycleTrace);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);

            // 3. Must NEVER execute a post-failure query on the aborted ambient transaction
            Assert.Equal(0, service.PostFailureQueryCount);
            int abortIdx = service.LifecycleTrace.IndexOf("PG_TX_ENTERED_25P02_ABORTED_STATE");
            Assert.True(abortIdx >= 0);
            Assert.Equal(abortIdx, service.LifecycleTrace.Count - 1); // Nothing executed after entering 25P02 state!
        }

        [Fact]
        public async Task Def02Corr01_FindingSequenceCollision23505_RollsBackOwnedTransactionAndThrowsSequenceGapOrOutOfOrder409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.Parse("44444444-5555-6666-7777-888888888888");
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "uq_cap_event_finding_sequence";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = "idem-seq-collision-01"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.SequenceGapOrOutOfOrder, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.NotNull(service.LastOwnedTransaction);
            Assert.True(service.LastOwnedTransaction!.IsRolledBack);
            Assert.Equal(0, service.PostFailureQueryCount);
        }

        [Fact]
        public void Def02Corr03_ValidateProjectionAgainstEventStream_EnforcesEverySecurityRelevantField()
        {
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assignee1 = Guid.NewGuid();
            var assignee2 = Guid.NewGuid();
            var now = DateTime.UtcNow;

            // 1. Valid zero-event projection
            var zeroProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.NotAssigned,
                AssignedToUserId = null,
                LatestSequenceNumber = 0,
                LastEventId = null,
                UpdatedAtUtc = now
            };
            CapService.ValidateProjectionAgainstEventStream(zeroProjection, findingId, auditId, Array.Empty<AuditFindingActionEvent>());

            // 2. Invalid zero-event projection with forged assignee
            var forgedZeroAssignee = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.NotAssigned,
                AssignedToUserId = assignee1,
                LatestSequenceNumber = 0,
                LastEventId = null,
                UpdatedAtUtc = now
            };
            var exZeroAssignee = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedZeroAssignee, findingId, auditId, Array.Empty<AuditFindingActionEvent>()));
            Assert.Equal(CapErrorCodes.DirectBypassRejected, exZeroAssignee.ErrorCode);

            // 3. Build a 2-event stream: ActionAssigned(assignee1) -> ActionPlanSubmitted
            var ev1 = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                Payload = JsonSerializer.Serialize(new { assignedToUserId = assignee1 }),
                OccurredAtUtc = now,
                IdempotencyKey = "k1"
            };
            var ev2 = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 2,
                EventType = CapEventTypes.ActionPlanSubmitted,
                ActorUserId = actorId,
                Payload = JsonSerializer.Serialize(new { actionPlanDetails = "Detailed plan" }),
                OccurredAtUtc = now.AddMinutes(1),
                IdempotencyKey = "k2"
            };
            var stream = new[] { ev1, ev2 };

            // Valid projection matching stream 1..2
            var validProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.PlanSubmitted,
                AssignedToUserId = assignee1,
                LatestSequenceNumber = 2,
                LastEventId = ev2.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            CapService.ValidateProjectionAgainstEventStream(validProjection, findingId, auditId, stream);

            // 4. Forged assigned_to_user_id (changed to assignee2 while keeping state/sequence/last_event_id untouched) -> REJECTED!
            var forgedAssignee = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.PlanSubmitted,
                AssignedToUserId = assignee2,
                LatestSequenceNumber = 2,
                LastEventId = ev2.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            var exAssignee = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedAssignee, findingId, auditId, stream));
            Assert.Equal(CapErrorCodes.DirectBypassRejected, exAssignee.ErrorCode);

            // 5. Forged assigned_to_user_id (cleared to null) -> REJECTED!
            var forgedNullAssignee = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.PlanSubmitted,
                AssignedToUserId = null,
                LatestSequenceNumber = 2,
                LastEventId = ev2.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            var exNullAssignee = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedNullAssignee, findingId, auditId, stream));
            Assert.Equal(CapErrorCodes.DirectBypassRejected, exNullAssignee.ErrorCode);

            // 6. Forged current_action_state (e.g., Closed while last_event_id is ev2) -> REJECTED!
            var forgedState = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.Closed,
                AssignedToUserId = assignee1,
                LatestSequenceNumber = 2,
                LastEventId = ev2.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            var exState = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedState, findingId, auditId, stream));
            Assert.Equal(CapErrorCodes.DirectBypassRejected, exState.ErrorCode);

            // 7. Forged latest_sequence_number -> REJECTED!
            var forgedSeq = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.PlanSubmitted,
                AssignedToUserId = assignee1,
                LatestSequenceNumber = 1,
                LastEventId = ev2.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            var exSeq = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedSeq, findingId, auditId, stream));
            Assert.Equal(CapErrorCodes.DirectBypassRejected, exSeq.ErrorCode);

            // 8. Forged last_event_id -> REJECTED!
            var forgedEventId = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.PlanSubmitted,
                AssignedToUserId = assignee1,
                LatestSequenceNumber = 2,
                LastEventId = ev1.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            var exEventId = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedEventId, findingId, auditId, stream));
            Assert.Equal(CapErrorCodes.DirectBypassRejected, exEventId.ErrorCode);

            // 9. Forged audit_id -> REJECTED!
            var forgedAuditId = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = Guid.NewGuid(),
                CurrentActionState = CapStates.PlanSubmitted,
                AssignedToUserId = assignee1,
                LatestSequenceNumber = 2,
                LastEventId = ev2.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            var exAuditId = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedAuditId, findingId, auditId, stream));
            Assert.Equal(CapErrorCodes.AuditMismatch, exAuditId.ErrorCode);

            // 10. Forged finding_id -> REJECTED!
            var forgedFindingId = new AuditFindingActionProjection
            {
                FindingId = Guid.NewGuid(),
                AuditId = auditId,
                CurrentActionState = CapStates.PlanSubmitted,
                AssignedToUserId = assignee1,
                LatestSequenceNumber = 2,
                LastEventId = ev2.Id,
                UpdatedAtUtc = now.AddMinutes(1)
            };
            var exFindingId = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateProjectionAgainstEventStream(forgedFindingId, findingId, auditId, stream));
            Assert.Equal(CapErrorCodes.FindingNotFound, exFindingId.ErrorCode);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("UnknownEvent")]
        [InlineData("ForceCloseFinding")]
        [InlineData("ACTIONASSIGNED")]
        [InlineData("action_assigned")]
        public void Def02Corr04_And_Corr05_UnknownOrMalformedEventTypes_AreStrictlyRejectedInNormalAndRebuildModes(string? badEventType)
        {
            var assigneeId = Guid.NewGuid();
            using var doc = JsonDocument.Parse("{}");

            // Normal mode (isRebuild: false) -> CapErrorCodes.UnknownEventType (422)
            var exNormal = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(
                    CapStates.NotAssigned,
                    assigneeId,
                    badEventType!,
                    doc.RootElement,
                    isRebuild: false));
            Assert.Equal(CapErrorCodes.UnknownEventType, exNormal.ErrorCode);
            Assert.Equal(422, exNormal.HttpStatusCode);

            // Rebuild mode (isRebuild: true) -> CapErrorCodes.CorruptedHistoricalEvent (422)
            var exRebuild = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(
                    CapStates.NotAssigned,
                    assigneeId,
                    badEventType!,
                    doc.RootElement,
                    isRebuild: true));
            Assert.Equal(CapErrorCodes.CorruptedHistoricalEvent, exRebuild.ErrorCode);
            Assert.Equal(422, exRebuild.HttpStatusCode);
        }

        [Fact]
        public void Def02Corr05_StateMachineParityMatrix_EnforcesExactTransitionAndPayloadRulesAcrossAllSevenEventTypes()
        {
            var assignee1 = Guid.NewGuid();
            var assignee2 = Guid.NewGuid();
            var evidenceVerId = Guid.NewGuid();

            string assignPayload = JsonSerializer.Serialize(new { assignedToUserId = assignee2 });
            string planPayload = JsonSerializer.Serialize(new { actionPlanDetails = "Root cause analysis and corrective steps" });
            string rejectPlanPayload = JsonSerializer.Serialize(new { reviewNotes = "Insufficient root cause depth" });
            string approvePlanPayload = "{}";
            string submitEvPayload = JsonSerializer.Serialize(new { evidenceVersionId = evidenceVerId });
            string rejectEvPayload = JsonSerializer.Serialize(new { reviewNotes = "Evidence signature missing" });
            string closePayload = "{}";

            var allStates = new[]
            {
                CapStates.NotAssigned,
                CapStates.Assigned,
                CapStates.PlanSubmitted,
                CapStates.PlanRejected,
                CapStates.PlanApproved,
                CapStates.EvidenceSubmitted,
                CapStates.EvidenceRejected,
                CapStates.Closed
            };

            // 1. ActionAssigned: legal ONLY from NotAssigned (in both C# and SQL fn_validate_and_compute_cap_transition)
            foreach (var sourceState in allStates)
            {
                using var doc = JsonDocument.Parse(assignPayload);
                if (sourceState == CapStates.NotAssigned)
                {
                    var (nextState, nextAssignee) = CapService.ValidateAndComputeTransition(
                        sourceState, assignee1, CapEventTypes.ActionAssigned, doc.RootElement, isRebuild: false);
                    Assert.Equal(CapStates.Assigned, nextState);
                    Assert.Equal(assignee2, nextAssignee);
                }
                else
                {
                    var ex = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, assignee1, CapEventTypes.ActionAssigned, doc.RootElement, isRebuild: false));
                    Assert.Equal(CapErrorCodes.IllegalStateTransition, ex.ErrorCode);
                }
            }

            // 2. ActionPlanSubmitted: legal from Assigned, PlanRejected (requires non-null currentAssignee + actionPlanDetails)
            var legalForPlanSubmit = new HashSet<string> { CapStates.Assigned, CapStates.PlanRejected };
            foreach (var sourceState in allStates)
            {
                using var doc = JsonDocument.Parse(planPayload);
                if (legalForPlanSubmit.Contains(sourceState))
                {
                    var (nextState, nextAssignee) = CapService.ValidateAndComputeTransition(
                        sourceState, assignee1, CapEventTypes.ActionPlanSubmitted, doc.RootElement, isRebuild: false);
                    Assert.Equal(CapStates.PlanSubmitted, nextState);
                    Assert.Equal(assignee1, nextAssignee);

                    // Missing currentAssignee in rebuild mode must fail with CorruptedHistoricalEvent
                    var exNoAssignee = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, null, CapEventTypes.ActionPlanSubmitted, doc.RootElement, isRebuild: true));
                    Assert.Equal(CapErrorCodes.CorruptedHistoricalEvent, exNoAssignee.ErrorCode);
                }
                else
                {
                    var ex = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, assignee1, CapEventTypes.ActionPlanSubmitted, doc.RootElement, isRebuild: false));
                    Assert.Equal(CapErrorCodes.IllegalStateTransition, ex.ErrorCode);
                }
            }

            // 3. ActionPlanRejected: legal ONLY from PlanSubmitted (requires reviewNotes)
            foreach (var sourceState in allStates)
            {
                using var doc = JsonDocument.Parse(rejectPlanPayload);
                if (sourceState == CapStates.PlanSubmitted)
                {
                    var (nextState, nextAssignee) = CapService.ValidateAndComputeTransition(
                        sourceState, assignee1, CapEventTypes.ActionPlanRejected, doc.RootElement, isRebuild: false);
                    Assert.Equal(CapStates.PlanRejected, nextState);
                    Assert.Equal(assignee1, nextAssignee);
                }
                else
                {
                    var ex = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, assignee1, CapEventTypes.ActionPlanRejected, doc.RootElement, isRebuild: false));
                    Assert.Equal(CapErrorCodes.IllegalStateTransition, ex.ErrorCode);
                }
            }

            // 4. ActionPlanApproved: legal ONLY from PlanSubmitted
            foreach (var sourceState in allStates)
            {
                using var doc = JsonDocument.Parse(approvePlanPayload);
                if (sourceState == CapStates.PlanSubmitted)
                {
                    var (nextState, nextAssignee) = CapService.ValidateAndComputeTransition(
                        sourceState, assignee1, CapEventTypes.ActionPlanApproved, doc.RootElement, isRebuild: false);
                    Assert.Equal(CapStates.PlanApproved, nextState);
                    Assert.Equal(assignee1, nextAssignee);
                }
                else
                {
                    var ex = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, assignee1, CapEventTypes.ActionPlanApproved, doc.RootElement, isRebuild: false));
                    Assert.Equal(CapErrorCodes.IllegalStateTransition, ex.ErrorCode);
                }
            }

            // 5. VerificationEvidenceSubmitted: legal from PlanApproved, EvidenceRejected (requires evidenceVersionId)
            var legalForVerSubmit = new HashSet<string> { CapStates.PlanApproved, CapStates.EvidenceRejected };
            foreach (var sourceState in allStates)
            {
                using var doc = JsonDocument.Parse(submitEvPayload);
                if (legalForVerSubmit.Contains(sourceState))
                {
                    var (nextState, nextAssignee) = CapService.ValidateAndComputeTransition(
                        sourceState, assignee1, CapEventTypes.VerificationEvidenceSubmitted, doc.RootElement, isRebuild: false);
                    Assert.Equal(CapStates.EvidenceSubmitted, nextState);
                    Assert.Equal(assignee1, nextAssignee);
                }
                else
                {
                    var ex = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, assignee1, CapEventTypes.VerificationEvidenceSubmitted, doc.RootElement, isRebuild: false));
                    Assert.Equal(CapErrorCodes.IllegalStateTransition, ex.ErrorCode);
                }
            }

            // 6. VerificationEvidenceRejected: legal ONLY from EvidenceSubmitted (requires reviewNotes)
            foreach (var sourceState in allStates)
            {
                using var doc = JsonDocument.Parse(rejectEvPayload);
                if (sourceState == CapStates.EvidenceSubmitted)
                {
                    var (nextState, nextAssignee) = CapService.ValidateAndComputeTransition(
                        sourceState, assignee1, CapEventTypes.VerificationEvidenceRejected, doc.RootElement, isRebuild: false);
                    Assert.Equal(CapStates.EvidenceRejected, nextState);
                    Assert.Equal(assignee1, nextAssignee);
                }
                else
                {
                    var ex = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, assignee1, CapEventTypes.VerificationEvidenceRejected, doc.RootElement, isRebuild: false));
                    Assert.Equal(CapErrorCodes.IllegalStateTransition, ex.ErrorCode);
                }
            }

            // 7. ActionVerifiedAndClosed: legal ONLY from EvidenceSubmitted
            foreach (var sourceState in allStates)
            {
                using var doc = JsonDocument.Parse(closePayload);
                if (sourceState == CapStates.EvidenceSubmitted)
                {
                    var (nextState, nextAssignee) = CapService.ValidateAndComputeTransition(
                        sourceState, assignee1, CapEventTypes.ActionVerifiedAndClosed, doc.RootElement, isRebuild: false);
                    Assert.Equal(CapStates.Closed, nextState);
                    Assert.Equal(assignee1, nextAssignee);
                }
                else
                {
                    var ex = Assert.Throws<CapDomainException>(() =>
                        CapService.ValidateAndComputeTransition(
                            sourceState, assignee1, CapEventTypes.ActionVerifiedAndClosed, doc.RootElement, isRebuild: false));
                    Assert.Equal(CapErrorCodes.IllegalStateTransition, ex.ErrorCode);
                }
            }
        }

        [Theory]
        [InlineData(CapEventTypes.ActionAssigned, CapStates.NotAssigned, "{}")]
        [InlineData(CapEventTypes.ActionAssigned, CapStates.NotAssigned, "{\"assignedToUserId\":\"not-a-uuid\"}")]
        [InlineData(CapEventTypes.ActionAssigned, CapStates.NotAssigned, "{\"assignedToUserId\":\"00000000-0000-0000-0000-000000000000\"}")]
        [InlineData(CapEventTypes.ActionAssigned, CapStates.NotAssigned, "{\"assignedToUserId\":12345}")]
        [InlineData(CapEventTypes.ActionPlanSubmitted, CapStates.Assigned, "{}")]
        [InlineData(CapEventTypes.ActionPlanSubmitted, CapStates.Assigned, "{\"actionPlanDetails\":\"   \"}")]
        [InlineData(CapEventTypes.ActionPlanSubmitted, CapStates.Assigned, "{\"actionPlanDetails\":true}")]
        [InlineData(CapEventTypes.ActionPlanRejected, CapStates.PlanSubmitted, "{}")]
        [InlineData(CapEventTypes.ActionPlanRejected, CapStates.PlanSubmitted, "{\"reviewNotes\":\"\"}")]
        [InlineData(CapEventTypes.VerificationEvidenceSubmitted, CapStates.PlanApproved, "{}")]
        [InlineData(CapEventTypes.VerificationEvidenceSubmitted, CapStates.PlanApproved, "{\"evidenceVersionId\":\"invalid-guid\"}")]
        [InlineData(CapEventTypes.VerificationEvidenceSubmitted, CapStates.PlanApproved, "{\"evidenceVersionId\":\"00000000-0000-0000-0000-000000000000\"}")]
        [InlineData(CapEventTypes.VerificationEvidenceRejected, CapStates.EvidenceSubmitted, "{}")]
        [InlineData(CapEventTypes.VerificationEvidenceRejected, CapStates.EvidenceSubmitted, "{\"reviewNotes\":\"   \"}")]
        public void Def02Corr05_MalformedOrMissingPayloadProperties_AreRejectedInBothNormalAndRebuildModes(
            string eventType,
            string legalSourceState,
            string badJsonPayload)
        {
            var assigneeId = Guid.NewGuid();
            using var doc = JsonDocument.Parse(badJsonPayload);

            var exNormal = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(
                    legalSourceState,
                    assigneeId,
                    eventType,
                    doc.RootElement,
                    isRebuild: false));
            Assert.Equal(CapErrorCodes.InvalidPayload, exNormal.ErrorCode);

            var exRebuild = Assert.Throws<CapDomainException>(() =>
                CapService.ValidateAndComputeTransition(
                    legalSourceState,
                    assigneeId,
                    eventType,
                    doc.RootElement,
                    isRebuild: true));
            Assert.Equal(CapErrorCodes.CorruptedHistoricalEvent, exRebuild.ErrorCode);
        }

        // =====================================================================
        // STAGE J — ZU-ISO-FLASH-DEF-02-CORRECTION-02:
        //   DEF-02-CORR-08: Complete Ambient Transaction Handling for PostgreSQL 23505
        // =====================================================================

        [Fact]
        public async Task Def02Corr08_AmbientTransaction_OnIdempotencyKey23505_NeverRollsBackCallerTxNeverQueriesAbortedTxAndThrowsAmbientTransactionAborted409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assigneeId = Guid.NewGuid();
            var idempotencyKey = "ambient-idem-key-01";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = assigneeId,
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Must fail deterministically with CAP_AMBIENT_TRANSACTION_ABORTED (409)
            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.IsType<DbUpdateException>(ex.InnerException);

            // 2. Caller-owned transaction is NEVER rolled back by the service
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("BEGIN_TX", service.LifecycleTrace);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);

            // 3. ZERO queries executed after transaction became aborted (25P02 prevention)
            Assert.Equal(0, service.PostFailureQueryCount);
        }

        [Fact]
        public async Task Def02Corr08_AmbientTransaction_OnFindingSequence23505_NeverRollsBackCallerTxNeverQueriesAbortedTxAndThrowsAmbientTransactionAborted409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "ambient-seq-key-02";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "uq_cap_event_finding_sequence";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Must fail deterministically with CAP_AMBIENT_TRANSACTION_ABORTED (409)
            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.IsType<DbUpdateException>(ex.InnerException);

            // 2. Caller-owned transaction is NEVER rolled back by the service
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("BEGIN_TX", service.LifecycleTrace);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);

            // 3. ZERO queries executed after transaction became aborted (25P02 prevention)
            Assert.Equal(0, service.PostFailureQueryCount);
        }

        [Fact]
        public async Task Def02Corr08_AmbientTransaction_OnUnrecognizedUniqueConstraint23505_NeverRollsBackCallerTxNeverQueriesAbortedTxAndThrowsAmbientTransactionAborted409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "ambient-unrecognized-key-03";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "uq_custom_unrecognized_unique_constraint";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Must fail deterministically with CAP_AMBIENT_TRANSACTION_ABORTED (409)
            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.IsType<DbUpdateException>(ex.InnerException);

            // 2. Caller-owned transaction is NEVER rolled back by the service
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("BEGIN_TX", service.LifecycleTrace);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);

            // 3. ZERO queries executed after transaction became aborted (25P02 prevention)
            Assert.Equal(0, service.PostFailureQueryCount);
        }

        [Fact]
        public async Task Def02Corr08_OwnedTransaction_OnIdempotencyConflict_RollsBackOwnedTxAndThrowsIdempotencyConflict409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "owned-conflict-key-04";

            var existingRacedEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                Payload = JsonSerializer.Serialize(new { assignedToUserId = Guid.NewGuid() }),
                OccurredAtUtc = DateTime.UtcNow,
                IdempotencyKey = idempotencyKey
            };

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false, // Service owns the transaction!
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId),
                existingEvents: new List<AuditFindingActionEvent>(),
                winningConcurrentEvent: existingRacedEvent,
                postWinStreamUpToTarget: new List<AuditFindingActionEvent> { existingRacedEvent });

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(), // Conflicting assignee
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.IdempotencyConflict, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);

            // Owned transaction must be rolled back
            Assert.NotNull(service.LastOwnedTransaction);
            Assert.True(service.LastOwnedTransaction!.IsRolledBack);
            Assert.Contains("ROLLBACK_TX", service.LifecycleTrace);
        }

        [Fact]
        public async Task Def02Corr08_OwnedTransaction_OnSequenceCollision_RollsBackOwnedTxAndThrowsSequenceGapOrOutOfOrder409()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "owned-seq-collision-05";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false, // Service owns the transaction!
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key value violates unique constraint", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "uq_cap_event_finding_sequence";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.SequenceGapOrOutOfOrder, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);

            // Owned transaction must be rolled back
            Assert.NotNull(service.LastOwnedTransaction);
            Assert.True(service.LastOwnedTransaction!.IsRolledBack);
            Assert.Contains("ROLLBACK_TX", service.LifecycleTrace);
        }

        [Fact]
        public async Task Def02Corr08_Non23505DatabaseException_UnderAmbientTransaction_NeverRollsBackCallerTxAndRethrowsOriginalException()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "ambient-fk-error-06";

            var originalDbEx = new DbUpdateException("23503: foreign key violation", new Exception());
            originalDbEx.Data["SqlState"] = "23503";
            originalDbEx.Data["ConstraintName"] = "fk_audit_findings_audits";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true, // Caller owns ambient transaction!
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            // Must NOT convert non-23505 into AmbientTransactionAborted; must rethrow original DbUpdateException
            var thrownEx = await Assert.ThrowsAsync<DbUpdateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Same(originalDbEx, thrownEx);

            // Caller transaction is NEVER rolled back
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);
            Assert.Equal(0, service.PostFailureQueryCount);
        }

        [Fact]
        public async Task Def02Corr08_Non23505DatabaseException_UnderOwnedTransaction_RollsBackOwnedTxAndRethrowsOriginalException()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "owned-fk-error-07";

            var originalDbEx = new DbUpdateException("23503: foreign key violation", new Exception());
            originalDbEx.Data["SqlState"] = "23503";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false, // Service owns the transaction!
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            // Must roll back owned transaction and rethrow original DbUpdateException
            var thrownEx = await Assert.ThrowsAsync<DbUpdateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Same(originalDbEx, thrownEx);
            Assert.NotNull(service.LastOwnedTransaction);
            Assert.True(service.LastOwnedTransaction!.IsRolledBack);
            Assert.Contains("ROLLBACK_TX", service.LifecycleTrace);
        }

        [Fact]
        public void Def02Corr08_Classifier_IdentifiesUniqueViolationsAndPreservesUnrelatedSqlStates()
        {
            // 1. Idempotency Key 23505 (Genuine PostgresException)
            var pgExIdem = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "idx_cap_events_idempotency");
            var exIdem = new DbUpdateException("23505 duplicate", pgExIdem);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(exIdem));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, CapService.ClassifyCapUniqueConstraintViolation(exIdem));

            // 2. Finding Sequence 23505 (Genuine PostgresException)
            var pgExSeq = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "uq_cap_event_finding_sequence");
            var exSeq = new DbUpdateException("23505 duplicate", pgExSeq);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(exSeq));
            Assert.Equal(CapService.CapUniqueViolationType.FindingSequenceCollision, CapService.ClassifyCapUniqueConstraintViolation(exSeq));

            // 3. Unrecognized Unique Constraint 23505 (Genuine PostgresException)
            var pgExUnrec = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "uq_some_custom_constraint");
            var exUnrec = new DbUpdateException("23505 duplicate", pgExUnrec);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(exUnrec));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exUnrec));

            // 4. Foreign Key Violation (23503) (Genuine PostgresException)
            var pgExFk = new Npgsql.PostgresException("fk violation", "ERROR", "ERROR", "23503", constraintName: "fk_some_table");
            var exFk = new DbUpdateException("23503 foreign key violation", pgExFk);
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exFk));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exFk));

            // 5. Serialization Failure (40001) (Genuine PostgresException)
            var pgExSerial = new Npgsql.PostgresException("serialization failure", "ERROR", "ERROR", "40001");
            var exSerial = new DbUpdateException("40001 serialization failure", pgExSerial);
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exSerial));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exSerial));

            // 6. Test Adapter Simulation: Data["SqlState"] = "23505"
            var simEx = new DbUpdateException("simulated", new Exception());
            simEx.Data["SqlState"] = "23505";
            simEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
            Assert.True(TestSimulatedCapExceptionAdapter.IsSimulatedPostgreSqlUniqueViolation(simEx));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, TestSimulatedCapExceptionAdapter.ClassifySimulatedUniqueViolation(simEx));
            // Production classifier rejects simulated exception
            Assert.False(CapService.IsPostgreSqlUniqueViolation(simEx));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(simEx));
        }

        // =====================================================================
        // STAGE K — ZU-ISO-FLASH-DEF-02-CORRECTION-03:
        //   DEF-02-CORR-12: DbContext Change-Tracking Ownership & Scoped Cleanup
        //   DEF-02-CORR-13: Strict PostgreSQL 23505 Classification
        //   DEF-02-CORR-14: Rollback Failure Adversarial Coverage
        // =====================================================================

        [Fact]
        public async Task Def02Corr12_ChangeTrackerPreservation_UnrelatedEntityWithPendingModificationsRemainsTrackedAfterCap23505()
        {
            using var context = CreateModelInspectionContext();

            // 1. Attach an existing unrelated entity in Modified state
            var unrelatedUnit = new OrganizationalUnit
            {
                Id = Guid.NewGuid(),
                Code = "UNRELATED_DEPT",
                NameAr = "القسم غير المرتبط"
            };
            context.Attach(unrelatedUnit);
            unrelatedUnit.NameAr = "القسم غير المرتبط - اسم معدل";
            Assert.Equal(EntityState.Modified, context.Entry(unrelatedUnit).State);

            // 2. Add another unrelated entity in Added state
            var pendingNewUnit = new OrganizationalUnit
            {
                Id = Guid.NewGuid(),
                Code = "PENDING_UNIT",
                NameAr = "وحدة جديدة معلقة"
            };
            context.OrganizationalUnits.Add(pendingNewUnit);
            Assert.Equal(EntityState.Added, context.Entry(pendingNewUnit).State);

            // 3. Set up CapService encountering a simulated 23505 conflict
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assigneeId = Guid.NewGuid();
            var idempotencyKey = "ctx-ownership-test-01";

            var assignedEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                OccurredAtUtc = DateTime.UtcNow.AddMinutes(-10),
                IdempotencyKey = "initial-assigned-key",
                Payload = JsonSerializer.Serialize(new { assignedToUserId = assigneeId })
            };

            var existingProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.Assigned,
                AssignedToUserId = assigneeId,
                LatestSequenceNumber = 1,
                LastEventId = assignedEvent.Id,
                UpdatedAtUtc = assignedEvent.OccurredAtUtc
            };
            context.AuditFindingActionProjections.Attach(existingProjection);
            Assert.Equal(EntityState.Unchanged, context.Entry(existingProjection).State);

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId),
                existingEvents: new List<AuditFindingActionEvent> { assignedEvent },
                existingProjection: existingProjection);

            // 4. SubmitEventAsync encounters 23505 and throws CapDomainException
            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionPlanSubmitted,
                        ActionPlanDetails = "Plan details",
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, ex.ErrorCode);

            // 5. CRITICAL VERIFICATION: The whole-context ChangeTracker was NOT cleared!
            // The unrelated modified entity is STILL in EntityState.Modified with its pending modification intact!
            Assert.Equal(EntityState.Modified, context.Entry(unrelatedUnit).State);
            Assert.Equal("القسم غير المرتبط - اسم معدل", unrelatedUnit.NameAr);

            // The unrelated added entity is STILL in EntityState.Added!
            Assert.Equal(EntityState.Added, context.Entry(pendingNewUnit).State);

            // 6. Verify CAP entities created/modified by this invocation were cleanly cleaned up
            var addedEvents = context.ChangeTracker.Entries<AuditFindingActionEvent>().ToList();
            Assert.Empty(addedEvents); // newEvent was cleanly detached by scoped cleanup

            // Existing projection was restored to original values and Unchanged state, not left dirty!
            Assert.Equal(EntityState.Unchanged, context.Entry(existingProjection).State);
            Assert.Equal(CapStates.Assigned, existingProjection.CurrentActionState);
        }

        [Fact]
        public void Def02Corr13_StrictPostgreSqlClassification_RejectsMessagePrefixAndConstraintNameWithoutSqlState()
        {
            // 1. Negative: Exception message beginning with "23505" MUST NOT establish a PostgreSQL 23505 violation
            var exMessageOnly = new DbUpdateException("23505 duplicate key value violates unique constraint", new Exception());
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exMessageOnly));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exMessageOnly));

            // 2. Negative: Constraint name alone WITHOUT SQLSTATE 23505 MUST NOT establish a 23505 violation
            var exConstraintOnly = new DbUpdateException("Generic database error", new Exception());
            exConstraintOnly.Data["ConstraintName"] = "idx_cap_events_idempotency";
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exConstraintOnly));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exConstraintOnly));

            var exSeqConstraintOnly = new DbUpdateException("Generic database error", new Exception());
            exSeqConstraintOnly.Data["ConstraintName"] = "uq_cap_event_finding_sequence";
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exSeqConstraintOnly));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exSeqConstraintOnly));

            // 3. Negative: Non-23505 SQLSTATE with known constraint name MUST NOT be treated as unique violation
            var exFkWithConstraint = new DbUpdateException("Foreign key error", new Exception());
            exFkWithConstraint.Data["SqlState"] = "23503";
            exFkWithConstraint.Data["ConstraintName"] = "idx_cap_events_idempotency";
            Assert.False(CapService.IsPostgreSqlUniqueViolation(exFkWithConstraint));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(exFkWithConstraint));

            // 4. Positive: Genuine Npgsql.PostgresException with SQLSTATE 23505 and idempotency constraint
            var pgExIdem = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"idx_cap_events_idempotency\"",
                "ERROR",
                "ERROR",
                "23505",
                constraintName: "idx_cap_events_idempotency");
            var dbExPgIdem = new DbUpdateException("Db update failed", pgExIdem);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPgIdem));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, CapService.ClassifyCapUniqueConstraintViolation(dbExPgIdem));

            // 5. Positive: Genuine Npgsql.PostgresException with SQLSTATE 23505 and sequence constraint
            var pgExSeq = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_cap_event_finding_sequence\"",
                "ERROR",
                "ERROR",
                "23505",
                constraintName: "uq_cap_event_finding_sequence");
            var dbExPgSeq = new DbUpdateException("Db update failed", pgExSeq);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPgSeq));
            Assert.Equal(CapService.CapUniqueViolationType.FindingSequenceCollision, CapService.ClassifyCapUniqueConstraintViolation(dbExPgSeq));

            // 6. Positive: Genuine Npgsql.PostgresException with SQLSTATE 23505 and unrecognized constraint
            //    Must be identified as 23505, but classification returns None (preserving generic ambient-abort behavior)
            var pgExUnrec = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_custom_constraint\"",
                "ERROR",
                "ERROR",
                "23505",
                constraintName: "uq_custom_constraint");
            var dbExPgUnrec = new DbUpdateException("Db update failed", pgExUnrec);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPgUnrec));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExPgUnrec));

            // 7. Negative: Genuine Npgsql.PostgresException with non-23505 SQLSTATE (e.g. 23503 foreign key)
            var pgExFk = new Npgsql.PostgresException(
                "insert or update on table violates foreign key constraint",
                "ERROR",
                "ERROR",
                "23503",
                constraintName: "idx_cap_events_idempotency");
            var dbExPgFk = new DbUpdateException("Db update failed", pgExFk);
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExPgFk));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExPgFk));
        }

        [Fact]
        public async Task Def02Corr14_RollbackFailure_OwnedTxOnIdempotency23505_PreservesBothExceptionsAndExecutesNoRecoveryQuery()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "rollback-fail-idem-01";

            var originalDbEx = new DbUpdateException(
                "duplicate key",
                new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "idx_cap_events_idempotency"));
            var simulatedRollbackEx = new InvalidOperationException("Connection broken during rollback");

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false, // Owned transaction!
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId))
            {
                ShouldFailRollback = true,
                RollbackException = simulatedRollbackEx
            };

            // Call SubmitEventAsync: owned transaction encounters 23505 and attempts rollback, which fails
            var domainEx = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Must fail with AmbientTransactionAborted (409)
            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, domainEx.ErrorCode);
            Assert.Equal(409, domainEx.HttpStatusCode);

            // 2. Inner exception must be AggregateException containing BOTH originalDbEx and simulatedRollbackEx
            var aggEx = Assert.IsType<AggregateException>(domainEx.InnerException);
            Assert.Contains(aggEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(aggEx.InnerExceptions, ex => ReferenceEquals(ex, simulatedRollbackEx));

            // 3. CRITICAL: When rollback fails, NO recovery query is executed!
            Assert.Equal(0, service.PostFailureQueryCount);
        }

        [Fact]
        public async Task Def02Corr14_RollbackFailure_CallerOwnedAmbientTx_NeverRollsBackCallerTx()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "caller-tx-never-rolledback-02";

            var originalDbEx = new DbUpdateException(
                "duplicate key",
                new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "idx_cap_events_idempotency"));

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true, // Caller owns the transaction!
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId))
            {
                ShouldFailRollback = true // Even if configured to fail, service MUST NOT touch caller's transaction
            };

            var domainEx = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, domainEx.ErrorCode);

            // Caller's ambient transaction was never rolled back by the service
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);
            Assert.Equal(0, service.PostFailureQueryCount);
        }

        [Fact]
        public async Task Def02Corr14_RollbackFailure_OwnedTxOnSequenceCollision_PreservesDeterministicBehaviorAndBothExceptions()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "seq-rollback-fail-03";

            var originalDbEx = new DbUpdateException(
                "duplicate key",
                new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "uq_cap_event_finding_sequence"));
            var simulatedRollbackEx = new InvalidOperationException("Socket closed during rollback");

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false, // Owned transaction!
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId))
            {
                ShouldFailRollback = true,
                RollbackException = simulatedRollbackEx
            };

            var domainEx = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.SequenceGapOrOutOfOrder, domainEx.ErrorCode);
            Assert.Equal(409, domainEx.HttpStatusCode);

            // Preserves AggregateException with both exceptions
            var aggEx = Assert.IsType<AggregateException>(domainEx.InnerException);
            Assert.Contains(aggEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(aggEx.InnerExceptions, ex => ReferenceEquals(ex, simulatedRollbackEx));
        }

        [Fact]
        public async Task Def02Corr14_RollbackFailure_OwnedTxOnUnrecognizedException_ThrowsAggregateExceptionPreservingBoth()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "generic-rollback-fail-04";

            var originalDbEx = new DbUpdateException("57014: query_canceled", new Exception());
            var simulatedRollbackEx = new InvalidOperationException("Network drop during rollback");

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: false, // Owned transaction!
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId))
            {
                ShouldFailRollback = true,
                RollbackException = simulatedRollbackEx
            };

            var aggEx = await Assert.ThrowsAsync<AggregateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Contains(aggEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(aggEx.InnerExceptions, ex => ReferenceEquals(ex, simulatedRollbackEx));
        }

        // =====================================================================
        // FLASH-DEF-02-CORRECTION-04 (STAGE L):
        //   DEF-02-CORR-15: Preserve Invocation-Entry Entity State on Persistence Failure
        //   DEF-02-CORR-16: Isolate PostgreSQL Production Classifier from Test Simulation
        // =====================================================================

        [Fact]
        public async Task Def02Corr15_PreInvocationState_ExistingProjectionModifiedBeforeInvocation_RestoresCallerModificationsAndModifiedState()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assigneeId = Guid.NewGuid();
            var initialUpdatedAt = DateTime.UtcNow.AddMinutes(-30);

            var existingProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.Assigned,
                AssignedToUserId = assigneeId,
                LatestSequenceNumber = 1,
                LastEventId = Guid.NewGuid(),
                UpdatedAtUtc = initialUpdatedAt
            };
            context.AuditFindingActionProjections.Attach(existingProjection);

            // Caller makes pre-existing modifications on the projection BEFORE calling SubmitEventAsync
            var callerModifiedUpdatedAt = DateTime.UtcNow.AddMinutes(15);
            existingProjection.UpdatedAtUtc = callerModifiedUpdatedAt;
            Assert.Equal(EntityState.Modified, context.Entry(existingProjection).State);
            Assert.True(context.Entry(existingProjection).Property(p => p.UpdatedAtUtc).IsModified);
            Assert.False(context.Entry(existingProjection).Property(p => p.CurrentActionState).IsModified);

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId),
                existingProjection: existingProjection);

            // Invocation modifies projection (sets CurrentActionState to PlanSubmitted), then persistence fails
            await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionPlanSubmitted,
                        ActionPlanDetails = "Plan details",
                        IdempotencyKey = "proj-prestate-test-01"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // VERIFICATION OF DEF-02-CORR-15:
            // 1. CurrentActionState is restored to invocation-entry state (Assigned), NOT left in failed state (PlanSubmitted)
            Assert.Equal(CapStates.Assigned, existingProjection.CurrentActionState);

            // 2. Caller's pre-invocation modification on UpdatedAtUtc is PRESERVED, not reverted to database baseline!
            Assert.Equal(callerModifiedUpdatedAt, existingProjection.UpdatedAtUtc);

            // 3. EntityState is preserved as Modified, not forced to Unchanged!
            Assert.Equal(EntityState.Modified, context.Entry(existingProjection).State);

            // 4. Per-property modified flags: UpdatedAtUtc remains IsModified == true; CurrentActionState is IsModified == false
            Assert.True(context.Entry(existingProjection).Property(p => p.UpdatedAtUtc).IsModified);
            Assert.False(context.Entry(existingProjection).Property(p => p.CurrentActionState).IsModified);
        }

        [Fact]
        public async Task Def02Corr15_PreInvocationState_ExistingFindingModifiedBeforeCloseEvent_RestoresCallerModificationsAndModifiedState()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var finding = CreatePilotHealthCenterFinding(findingId, auditId);
            finding.Status = "Open";
            finding.Description = "Initial finding description";
            finding.ClosedAtUtc = null;
            finding.ClosedByUserId = null;

            // Attach finding to the DbContext ChangeTracker
            context.AuditFindings.Attach(finding);

            // Caller makes pre-existing modification to Description
            finding.Description = "Caller modified pending finding description";
            Assert.Equal(EntityState.Modified, context.Entry(finding).State);
            Assert.True(context.Entry(finding).Property(f => f.Description).IsModified);
            Assert.False(context.Entry(finding).Property(f => f.Status).IsModified);

            var existingProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.PlanApproved,
                AssignedToUserId = actorId,
                LatestSequenceNumber = 2,
                LastEventId = Guid.NewGuid(),
                UpdatedAtUtc = DateTime.UtcNow.AddMinutes(-10)
            };
            context.AuditFindingActionProjections.Attach(existingProjection);

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: finding,
                existingProjection: existingProjection);

            // Invocation attempts ActionVerifiedAndClosed, which sets finding.Status = "Closed", ClosedAtUtc, ClosedByUserId
            await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionVerifiedAndClosed,
                        IdempotencyKey = "finding-close-fail-01"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // VERIFICATION OF DEF-02-CORR-15 FOR TRACKED FINDING:
            // 1. Finding status restored to Open (not left Closed!)
            Assert.Equal("Open", finding.Status);
            Assert.Null(finding.ClosedAtUtc);
            Assert.Null(finding.ClosedByUserId);

            // 2. Caller's pre-invocation modification to Description is preserved!
            Assert.Equal("Caller modified pending finding description", finding.Description);

            // 3. EntityState is preserved as Modified
            Assert.Equal(EntityState.Modified, context.Entry(finding).State);

            // 4. Per-property flags: Description is IsModified == true; Status, ClosedAtUtc, ClosedByUserId are IsModified == false
            Assert.True(context.Entry(finding).Property(f => f.Description).IsModified);
            Assert.False(context.Entry(finding).Property(f => f.Status).IsModified);
            Assert.False(context.Entry(finding).Property(f => f.ClosedAtUtc).IsModified);
            Assert.False(context.Entry(finding).Property(f => f.ClosedByUserId).IsModified);
        }

        [Fact]
        public async Task Def02Corr15_PreInvocationState_NewProjectionAndNewEventAreDetachedOnFailure()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var assigneeId = Guid.NewGuid();

            // Unrelated entity attached
            var unrelated = new OrganizationalUnit
            {
                Id = Guid.NewGuid(),
                Code = "STABLE_DEPT",
                NameAr = "قسم ثابت"
            };
            context.Attach(unrelated);
            unrelated.NameAr = "قسم ثابت معدل";

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () =>
                {
                    var dbEx = new DbUpdateException("23505: duplicate key", new Exception());
                    dbEx.Data["SqlState"] = "23505";
                    dbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";
                    return dbEx;
                },
                finding: CreatePilotHealthCenterFinding(findingId, auditId),
                existingProjection: null); // NULL projection => newly created by SubmitEventAsync

            await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = assigneeId,
                        IdempotencyKey = "new-proj-detach-01"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Newly created projection must be DETACHED, not left in Added state
            var trackedProjections = context.ChangeTracker.Entries<AuditFindingActionProjection>().ToList();
            Assert.Empty(trackedProjections);

            // 2. Newly created event must be DETACHED, not left in Added state
            var trackedEvents = context.ChangeTracker.Entries<AuditFindingActionEvent>().ToList();
            Assert.Empty(trackedEvents);

            // 3. Unrelated entity remains tracked in Modified state
            Assert.Equal(EntityState.Modified, context.Entry(unrelated).State);
            Assert.Equal("قسم ثابت معدل", unrelated.NameAr);
        }

        [Fact]
        public async Task Def02Corr15_CleanupFailure_IsNotSilentlySwallowed_SurfacesAggregateException()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "cleanup-fail-01";

            var originalDbEx = new DbUpdateException("50000: deadlock or disk error", new Exception());
            var cleanupException = new InvalidOperationException("ChangeTracker corrupted during cleanup");

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId))
            {
                ShouldFailCleanup = true,
                CleanupException = cleanupException
            };

            // Call SubmitEventAsync: when persistence fails, cleanup also throws
            var thrownEx = await Assert.ThrowsAsync<AggregateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, cleanupException));
        }

        [Fact]
        public void Def02Corr16_ProductionClassifier_RejectsExceptionDataAndConstraintNameWithoutPostgresException()
        {
            // Negative 1: Exception.Data["SqlState"] = "23505" on generic DbUpdateException
            var dbExData = new DbUpdateException("DB error", new Exception());
            dbExData.Data["SqlState"] = "23505";
            dbExData.Data["ConstraintName"] = "idx_cap_events_idempotency";
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExData));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExData));

            // Negative 2: Exception.Data["SimulatedSqlState"] = "23505"
            var dbExSimData = new DbUpdateException("DB error", new Exception());
            dbExSimData.Data["SimulatedSqlState"] = "23505";
            dbExSimData.Data["ConstraintName"] = "uq_cap_event_finding_sequence";
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExSimData));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExSimData));

            // Negative 3: Message containing "23505" with constraint name
            var dbExMsg = new DbUpdateException("23505: duplicate key value violates unique constraint idx_cap_events_idempotency", new Exception());
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExMsg));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExMsg));

            // Negative 4: Constraint name alone in Data
            var dbExConstraintOnly = new DbUpdateException("DB error", new Exception());
            dbExConstraintOnly.Data["ConstraintName"] = "idx_cap_events_idempotency";
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExConstraintOnly));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExConstraintOnly));

            // Positive 1: Test adapter successfully processes simulated exception
            Assert.True(TestSimulatedCapExceptionAdapter.IsSimulatedPostgreSqlUniqueViolation(dbExData));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, TestSimulatedCapExceptionAdapter.ClassifySimulatedUniqueViolation(dbExData));
            Assert.True(TestSimulatedCapExceptionAdapter.IsSimulatedPostgreSqlUniqueViolation(dbExSimData));
            Assert.Equal(CapService.CapUniqueViolationType.FindingSequenceCollision, TestSimulatedCapExceptionAdapter.ClassifySimulatedUniqueViolation(dbExSimData));

            // Positive 2: Genuine Npgsql.PostgresException with 23505
            var genuinePgEx = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"idx_cap_events_idempotency\"",
                "ERROR", "ERROR", "23505",
                constraintName: "idx_cap_events_idempotency");
            var dbExGenuine = new DbUpdateException("DB error", genuinePgEx);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExGenuine));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, CapService.ClassifyCapUniqueConstraintViolation(dbExGenuine));
        }

        // =====================================================================
        // FLASH-DEF-02-CORRECTION-05 (STAGE M):
        //   DEF-02-CORR-17: Fail-Closed Entity Snapshot Capture, Restore & Cleanup
        //   DEF-02-CORR-18: Exact Production PostgreSQL 23505 Constraint Mapping
        // =====================================================================

        private sealed class ThrowingOnEventEntryContext : IsoDbContext
        {
            public bool ShouldThrowOnEventEntry { get; set; }
            public Exception EventEntryException { get; set; } = new ArgumentException("Simulated entity not in model during event detach");

            public ThrowingOnEventEntryContext(DbContextOptions<IsoDbContext> options) : base(options) { }

            public override Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry(object entity)
            {
                if (ShouldThrowOnEventEntry && entity is AuditFindingActionEvent)
                {
                    throw EventEntryException;
                }
                return base.Entry(entity);
            }

            public override Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class
            {
                if (ShouldThrowOnEventEntry && entity is AuditFindingActionEvent)
                {
                    throw EventEntryException;
                }
                return base.Entry(entity);
            }
        }

        private sealed class DetachingProjectionBeforeCleanupCapService : SimulatedConflictCapService
        {
            private readonly IsoDbContext _contextRef;
            private readonly AuditFindingActionProjection _projectionToDetach;

            public DetachingProjectionBeforeCleanupCapService(
                IsoDbContext context,
                bool isRelational,
                bool startWithAmbientTransaction,
                Func<Exception?> persistBehavior,
                AuditFinding? finding,
                AuditFindingActionProjection existingProjection,
                List<AuditFindingActionEvent>? existingEvents = null)
                : base(context, isRelational, startWithAmbientTransaction, persistBehavior, finding, existingEvents: existingEvents, existingProjection: existingProjection)
            {
                _contextRef = context;
                _projectionToDetach = existingProjection;
            }

            protected override void PerformInvocationFailureCleanup(
                AuditFindingActionEvent? newEvent,
                AuditFindingActionProjection? projection,
                CapService.EntityInvocationSnapshot projectionSnapshot,
                AuditFinding? finding,
                CapService.EntityInvocationSnapshot findingSnapshot)
            {
                // Detach projection right before cleanup runs to test fail-closed Restore
                _contextRef.Entry(_projectionToDetach).State = EntityState.Detached;
                base.PerformInvocationFailureCleanup(newEvent, projection, projectionSnapshot, finding, findingSnapshot);
            }
        }

        [Fact]
        public void Def02Corr17_SnapshotCapture_FailurePropagates_AndDoesNotAssumeEntityDetached()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var finding = CreatePilotHealthCenterFinding(findingId, auditId);
            context.AuditFindings.Attach(finding);

            // Dispose context so Entry() throws ObjectDisposedException
            context.Dispose();

            // DEF-02-CORR-17: Capture must NOT catch arbitrary exceptions and assume Detached!
            // It must propagate the ObjectDisposedException fail-closed.
            var ex = Assert.Throws<ObjectDisposedException>(() =>
                CapService.EntityInvocationSnapshot.Capture(context, finding));
            Assert.NotNull(ex);
        }

        [Fact]
        public async Task Def02Corr17_SnapshotRestore_UnexpectedlyDetachedEntity_SurfacesCleanupFailureInAggregateException()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var initialUpdatedAt = DateTime.UtcNow.AddMinutes(-30);

            var assignedEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                OccurredAtUtc = initialUpdatedAt,
                IdempotencyKey = "initial-assigned-key",
                Payload = JsonSerializer.Serialize(new { assignedToUserId = actorId })
            };

            var existingProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.Assigned,
                AssignedToUserId = actorId,
                LatestSequenceNumber = 1,
                LastEventId = assignedEvent.Id,
                UpdatedAtUtc = initialUpdatedAt
            };
            context.AuditFindingActionProjections.Attach(existingProjection);

            // Test EntityInvocationSnapshot.Restore directly:
            var snapshot = CapService.EntityInvocationSnapshot.Capture(context, existingProjection);
            // Simulate entity becoming unexpectedly detached before restore
            context.Entry(existingProjection).State = EntityState.Detached;

            var directEx = Assert.Throws<InvalidOperationException>(() =>
                snapshot.Restore(context, existingProjection));
            Assert.Contains("unexpectedly detached", directEx.Message);

            // Now re-attach to test SubmitEventAsync integration
            context.AuditFindingActionProjections.Attach(existingProjection);

            var originalDbEx = new DbUpdateException("23505: duplicate key", new Exception());
            originalDbEx.Data["SqlState"] = "23505";
            originalDbEx.Data["ConstraintName"] = "idx_cap_events_idempotency";

            var service = new DetachingProjectionBeforeCleanupCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId),
                existingProjection: existingProjection,
                existingEvents: new List<AuditFindingActionEvent> { assignedEvent });

            var thrownEx = await Assert.ThrowsAsync<AggregateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionPlanSubmitted,
                        ActionPlanDetails = "Plan details",
                        IdempotencyKey = "restore-fail-proj-01"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(thrownEx.InnerExceptions, ex => ex is InvalidOperationException && ex.Message.Contains("unexpectedly detached"));
        }

        [Fact]
        public async Task Def02Corr17_CleanupInvocationEntities_EventDetachmentFailure_IsNotSwallowed()
        {
            var options = new DbContextOptionsBuilder<IsoDbContext>()
                .UseNpgsql("Host=localhost;Database=model_inspection_only;Username=none;Password=none")
                .Options;

            using var context = new ThrowingOnEventEntryContext(options)
            {
                ShouldThrowOnEventEntry = true,
                EventEntryException = new ArgumentException("Simulated entity not in model during event detach")
            };

            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "event-detach-fail-01";

            var originalDbEx = new DbUpdateException("DB persistence failed", new Exception());

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            // Call SubmitEventAsync: persistence fails, and detaching newEvent throws ArgumentException.
            // DEF-02-CORR-17: ArgumentException must NOT be swallowed as mock compatibility!
            var thrownEx = await Assert.ThrowsAsync<AggregateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // Outer AggregateException retains BOTH the original persistence exception and cleanup exception
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, context.EventEntryException));
        }

        [Fact]
        public void Def02Corr18_ExactConstraintMapping_Postgres23505WithPartialSequenceSubstring_MapsToNone()
        {
            // Genuine PostgreSQL 23505 with a name containing "sequence" but not exactly the known constraint
            var pgExPartialSeq = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_custom_sequence_idx\"",
                "ERROR", "ERROR", "23505",
                constraintName: "uq_custom_sequence_idx");
            var dbExPartialSeq = new DbUpdateException("Db update failed", pgExPartialSeq);

            // Must be recognized as genuine 23505, but classified as None
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPartialSeq));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExPartialSeq));

            // Another variant: prefix or suffix containing "sequence"
            var pgExSeqSuffix = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_cap_event_finding_sequence_backup\"",
                "ERROR", "ERROR", "23505",
                constraintName: "uq_cap_event_finding_sequence_backup");
            var dbExSeqSuffix = new DbUpdateException("Db update failed", pgExSeqSuffix);

            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExSeqSuffix));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExSeqSuffix));
        }

        [Fact]
        public void Def02Corr18_ExactConstraintMapping_Postgres23505WithPartialIdempotencySubstring_MapsToNone()
        {
            // Genuine PostgreSQL 23505 with a name containing "idempotency" but not exactly the known constraint
            var pgExPartialIdem = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"idx_custom_idempotency_key\"",
                "ERROR", "ERROR", "23505",
                constraintName: "idx_custom_idempotency_key");
            var dbExPartialIdem = new DbUpdateException("Db update failed", pgExPartialIdem);

            // Must be recognized as genuine 23505, but classified as None
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExPartialIdem));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExPartialIdem));

            var pgExIdemPrefix = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"backup_idx_cap_events_idempotency\"",
                "ERROR", "ERROR", "23505",
                constraintName: "backup_idx_cap_events_idempotency");
            var dbExIdemPrefix = new DbUpdateException("Db update failed", pgExIdemPrefix);

            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExIdemPrefix));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExIdemPrefix));
        }

        [Fact]
        public void Def02Corr18_ExactConstraintMapping_ExactKnownConstraintNames_RetainExistingClassifications()
        {
            // 1. Exact "idx_cap_events_idempotency" -> IdempotencyKeyConflict
            var pgExIdem = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"idx_cap_events_idempotency\"",
                "ERROR", "ERROR", "23505",
                constraintName: "idx_cap_events_idempotency");
            var dbExIdem = new DbUpdateException("Db update failed", pgExIdem);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExIdem));
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, CapService.ClassifyCapUniqueConstraintViolation(dbExIdem));

            // Strict case sensitivity check on exact name: Uppercase variant maps to None
            var pgExIdemUpper = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"IDX_CAP_EVENTS_IDEMPOTENCY\"",
                "ERROR", "ERROR", "23505",
                constraintName: "IDX_CAP_EVENTS_IDEMPOTENCY");
            var dbExIdemUpper = new DbUpdateException("Db update failed", pgExIdemUpper);
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExIdemUpper));

            // 2. Exact "uq_cap_event_finding_sequence" -> FindingSequenceCollision
            var pgExSeq = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_cap_event_finding_sequence\"",
                "ERROR", "ERROR", "23505",
                constraintName: "uq_cap_event_finding_sequence");
            var dbExSeq = new DbUpdateException("Db update failed", pgExSeq);
            Assert.True(CapService.IsPostgreSqlUniqueViolation(dbExSeq));
            Assert.Equal(CapService.CapUniqueViolationType.FindingSequenceCollision, CapService.ClassifyCapUniqueConstraintViolation(dbExSeq));

            // Strict case sensitivity check on exact name: Uppercase variant maps to None
            var pgExSeqUpper = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"UQ_CAP_EVENT_FINDING_SEQUENCE\"",
                "ERROR", "ERROR", "23505",
                constraintName: "UQ_CAP_EVENT_FINDING_SEQUENCE");
            var dbExSeqUpper = new DbUpdateException("Db update failed", pgExSeqUpper);
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExSeqUpper));
        }

        [Fact]
        public async Task Def02Corr18_UnknownGenuine23505_UnderAmbientTransaction_ThrowsAmbientTransactionAborted()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "unknown-23505-ambient-01";

            // Genuine 23505 with a partial substring name (classified as None)
            var pgExUnknown = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"uq_custom_sequence_partial\"",
                "ERROR", "ERROR", "23505",
                constraintName: "uq_custom_sequence_partial");
            var dbExUnknown = new DbUpdateException("Db update failed", pgExUnknown);

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true, // Caller owns ambient transaction!
                persistBehavior: () => dbExUnknown,
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            // Must throw CapDomainException with AmbientTransactionAborted (409)
            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.Same(dbExUnknown, ex.InnerException);

            // Caller ambient transaction is NEVER rolled back by service
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);
        }

        // =====================================================================
        // FLASH-DEF-02-CORRECTION-06 (STAGE N):
        //   CORR-19: Best-Effort Entity Cleanup — All Cleanup Operations Attempted
        //   CORR-20: Strict Case-Sensitive PostgreSQL Constraint Mapping
        // =====================================================================

        [Fact]
        public async Task Corr19_Cleanup_WhenEventDetachmentFails_ProjectionAndFindingRestorationAreStillAttempted()
        {
            var options = new DbContextOptionsBuilder<IsoDbContext>()
                .UseNpgsql("Host=localhost;Database=model_inspection_only;Username=none;Password=none")
                .Options;

            using var context = new ThrowingOnEventEntryContext(options)
            {
                ShouldThrowOnEventEntry = true,
                EventEntryException = new ArgumentException("Simulated entity not in model during event detach")
            };

            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var callerTime = DateTime.UtcNow.AddMinutes(25);

            var assignedEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                OccurredAtUtc = DateTime.UtcNow.AddMinutes(-30),
                IdempotencyKey = "assigned-seq1-key",
                Payload = JsonSerializer.Serialize(new { assignedToUserId = actorId })
            };

            var existingProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.Assigned,
                AssignedToUserId = actorId,
                LatestSequenceNumber = 1,
                LastEventId = assignedEvent.Id,
                UpdatedAtUtc = DateTime.UtcNow.AddMinutes(-30)
            };
            context.AuditFindingActionProjections.Attach(existingProjection);
            // Caller has pending modification on projection
            existingProjection.UpdatedAtUtc = callerTime;
            Assert.Equal(EntityState.Modified, context.Entry(existingProjection).State);

            var existingFinding = CreatePilotHealthCenterFinding(findingId, auditId);
            existingFinding.Status = "Open";
            existingFinding.Description = "Pre-invocation finding note";
            context.AuditFindings.Attach(existingFinding);
            // Caller has pending modification on finding
            existingFinding.Description = "Caller modified pending finding note";
            Assert.Equal(EntityState.Modified, context.Entry(existingFinding).State);

            var originalDbEx = new DbUpdateException("Persistence failed", new Exception());

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () => originalDbEx,
                finding: existingFinding,
                existingProjection: existingProjection,
                existingEvents: new List<AuditFindingActionEvent> { assignedEvent });

            // Invocation modifies projection to PlanSubmitted, then persistence fails
            var thrownEx = await Assert.ThrowsAsync<AggregateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionPlanSubmitted,
                        ActionPlanDetails = "Plan details",
                        IdempotencyKey = "corr19-event-fail-01"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Outer AggregateException retains BOTH original persistence exception and cleanup failure
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, context.EventEntryException));

            // 2. CRITICAL CORR-19 PROOF:
            // Even though event detachment threw ArgumentException, projection restoration was STILL attempted and succeeded!
            Assert.Equal(CapStates.Assigned, existingProjection.CurrentActionState);
            Assert.Equal(callerTime, existingProjection.UpdatedAtUtc);
            Assert.Equal(EntityState.Modified, context.Entry(existingProjection).State);
            Assert.True(context.Entry(existingProjection).Property(p => p.UpdatedAtUtc).IsModified);
            Assert.False(context.Entry(existingProjection).Property(p => p.CurrentActionState).IsModified);

            // 3. Finding restoration was STILL attempted and succeeded!
            Assert.Equal("Open", existingFinding.Status);
            Assert.Equal("Caller modified pending finding note", existingFinding.Description);
            Assert.Equal(EntityState.Modified, context.Entry(existingFinding).State);
            Assert.True(context.Entry(existingFinding).Property(f => f.Description).IsModified);
            Assert.False(context.Entry(existingFinding).Property(f => f.Status).IsModified);
        }

        [Fact]
        public async Task Corr19_Cleanup_WhenProjectionRestorationFails_FindingRestorationIsStillAttempted()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();

            var assignedEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                OccurredAtUtc = DateTime.UtcNow.AddMinutes(-30),
                IdempotencyKey = "assigned-seq1-key-02",
                Payload = JsonSerializer.Serialize(new { assignedToUserId = actorId })
            };

            var existingProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.Assigned,
                AssignedToUserId = actorId,
                LatestSequenceNumber = 1,
                LastEventId = assignedEvent.Id,
                UpdatedAtUtc = DateTime.UtcNow.AddMinutes(-30)
            };
            context.AuditFindingActionProjections.Attach(existingProjection);

            var existingFinding = CreatePilotHealthCenterFinding(findingId, auditId);
            existingFinding.Status = "Open";
            existingFinding.Description = "Pre-invocation finding note";
            context.AuditFindings.Attach(existingFinding);
            // Caller has pending modification on finding
            existingFinding.Description = "Caller modified pending finding note 2";
            Assert.Equal(EntityState.Modified, context.Entry(existingFinding).State);

            var originalDbEx = new DbUpdateException("Persistence failed", new Exception());

            // DetachingProjectionBeforeCleanupCapService detaches projection right before cleanup, causing projection restore to fail
            var service = new DetachingProjectionBeforeCleanupCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () => originalDbEx,
                finding: existingFinding,
                existingProjection: existingProjection,
                existingEvents: new List<AuditFindingActionEvent> { assignedEvent });

            var thrownEx = await Assert.ThrowsAsync<AggregateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionPlanSubmitted,
                        ActionPlanDetails = "Plan details",
                        IdempotencyKey = "corr19-proj-fail-02"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // 1. Both exceptions retained
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(thrownEx.InnerExceptions, ex => ex is InvalidOperationException && ex.Message.Contains("unexpectedly detached"));

            // 2. CRITICAL CORR-19 PROOF:
            // Even though projection restoration failed, finding restoration was STILL attempted and succeeded!
            Assert.Equal("Open", existingFinding.Status);
            Assert.Equal("Caller modified pending finding note 2", existingFinding.Description);
            Assert.Equal(EntityState.Modified, context.Entry(existingFinding).State);
            Assert.True(context.Entry(existingFinding).Property(f => f.Description).IsModified);
            Assert.False(context.Entry(existingFinding).Property(f => f.Status).IsModified);
        }

        [Fact]
        public async Task Corr19_Cleanup_WhenMultipleCleanupOperationsFail_AllFailuresAndOriginalPersistenceAreObservable()
        {
            var options = new DbContextOptionsBuilder<IsoDbContext>()
                .UseNpgsql("Host=localhost;Database=model_inspection_only;Username=none;Password=none")
                .Options;

            using var context = new ThrowingOnEventEntryContext(options)
            {
                ShouldThrowOnEventEntry = true,
                EventEntryException = new ArgumentException("Simulated entity detach failure")
            };

            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();

            var assignedEvent = new AuditFindingActionEvent
            {
                Id = Guid.NewGuid(),
                FindingId = findingId,
                AuditId = auditId,
                SequenceNumber = 1,
                EventType = CapEventTypes.ActionAssigned,
                ActorUserId = actorId,
                OccurredAtUtc = DateTime.UtcNow.AddMinutes(-30),
                IdempotencyKey = "assigned-seq1-key-03",
                Payload = JsonSerializer.Serialize(new { assignedToUserId = actorId })
            };

            var existingProjection = new AuditFindingActionProjection
            {
                FindingId = findingId,
                AuditId = auditId,
                CurrentActionState = CapStates.Assigned,
                AssignedToUserId = actorId,
                LatestSequenceNumber = 1,
                LastEventId = assignedEvent.Id,
                UpdatedAtUtc = DateTime.UtcNow.AddMinutes(-30)
            };
            context.AuditFindingActionProjections.Attach(existingProjection);

            var existingFinding = CreatePilotHealthCenterFinding(findingId, auditId);
            existingFinding.Status = "Open";
            existingFinding.Description = "Pre-invocation finding note";
            context.AuditFindings.Attach(existingFinding);
            existingFinding.Description = "Caller modified pending finding note 3";

            var originalDbEx = new DbUpdateException("Persistence failed", new Exception());

            // DetachingProjectionBeforeCleanupCapService detaches projection, and ThrowingOnEventEntryContext throws on event detach
            var service = new DetachingProjectionBeforeCleanupCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () => originalDbEx,
                finding: existingFinding,
                existingProjection: existingProjection,
                existingEvents: new List<AuditFindingActionEvent> { assignedEvent });

            var thrownEx = await Assert.ThrowsAsync<AggregateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionPlanSubmitted,
                        ActionPlanDetails = "Plan details",
                        IdempotencyKey = "corr19-multi-fail-03"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // All failures and the original persistence exception are observable in InnerExceptions!
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, originalDbEx));
            Assert.Contains(thrownEx.InnerExceptions, ex => ReferenceEquals(ex, context.EventEntryException));
            Assert.Contains(thrownEx.InnerExceptions, ex => ex is InvalidOperationException && ex.Message.Contains("unexpectedly detached"));

            // Finding restoration was STILL attempted and succeeded!
            Assert.Equal("Open", existingFinding.Status);
            Assert.Equal("Caller modified pending finding note 3", existingFinding.Description);
            Assert.Equal(EntityState.Modified, context.Entry(existingFinding).State);
        }

        [Fact]
        public async Task Corr19_Cleanup_ExistingUnrelatedTrackedEntitiesRemainUntouched()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();

            // Unrelated entity in context with pending modifications
            var unrelated = new OrganizationalUnit
            {
                Id = Guid.NewGuid(),
                Code = "HEALTH_CENTER_SUBDEPT",
                NameAr = "قسم فرعي بالمركز الصحي"
            };
            context.Attach(unrelated);
            unrelated.NameAr = "قسم فرعي معدل بواسطة مستخدم آخر";
            Assert.Equal(EntityState.Modified, context.Entry(unrelated).State);

            var originalDbEx = new DbUpdateException("Persistence failed", new Exception());

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true,
                persistBehavior: () => originalDbEx,
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            await Assert.ThrowsAsync<DbUpdateException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = actorId,
                        IdempotencyKey = "unrelated-intact-01"
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            // Unrelated entity remains tracked and in Modified state with its modified values intact
            Assert.Equal(EntityState.Modified, context.Entry(unrelated).State);
            Assert.Equal("قسم فرعي معدل بواسطة مستخدم آخر", unrelated.NameAr);
            Assert.True(context.Entry(unrelated).Property(u => u.NameAr).IsModified);
        }

        [Fact]
        public void Corr20_StrictCaseSensitive_MixedCaseAndUppercaseVariants_MapToNone()
        {
            // Positive: Exact lowercase known names
            var pgExIdemLower = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "idx_cap_events_idempotency");
            var dbExIdemLower = new DbUpdateException("Db error", pgExIdemLower);
            Assert.Equal(CapService.CapUniqueViolationType.IdempotencyKeyConflict, CapService.ClassifyCapUniqueConstraintViolation(dbExIdemLower));

            var pgExSeqLower = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "uq_cap_event_finding_sequence");
            var dbExSeqLower = new DbUpdateException("Db error", pgExSeqLower);
            Assert.Equal(CapService.CapUniqueViolationType.FindingSequenceCollision, CapService.ClassifyCapUniqueConstraintViolation(dbExSeqLower));

            // Negative: Mixed-case variants must map to None
            var mixedVariants = new[]
            {
                "Idx_Cap_Events_Idempotency",
                "idx_Cap_Events_Idempotency",
                "IDX_cap_events_idempotency",
                "Uq_Cap_Event_Finding_Sequence",
                "uq_Cap_Event_Finding_Sequence",
                "UQ_cap_event_finding_sequence"
            };

            foreach (var variant in mixedVariants)
            {
                var pgEx = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: variant);
                var dbEx = new DbUpdateException("Db error", pgEx);
                Assert.True(CapService.IsPostgreSqlUniqueViolation(dbEx));
                Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbEx));

                // Same exact behavior in test adapter
                var simEx = new DbUpdateException("Sim error", new Exception());
                simEx.Data["SqlState"] = "23505";
                simEx.Data["ConstraintName"] = variant;
                Assert.True(TestSimulatedCapExceptionAdapter.IsSimulatedPostgreSqlUniqueViolation(simEx));
                Assert.Equal(CapService.CapUniqueViolationType.None, TestSimulatedCapExceptionAdapter.ClassifySimulatedUniqueViolation(simEx));
            }

            // Negative: Uppercase variants must map to None
            var pgExIdemUpper = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "IDX_CAP_EVENTS_IDEMPOTENCY");
            var dbExIdemUpper = new DbUpdateException("Db error", pgExIdemUpper);
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExIdemUpper));

            var pgExSeqUpper = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "UQ_CAP_EVENT_FINDING_SEQUENCE");
            var dbExSeqUpper = new DbUpdateException("Db error", pgExSeqUpper);
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExSeqUpper));
        }

        [Fact]
        public void Corr20_StrictCaseSensitive_PrefixAndSuffixVariants_MapToNone()
        {
            var prefixSuffixVariants = new[]
            {
                "prefix_idx_cap_events_idempotency",
                "idx_cap_events_idempotency_suffix",
                "prefix_uq_cap_event_finding_sequence",
                "uq_cap_event_finding_sequence_suffix",
                "idx_cap_events_idempotency_v2",
                "uq_cap_event_finding_sequence_old"
            };

            foreach (var variant in prefixSuffixVariants)
            {
                var pgEx = new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: variant);
                var dbEx = new DbUpdateException("Db error", pgEx);
                Assert.True(CapService.IsPostgreSqlUniqueViolation(dbEx));
                Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbEx));
            }
        }

        [Fact]
        public void Corr20_StrictCaseSensitive_Non23505Errors_RemainUnclassified()
        {
            // Exact known constraint name with non-23505 SQLSTATE
            var pgExFk = new Npgsql.PostgresException("fk error", "ERROR", "ERROR", "23503", constraintName: "idx_cap_events_idempotency");
            var dbExFk = new DbUpdateException("Db error", pgExFk);
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExFk));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExFk));

            var pgExSerial = new Npgsql.PostgresException("serial error", "ERROR", "ERROR", "40001", constraintName: "uq_cap_event_finding_sequence");
            var dbExSerial = new DbUpdateException("Db error", pgExSerial);
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExSerial));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExSerial));

            var pgExNotNull = new Npgsql.PostgresException("not null", "ERROR", "ERROR", "23502", constraintName: "idx_cap_events_idempotency");
            var dbExNotNull = new DbUpdateException("Db error", pgExNotNull);
            Assert.False(CapService.IsPostgreSqlUniqueViolation(dbExNotNull));
            Assert.Equal(CapService.CapUniqueViolationType.None, CapService.ClassifyCapUniqueConstraintViolation(dbExNotNull));
        }

        [Fact]
        public async Task Corr20_UnknownGenuine23505_UnderAmbientTx_ProducesAmbientAbort_AndNeverRollsBackCallerTx()
        {
            using var context = CreateModelInspectionContext();
            var findingId = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var idempotencyKey = "mixedcase-abort-01";

            // Genuine 23505 with a mixed-case variant (classified as None under case-sensitive rules)
            var pgExMixed = new Npgsql.PostgresException(
                "duplicate key value violates unique constraint \"Idx_Cap_Events_Idempotency\"",
                "ERROR", "ERROR", "23505",
                constraintName: "Idx_Cap_Events_Idempotency");
            var dbExMixed = new DbUpdateException("Db update failed", pgExMixed);

            var service = new SimulatedConflictCapService(
                context,
                isRelational: true,
                startWithAmbientTransaction: true, // Caller owns ambient transaction!
                persistBehavior: () => dbExMixed,
                finding: CreatePilotHealthCenterFinding(findingId, auditId));

            // Must produce CAP_AMBIENT_TRANSACTION_ABORTED (409)
            var ex = await Assert.ThrowsAsync<CapDomainException>(() =>
                service.SubmitEventAsync(
                    new SubmitCapEventRequest
                    {
                        FindingId = findingId,
                        AuditId = auditId,
                        EventType = CapEventTypes.ActionAssigned,
                        AssignedToUserId = Guid.NewGuid(),
                        IdempotencyKey = idempotencyKey
                    },
                    actorId,
                    new[] { "ROLE_QUALITY_MANAGER" }));

            Assert.Equal(CapErrorCodes.AmbientTransactionAborted, ex.ErrorCode);
            Assert.Equal(409, ex.HttpStatusCode);
            Assert.Same(dbExMixed, ex.InnerException);

            // Caller ambient transaction is NEVER rolled back by service
            Assert.Null(service.LastOwnedTransaction);
            Assert.DoesNotContain("ROLLBACK_TX", service.LifecycleTrace);
        }
    }
}
