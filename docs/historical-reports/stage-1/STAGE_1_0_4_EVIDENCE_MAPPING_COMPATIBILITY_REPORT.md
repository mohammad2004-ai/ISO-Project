# Stage 1.0.4 — Evidence Mapping Backend Compatibility Audit Report

**Document ID:** `ZU-ISO-STAGE-1-0-4-COMPAT-REPORT`  
**Evaluation Date:** October 31, 2026  
**Execution Mode:** Strictly Read-Only Technical Verification  
**Target Subsystems:** Evidence Mapping (`EvidenceController.cs`, `EvidenceService.cs`), Upload Pipeline, Sufficiency Evaluation  
**Subject Under Audit:** Dual-Role Account (`auditor.lead` — Lead Auditor Global + Quality Officer `FAC_IT`) & Blueprint V4 Compatibility

---

## 1. Executive Summary

A comprehensive, line-by-line read-only technical audit of the ASP.NET Core backend codebase was conducted to determine whether the existing backend already supports the dual-role Evidence Mapping authorization contract defined in Blueprint V4.

### Primary Audit Verdict: **FULLY COMPATIBLE WITHOUT BACKEND MODIFICATION**
The existing backend implementation in [backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs) and [backend/ZU.IsoSystem.Api/Services/EvidenceService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) **already enforces the exact dual-role authorization policy specified in Blueprint V4**.

Specifically:
1. `EvidenceService.MapRequirementAsync` and `UploadVersionAsync` strictly enforce that non-Quality Managers can create mappings **only** for audits matching their active Quality Officer unit (`assignedUnitId.Value == audit.OrganizationalUnitId`).
2. Even if a dual-role user is the assigned Lead Auditor for an audit in another unit, the backend evaluates the Quality Officer unit invariant and rejects any mapping attempt with **HTTP 403 Forbidden** (`ForbiddenUnitAccess`).
3. `EvidenceService.EvaluateSufficiencyAsync` strictly enforces that technical sufficiency evaluation requires `mapping.Audit.LeadAuditorUserId == callerUserId`. A dual-role user cannot evaluate sufficiency on audits in their unit led by another auditor.
4. **Conclusion on Scope:** The 13-file implementation scope defined in Blueprint V4 **remains completely sufficient and does not require expansion**. Zero additional backend evidence files need modification.

---

## 2. Actual Backend Authorization Execution Flow

The evidence subsystem utilizes a two-tier authorization architecture spanning the presentation controller and the domain service:

```mermaid
flowchart TD
    subgraph Tier 1: EvidenceController.MapRequirement
        Req["POST /api/v1/evidence/mappings"] --> GetCaller["GetCallerInfo() from JWT Claims"]
        GetCaller --> CheckRole{"Is QM or QO?"}
        CheckRole -- "No (Pure Lead Auditor / Other)" --> Ret403Role["403 Forbidden: ForbiddenRole"]
        CheckRole -- "Yes (QM or QO or Dual-Role)" --> CallSvc["Call _evidenceService.MapRequirementAsync"]
    end

    subgraph Tier 2: EvidenceService.MapRequirementAsync
        CallSvc --> FindAudit["Retrieve Audit from DB"]
        FindAudit --> CheckStatus{"Status == EvidenceCollection?"}
        CheckStatus -- "No" --> Ret422Status["422 Unprocessable: AuditNotInEvidenceCollection"]
        CheckStatus -- "Yes" --> CheckQM{"Is Quality Manager?"}
        
        CheckQM -- "Yes" --> BypassUnit["Bypass Unit Scope Check (Institutional Authority)"]
        CheckQM -- "No (isQualityOfficer == true)" --> FetchAppt["_authService.GetActiveOfficerUnitIdAsync(callerId)"]
        
        FetchAppt --> UnitMatch{"assignedUnitId == audit.OrganizationalUnitId?"}
        UnitMatch -- "No (Different Unit, even if Lead Auditor)" --> Ret403Unit["403 Forbidden: ForbiddenUnitAccess"]
        UnitMatch -- "Yes (Same Unit)" --> CheckDocUnit{"version.Document.UnitId == audit.UnitId?"}
        
        BypassUnit --> CheckDocUnit
        CheckDocUnit -- "No" --> Ret422Doc["422 Unprocessable: DocumentUnitMismatch"]
        CheckDocUnit -- "Yes" --> CheckDup{"Mapping Already Exists?"}
        CheckDup -- "Yes" --> Ret409["409 Conflict: DuplicateRequirementMapping"]
        CheckDup -- "No" --> CreateMapping["Create Mapping (Sufficiency: NotEvaluated)"]
        CreateMapping --> Ret200["200 OK: EvidenceRequirementMappingDto"]
    end
```

### 2.1 Presentation Tier Verification ([EvidenceController.cs#L200-L226](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L200-L226))
```csharp
[HttpPost("mappings")]
public async Task<ActionResult<EvidenceRequirementMappingDto>> MapRequirement([FromBody] CreateEvidenceRequirementMappingRequest request)
{
    var caller = GetCallerInfo();
    // Role Gate: Must have ROLE_QUALITY_MANAGER or ROLE_QUALITY_OFFICER
    if (!caller.IsQualityManager && !caller.IsQualityOfficer)
    {
        return StatusCode(403, new ErrorResponseDto
        {
            ErrorCode = EvidenceErrorCodes.ForbiddenRole,
            Message = "فقط ضابط الجودة أو مدير الجودة يملك صلاحية ربط الأدلة بالمتطلبات."
        });
    }

    var mapping = await _evidenceService.MapRequirementAsync(request, caller.UserId, caller.IsQualityManager, caller.IsQualityOfficer);
    return Ok(mapping);
}
```
- **Pure Lead Auditor:** `IsQualityManager = false`, `IsQualityOfficer = false`. Fails role gate immediately and receives HTTP 403 Forbidden.
- **Dual-Role User (`auditor.lead`):** `IsLeadAuditor = true`, `IsQualityOfficer = true`, `IsQualityManager = false`. Passes role gate because `caller.IsQualityOfficer` is `true`. Execution proceeds to `EvidenceService`.

### 2.2 Domain Service Tier Verification ([EvidenceService.cs#L527-L565](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L527-L565))
```csharp
public async Task<EvidenceRequirementMappingDto> MapRequirementAsync(
    CreateEvidenceRequirementMappingRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer)
{
    var audit = await _db.Audits.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AuditId);
    if (audit == null)
        throw new EvidenceNotFoundException(EvidenceErrorCodes.AuditNotFound, "عملية التدقيق المحددة غير موجودة.");

    // Lifecycle State Invariant
    if (!string.Equals(audit.CurrentStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase))
        throw new EvidenceValidationException(EvidenceErrorCodes.AuditNotInEvidenceCollection, "لا يمكن ربط الأدلة إلا أثناء مرحلة جمع الأدلة (EvidenceCollection).");

    // Unit-Scoped Access Control: Strict Quality Officer Unit Invariant
    if (!isQualityManager && isQualityOfficer)
    {
        var assignedUnitId = await _authService.GetActiveOfficerUnitIdAsync(callerUserId);
        if (!assignedUnitId.HasValue || assignedUnitId.Value != audit.OrganizationalUnitId)
        {
            throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenUnitAccess, "ليس لديك صلاحية ربط أدلة لوحدة أخرى.");
        }
    }
    ...
```
- **The Unit Invariant Guard:** Notice that line 540 evaluates: `if (!isQualityManager && isQualityOfficer)`.
- It performs a database query against `quality_officer_appointments` for `callerUserId` with `appointment_status == 'Active'`.
- If `assignedUnitId != audit.OrganizationalUnitId`, it **unconditionally throws `EvidenceAccessDeniedException` (HTTP 403)**.
- **Crucial Security Observation:** The method **never checks `isLeadAuditor`**. The Lead Auditor role provides **zero bypass** to the unit check. Even if `audit.LeadAuditorUserId == callerUserId`, because `!isQualityManager` is true, the user is strictly evaluated as a Quality Officer constrained to `assignedUnitId`.

---

## 3. Scenario-by-Scenario Compatibility Matrix

The table below contrasts the Blueprint V4 policy requirements against the actual runtime behavior of the existing backend:

| Ref | Audit Scenario & Caller Identity | Required Blueprint V4 Policy | Actual Backend Behavior | Exact Source Location | Status |
| :---: | :--- | :--- | :--- | :--- | :---: |
| **S-01** | `auditor.lead` maps an audit in `FAC_IT` during `EvidenceCollection`. | **PERMITTED (200 OK)** via active QO unit path. | `assignedUnitId` equals `audit.OrganizationalUnitId` (`FAC_IT`). Document unit matches. Mapping succeeds. | `EvidenceService.cs#L540-L546` | **COMPATIBLE** |
| **S-02** | `auditor.lead` maps an audit in `HEALTH_CENTER` where assigned as Lead Auditor. | **REJECTED (403 Forbidden)**. Lead Auditor role alone cannot map evidence. | `assignedUnitId` (`FAC_IT`) $\neq$ `audit.UnitId` (`HEALTH_CENTER`). Throws `ForbiddenUnitAccess` (403). | `EvidenceService.cs#L543-L545` | **COMPATIBLE** |
| **S-03** | `auditor.lead` maps a `FAC_IT` audit in status `Draft` or `Ready`. | **REJECTED (422 Unprocessable)**. Must be in `EvidenceCollection`. | `audit.CurrentStatus != "EvidenceCollection"`. Throws `AuditNotInEvidenceCollection` (422). | `EvidenceService.cs#L535-L538` | **COMPATIBLE** |
| **S-04** | `auditor.lead` evaluates sufficiency on an assigned audit (any unit). | **PERMITTED (200 OK)** via Lead Auditor path. | `isLeadAuditor` is true; `mapping.Audit.LeadAuditorUserId == callerUserId`. Evaluation succeeds. | `EvidenceService.cs#L613-L640` | **COMPATIBLE** |
| **S-05** | `auditor.lead` evaluates sufficiency on a `FAC_IT` audit led by another auditor. | **REJECTED (403 Forbidden)**. Must be assigned Lead Auditor. | `mapping.Audit.LeadAuditorUserId != callerUserId`. Throws `NotAssignedLeadAuditor` (403). | `EvidenceService.cs#L633-L639` | **COMPATIBLE** |
| **S-06** | Pure Lead Auditor (no QO role) attempts to create a mapping. | **REJECTED (403 Forbidden)**. | `!caller.IsQualityManager && !caller.IsQualityOfficer` is true. Controller rejects immediately. | `EvidenceController.cs#L210-L217` | **COMPATIBLE** |
| **S-07** | Pure Quality Officer (`samer.khaled`) maps an audit in `HEALTH_CENTER`. | **PERMITTED (200 OK)** within active unit during Collection. | `assignedUnitId` matches `HEALTH_CENTER`. Mapping succeeds. | `EvidenceService.cs#L540-L546` | **COMPATIBLE** |
| **S-08** | Pure Quality Officer (`samer.khaled`) maps an audit in `FAC_IT`. | **REJECTED (403 Forbidden)**. | `assignedUnitId` (`HEALTH_CENTER`) $\neq$ `audit.UnitId` (`FAC_IT`). Throws `ForbiddenUnitAccess` (403). | `EvidenceService.cs#L543-L545` | **COMPATIBLE** |
| **S-09** | Quality Manager (`qm.dev`) maps an audit in any unit. | **PERMITTED (200 OK)** across institution during Collection. | `isQualityManager` is true; unit invariant bypassed. Document unit matches audit. Mapping succeeds. | `EvidenceService.cs#L540` | **COMPATIBLE** |
| **S-10** | Dual-role user uploads evidence with atomic mapping (`POST /api/v1/evidence/upload`). | **PERMITTED in `FAC_IT`**; **REJECTED outside `FAC_IT`**. | Follows identical `!isQualityManager && isQualityOfficer` unit check at lines 239-246. | `EvidenceService.cs#L239-L246`, `L347-L365` | **COMPATIBLE** |

---

## 4. Scope Compatibility Decision

### Finding
The backend codebase **already contains complete, verified support** for the dual-role authorization model. The presentation and domain tiers in `EvidenceController` and `EvidenceService` strictly isolate mapping authority to Quality Officers of the audited unit, enforce Lead Auditor sufficiency evaluation exclusivity, and prevent cross-unit privilege escalation.

### Scope Confirmation
- **13-File Implementation Scope is Sufficient:** The previously approved 13-file scope does **not** need expansion.
- **Zero Backend Changes in Evidence Subsystem:** Neither `EvidenceController.cs` nor `EvidenceService.cs` requires code changes for Stage 1.
- The 4 backend files requiring modification in Stage 1 remain strictly:
  1. `backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs` (AuditFilterDto authorization fields)
  2. `backend/ZU.IsoSystem.Api/Services/AuditService.cs` (Audits query ownership predicate)
  3. `backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs` (Audits query controller derivation)
  4. `backend/ZU.IsoSystem.Api/Controllers/AuthController.cs` (Regex compatibility rule `^\d{4,6}$`)

---

## 5. Required Documentation Consistency Corrections

The following three documentation discrepancies were identified and must be corrected in the blueprint documents during the next authorized revision:

### Discrepancy 1: F-01 Property Naming Inconsistency
- **Location:** In [STAGE_1_0_IMPLEMENTATION_SCOPE.md](file:///c:/Users/moham/Desktop/ISO%20Frontend/STAGE_1_0_IMPLEMENTATION_SCOPE.md) Section 3 (File Scope Matrix), row F-01 describes the change as:
  `Add [BindNever] server-derived fields: LeadAuditorUserId, AuthorizedUnitId, EnforceOwnershipScope.`
- **Inconsistency:** In Section 4.1 (Backend Data Contracts) and Section 2.3, the property is defined as:
  `public Guid? AuthorizedLeadAuditorUserId { get; internal set; }`
- **Correction:** Row F-01 in Table 3 must be updated to use the canonical name `AuthorizedLeadAuditorUserId` consistently, matching `AuthorizedUnitId`.

### Discrepancy 2: Explicit Dual-Role Cross-Unit Mapping Negative Test (`T-16`)
- **Current Formulation of `T-16`:**
  `- [ ] T-16 (Dual-Role Evidence Mapping Guard): Creating an evidence mapping (POST /api/v1/evidence/mappings) is permitted for FAC_IT audits during EvidenceCollection, but returns HTTP 403 for audits outside FAC_IT.`
- **Clarification Required:** To ensure comprehensive test coverage, `T-16` must explicitly stipulate the negative condition:
  *Creating an evidence mapping for an audit in another unit (e.g. `HEALTH_CENTER`) returns HTTP 403 Forbidden even if `auditor.lead` is the assigned Lead Auditor for that audit.*

### Discrepancy 3: Acceptance Criteria Numbering & Cross-References
- **Status:** Both `STAGE_1_0_IMPLEMENTATION_SCOPE.md` and `STAGE_1_0_1_RECONCILIATION_REPORT.md` contain exactly 25 criteria consistently numbered `T-01` through `T-25`.
- **Minor Table Cross-Reference:** In Table 3 of the implementation scope, row F-11 references `T-FE-ROLE`. This must be updated to reference `T-FE-ROLE-01` / `T-FE-ROLE-02` or directly link to the corresponding navigation criteria for full numbering uniformity.

---

## 6. Safety & Integrity Confirmation

- **Application Source Code & Tests:** 0 files modified or created.
- **Database (`zu_iso_db` & `zu_iso_test_db`):** 0 connections made, 0 writes, 0 updates, 0 inserts, 0 deletes, 0 schema alterations.
- **PostgreSQL Roles & Privileges:** 0 role alterations, 0 grants, 0 revocations.
- **Configurations & Secrets:** 0 modifications to `appsettings.json`, environment variables, or secrets.
- **Version Control:** Zero Git commands executed (`git status`, `git diff`, `git add`, `git commit`, `git checkout`, `git push`).
- **Audit Lifecycle & AI Agents:** Transitions T-03 through T-10 remain strictly disabled; Findings, CAP, and AI agents remain unbuilt.

---

> [!IMPORTANT]
> **FINAL STOP CONDITION**  
> Technical verification is complete and published. In strict adherence to instructions, **no scope documents have been altered yet, and Stage 1 implementation remains completely blocked until explicit user authorization is provided.**
