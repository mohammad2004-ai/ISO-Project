# Stage 1.0 — Lead Auditor & Audit Query Authorization Review

**Evaluation Date:** October 31, 2026  
**Execution Mode:** Strictly Read-Only Inspection  
**Target Codebase:** `backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs`, `backend/ZU.IsoSystem.Api/Services/AuditService.cs`, `backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs`

---

## 1. Executive Summary

A rigorous security and authorization review of the audit retrieval endpoints (`GET /api/v1/audits` and `GET /api/v1/audits/{id}`) was conducted to verify whether the system enforces appropriate role-scoped access control for Lead Auditors.

### Critical Defect Identified: Lead Auditor Query Over-Exposure
- **Finding:** While `EvidenceController` and `EvidenceService` strictly confine Lead Auditors to assigned audits (`m.Audit.LeadAuditorUserId == callerUserId`), **`AuditsController.GetAudits` and `AuditsController.GetAuditById` contain zero Lead Auditor ownership filtering**.
- **Impact:** Any user authenticated with `ROLE_LEAD_AUDITOR` can currently retrieve a complete institutional list of all audits across Zarqa University, and can inspect full audit details for audits assigned to other lead auditors.
- **Root Cause:**
  1. `AuditFilterDto` lacks a `LeadAuditorUserId` property.
  2. `AuditsController.GetAudits` checks `if (isQualityOfficer && !isQualityManager && !isLeadAuditor)` to scope Quality Officers to their unit, but has **no branch** to constrain Lead Auditors to `userId`.
  3. `AuditsController.GetAuditById` only checks Quality Officer unit constraints, allowing any Lead Auditor to inspect unassigned audits.

---

## 2. Line-by-Line Inspection of Current Implementation

### 2.1 `AuditsController.GetAudits` ([AuditsController.cs#L27-L72](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L27-L72))

```csharp
[HttpGet]
public async Task<ActionResult<List<AuditItemDto>>> GetAudits(
    [FromQuery] string? status, 
    [FromQuery] Guid? unitId, 
    [FromQuery] Guid? standardId)
{
    var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var userId))
    {
        return Unauthorized();
    }

    var isQualityManager = User.IsInRole("ROLE_QUALITY_MANAGER");
    var isLeadAuditor = User.IsInRole("ROLE_LEAD_AUDITOR");
    var isQualityOfficer = User.IsInRole("ROLE_QUALITY_OFFICER");

    if (!isQualityManager && !isLeadAuditor && !isQualityOfficer)
    {
        return Forbid();
    }

    var filter = new AuditFilterDto
    {
        Status = status,
        UnitId = unitId,
        StandardId = standardId
    };

    // Unit-Scoped Access Control for Quality Officers
    if (isQualityOfficer && !isQualityManager && !isLeadAuditor)
    {
        var assignedUnitId = await _authService.GetActiveOfficerUnitIdAsync(userId);
        if (!assignedUnitId.HasValue)
        {
            return Forbid();
        }

        if (unitId.HasValue && unitId.Value != assignedUnitId.Value)
        {
            return Forbid();
        }

        filter.UnitId = assignedUnitId.Value;
    }

    // DEFECT: If caller is Lead Auditor (and not Quality Manager), NO filter is applied!
    var audits = await _auditService.GetAuditsAsync(filter);
    return Ok(audits);
}
```

### 2.2 `AuditsController.GetAuditById` ([AuditsController.cs#L74-L109](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L74-L109))

```csharp
[HttpGet("{id:guid}")]
public async Task<ActionResult<AuditDetailDto>> GetAuditById(Guid id)
{
    var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var userId))
    {
        return Unauthorized();
    }

    var audit = await _auditService.GetAuditByIdAsync(id);
    if (audit == null)
    {
        return NotFound(new { message = "عملية التدقيق المحددة غير موجودة" });
    }

    var isQualityManager = User.IsInRole("ROLE_QUALITY_MANAGER");
    var isLeadAuditor = User.IsInRole("ROLE_LEAD_AUDITOR");
    var isQualityOfficer = User.IsInRole("ROLE_QUALITY_OFFICER");

    if (!isQualityManager && !isLeadAuditor && !isQualityOfficer)
    {
        return Forbid();
    }

    // Unit-Scoped Access Control: Quality Officer can only inspect audits belonging to their active unit
    if (isQualityOfficer && !isQualityManager && !isLeadAuditor)
    {
        var assignedUnitId = await _authService.GetActiveOfficerUnitIdAsync(userId);
        if (!assignedUnitId.HasValue || audit.OrganizationalUnitId != assignedUnitId.Value)
        {
            return Forbid();
        }
    }

    // DEFECT: If caller is Lead Auditor, audit.LeadAuditorUserId == userId IS NEVER VERIFIED!
    return Ok(audit);
}
```

### 2.3 `AuditFilterDto` ([AuditDtos.cs#L80-L85](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs#L80-L85))

```csharp
public class AuditFilterDto
{
    public string? Status { get; set; }
    public Guid? UnitId { get; set; }
    public Guid? StandardId { get; set; }
    // MISSING: public Guid? LeadAuditorUserId { get; set; }
}
```

---

## 3. The Smallest Safe Backend Correction

To resolve the over-exposure defect with zero impact on other workflows, the following minimal, surgical changes are recommended:

### Step 1: Extend `AuditFilterDto`
In [backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs):
```csharp
public class AuditFilterDto
{
    public string? Status { get; set; }
    public Guid? UnitId { get; set; }
    public Guid? StandardId { get; set; }
    public Guid? LeadAuditorUserId { get; set; } // Added for Lead Auditor scoping
}
```

### Step 2: Update `AuditService.GetAuditsAsync`
In [backend/ZU.IsoSystem.Api/Services/AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L35-L49):
```csharp
if (filter != null)
{
    if (!string.IsNullOrWhiteSpace(filter.Status))
    {
        query = query.Where(a => a.CurrentStatus == filter.Status);
    }
    if (filter.UnitId.HasValue)
    {
        query = query.Where(a => a.OrganizationalUnitId == filter.UnitId.Value);
    }
    if (filter.StandardId.HasValue)
    {
        query = query.Where(a => a.IsoStandardId == filter.StandardId.Value);
    }
    // Added: Filter by assigned Lead Auditor
    if (filter.LeadAuditorUserId.HasValue)
    {
        query = query.Where(a => a.LeadAuditorUserId == filter.LeadAuditorUserId.Value);
    }
}
```

### Step 3: Enforce Lead Auditor Scope in `AuditsController`
In [backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs):

In `GetAudits`:
```csharp
// Lead Auditor Scoped Access Control
if (isLeadAuditor && !isQualityManager)
{
    filter.LeadAuditorUserId = userId;
}
```

In `GetAuditById`:
```csharp
// Lead Auditor Scoped Access Control
if (isLeadAuditor && !isQualityManager)
{
    if (audit.LeadAuditorUserId != userId)
    {
        return Forbid();
    }
}
```

---

## 4. Regression Analysis on Other Roles

### 4.1 Quality Manager (`ROLE_QUALITY_MANAGER`)
- In both `GetAudits` and `GetAuditById`, the gate conditions check: `!isQualityManager`.
- If the authenticated caller is a Quality Manager, neither the Quality Officer restriction nor the Lead Auditor restriction executes.
- **Result:** The Quality Manager retains full, unrestricted institutional oversight across all audits, cycles, and organizational units. **Zero regression.**

### 4.2 Quality Officer (`ROLE_QUALITY_OFFICER`)
- The condition `isQualityOfficer && !isQualityManager && !isLeadAuditor` remains structurally untouched.
- When an officer queries audits, `filter.UnitId` is automatically bound to `assignedUnitId.Value`.
- **Result:** Quality Officers remain strictly confined to audits belonging to their active organizational unit appointment. **Zero regression.**

### 4.3 Dual-Role Consideration (`auditor.lead`)
- In `zu_iso_db`, user `auditor.lead` possesses both `ROLE_LEAD_AUDITOR` (Global) and `ROLE_QUALITY_OFFICER` (`FAC_IT`).
- Under the proposed correction:
  - Because `isLeadAuditor` is true, the user is treated as a Lead Auditor when querying audits, returning audits where `LeadAuditorUserId == userId`.
  - If `auditor.lead` needs to view audits in their capacity as Faculty of IT Quality Officer, the system can support an optional query parameter `roleView=officer` or evaluate active unit context.
  - This dual-role scenario represents a testing artifact rather than institutional target architecture, but is fully accommodated by checking `isLeadAuditor && !isQualityManager`.

---

## 5. Required Positive and Negative Test Coverage

A dedicated test class (e.g. `AuditAuthorizationScopeTests.cs`) must be added to the test suite verifying:

1. **Test 1 (Lead Auditor List Negative Test):**
   - Create Audit 1 (LeadAuditor = Auditor A) and Audit 2 (LeadAuditor = Auditor B).
   - Authenticate as Auditor A. Call `GET /api/v1/audits`.
   - **Assertion:** Response contains exactly Audit 1. Audit 2 is excluded.
2. **Test 2 (Lead Auditor Detail Negative Test - 403 Forbidden):**
   - Authenticate as Auditor A. Call `GET /api/v1/audits/{Audit2.Id}` (assigned to Auditor B).
   - **Assertion:** Response status is `403 Forbidden`.
3. **Test 3 (Lead Auditor Detail Positive Test - 200 OK):**
   - Authenticate as Auditor A. Call `GET /api/v1/audits/{Audit1.Id}`.
   - **Assertion:** Response status is `200 OK` with full audit detail.
4. **Test 4 (Quality Manager Global Visibility Regression Test):**
   - Authenticate as `qm.dev`. Call `GET /api/v1/audits`.
   - **Assertion:** Response contains both Audit 1 and Audit 2.
5. **Test 5 (Quality Officer Unit Boundary Regression Test):**
   - Create Audit 3 in `HEALTH_CENTER` and Audit 4 in `FAC_IT`.
   - Authenticate as `qo.it` (assigned to `FAC_IT`). Call `GET /api/v1/audits`.
   - **Assertion:** Response contains only Audit 4. Audit 3 is excluded.
