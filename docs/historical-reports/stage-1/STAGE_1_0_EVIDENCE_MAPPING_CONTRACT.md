# Stage 1.0 — Evidence Requirement Mapping Contract & Architecture Review

**Evaluation Date:** October 31, 2026  
**Execution Mode:** Strictly Read-Only Inspection  
**Endpoints Inspected:** `POST /api/v1/evidence/mappings`, `POST /api/v1/evidence/upload`, `PUT /api/v1/evidence/mappings/{id}/evaluation`  
**Components Inspected:** `EvidenceController.cs`, `EvidenceService.cs`, `api.ts`, `EvidenceWorkspaceModal.tsx`, `UploadEvidenceModal.tsx`

---

## 1. Executive Summary

This report establishes the complete technical specification of the Evidence Requirement Mapping subsystem in the ZU-ISO-System.

### Key Inspection Results
1. **Fully Implemented Backend Contract:** The backend exposes a secure, validated endpoint `POST /api/v1/evidence/mappings` implemented in [EvidenceController.cs#L199](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs#L199) and [EvidenceService.cs#L527](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L527).
2. **Dual Mapping Capability:** In addition to the dedicated endpoint, `POST /api/v1/evidence/upload` supports an optional `isoRequirementId` parameter which automatically links uploaded evidence to an ISO requirement in an atomic database transaction.
3. **Strict Governance & Role Boundaries:**
   - **Quality Manager & Quality Officer:** Only roles authorized to create requirement mappings.
   - **Lead Auditor:** Explicitly forbidden from creating mappings (`403 Forbidden`). The Lead Auditor conducts the audit and evaluates sufficiency; allowing them to map evidence would violate ISO 19011 auditor independence principles.
4. **The Frontend Disconnect:**
   - `frontend/src/services/api.ts` defines `mapEvidenceRequirement(...)` on line 425.
   - However, **zero UI components call this function**. Neither [EvidenceWorkspaceModal.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvidenceWorkspaceModal.tsx) nor [UploadEvidenceModal.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/UploadEvidenceModal.tsx) provides a form, modal, or dropdown to create mappings.

---

## 2. Exact API Contract: `POST /api/v1/evidence/mappings`

### 2.1 Request Specification
- **HTTP Method:** `POST`
- **Route:** `/api/v1/evidence/mappings`
- **Authentication:** `Bearer <JWT>` (Required)
- **Content-Type:** `application/json`

#### Request Payload (`CreateEvidenceRequirementMappingRequest`)
```json
{
  "auditId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "isoRequirementId": "7cb74457-3a95-46eb-8094-916d1ba1f1ec",
  "evidenceVersionId": "4bf71e72-6807-4235-9781-64d5c9e47260"
}
```

#### Field Validations
- `auditId`: UUID, Required (`[Required(ErrorMessage = "معرف عملية التدقيق إلزامي")]`).
- `isoRequirementId`: UUID, Required (`[Required(ErrorMessage = "معرف متطلب الأيزو إلزامي")]`).
- `evidenceVersionId`: UUID, Required (`[Required(ErrorMessage = "معرف نسخة الدليل إلزامي")]`).

---

### 2.2 Response Specification
- **Success Status:** `200 OK`
- **Content-Type:** `application/json`

#### Response Payload (`EvidenceRequirementMappingDto`)
```json
{
  "id": "e88a38a7-3ce9-4a0b-a19f-b7a4216892e1",
  "auditId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "isoRequirementId": "7cb74457-3a95-46eb-8094-916d1ba1f1ec",
  "requirementCode": "4.1",
  "requirementDescriptionAr": "فهم المنظمة وسياقها",
  "evidenceVersionId": "4bf71e72-6807-4235-9781-64d5c9e47260",
  "evidenceDocumentId": "91a18c64-4e42-4f32-a521-6d7ef3209587",
  "documentCode": "HC-POL-001",
  "documentTitle": "سياسة ضبط الجودة وإدارة العيادات",
  "versionNumber": 1,
  "originalFileName": "Quality_Policy_v1.pdf",
  "fileSizeBytes": 2048500,
  "mimeType": "application/pdf",
  "sha256Hash": "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
  "sufficiencyStatus": "NotEvaluated",
  "reviewedByUserId": null,
  "reviewedByNameAr": null,
  "reviewedAtUtc": null,
  "auditorComments": null,
  "createdAtUtc": "2026-10-31T17:50:00Z"
}
```

---

### 2.3 Error Handling & Status Codes

| HTTP Status | Error Code (`errorCode`) | Condition / Trigger | Message (Arabic) |
| :---: | :--- | :--- | :--- |
| **400** | `INVALID_REQUEST` | Missing or non-UUID values in payload | تفاصيل التحقق من صحة المدخلات |
| **401** | `UNAUTHORIZED` | Missing or expired JWT Bearer token | غير مصرح |
| **403** | `ForbiddenRole` | Caller does not have `ROLE_QUALITY_MANAGER` or `ROLE_QUALITY_OFFICER` | فقط ضابط الجودة أو مدير الجودة يملك صلاحية ربط الأدلة بالمتطلبات. |
| **403** | `ForbiddenUnitAccess` | Quality Officer's active unit does not match `audit.OrganizationalUnitId` | ليس لديك صلاحية ربط أدلة لوحدة أخرى. |
| **404** | `AuditNotFound` | `auditId` does not match any record | عملية التدقيق المحددة غير موجودة. |
| **404** | `IsoRequirementNotFound` | `isoRequirementId` does not match any record | متطلب الأيزو المحدد غير موجود. |
| **404** | `VersionNotFound` | `evidenceVersionId` does not match any record | نسخة الدليل المحددة غير موجودة. |
| **409** | `DuplicateRequirementMapping` | Version already mapped to requirement in this audit | تم ربط هذه النسخة بهذا المتطلب مسبقاً لهذا التدقيق. |
| **422** | `AuditNotInEvidenceCollection` | `audit.CurrentStatus != 'EvidenceCollection'` | لا يمكن ربط الأدلة إلا أثناء مرحلة جمع الأدلة (EvidenceCollection). |
| **422** | `DocumentUnitMismatch` | Evidence document's unit != audit's unit | وثيقة الدليل لا تنتمي لنفس وحدة التدقيق. |

---

## 3. Verification of Core Workflow Rules

```mermaid
flowchart TD
    Req["POST /api/v1/evidence/mappings"] --> Auth{"Authenticated?"}
    Auth -- "No" --> Ret401["401 Unauthorized"]
    Auth -- "Yes" --> Role{"Role Check: QM or QO?"}
    
    Role -- "Lead Auditor / Other" --> Ret403["403 Forbidden: LeadAuditor Cannot Map"]
    Role -- "QM or QO" --> UnitCheck{"Is QO? Check Assigned Unit"}
    
    UnitCheck -- "Mismatch" --> Ret403U["403 Forbidden: Unit Mismatch"]
    UnitCheck -- "QM or Valid QO" --> AuditStatus{"Audit Status == EvidenceCollection?"}
    
    AuditStatus -- "No" --> Ret422S["422 Unprocessable: Must be in EvidenceCollection"]
    AuditStatus -- "Yes" --> DocUnit{"Document.UnitId == Audit.UnitId?"}
    
    DocUnit -- "No" --> Ret422D["422 Unprocessable: Document Unit Mismatch"]
    DocUnit -- "Yes" --> Dup{"Composite Mapping Exists?"}
    
    Dup -- "Yes" --> Ret409["409 Conflict: Duplicate Mapping"]
    Dup -- "No" --> Insert["Insert into evidence_requirement_mappings (Sufficiency: NotEvaluated)"]
    Insert --> Ret200["200 OK: EvidenceRequirementMappingDto"]
```

### 3.1 Who May Create Mappings
- **Quality Manager:** Permitted globally across all audits and all units.
- **Quality Officer:** Permitted strictly within audits belonging to their actively assigned organizational unit (`assignedUnitId.Value == audit.OrganizationalUnitId`).
- **Lead Auditor:** **Strictly Forbidden** (`403 Forbidden`). The Lead Auditor's authority is limited exclusively to technical sufficiency evaluation via `PUT /api/v1/evidence/mappings/{id}/evaluation`.

### 3.2 Which Evidence Versions May Be Mapped
- Any version associated with an `EvidenceDocument` whose `OrganizationalUnitId` equals the audit's `OrganizationalUnitId`.
- The version does **not** need to have been created specifically for this audit. Pre-existing organizational unit documents from prior cycles or general repositories may be linked, enabling document re-use across audits within the same department.

### 3.3 Lifecycle Timing & Status Enforcement
- Mappings may only be created when `audit.CurrentStatus == 'EvidenceCollection'`.
- Attempting to map evidence during `Draft`, `Ready`, `Assessment`, or `QualityReview` returns HTTP 422 (`AuditNotInEvidenceCollection`).

### 3.4 Version Updates and Replacement Mechanics
- Composite uniqueness is enforced at the database level: `(audit_id, iso_requirement_id, evidence_version_id)`.
- If Version 1 is mapped, and Version 2 is uploaded, mapping Version 2 creates a second mapping record.
- **Current Technical Limitation:** The backend currently provides **no delete or unmap endpoint** (`DELETE /api/v1/evidence/mappings/{id}`). Once a version is mapped, it remains in the audit's evidence summary unless the Lead Auditor evaluates it or an unmap endpoint is implemented.

---

## 4. Frontend Integration Deficiencies & Remediation

### 4.1 Deficiencies in Current Components
1. **`UploadEvidenceModal.tsx`:**
   - Contains inputs for `selectedDocId`, file input, and `revisionReason`.
   - **Missing:** Does not provide an ISO Requirement selector, leaving the backend's automatic mapping capability unused during upload.
2. **`EvidenceWorkspaceModal.tsx`:**
   - Contains two tabs: `'documents'` and `'mappings'`.
   - Under the `'mappings'` tab:
     - If `mappings.length === 0`: Shows an empty state illustration with text *"لا توجد متطلبات مرتبطة بأدلة بعد."*
     - If mappings exist: Renders a table with evaluation buttons for the Lead Auditor.
     - **Missing:** Zero action buttons exist to open a "Map Evidence to Requirement" dialog.

### 4.2 Proposed Stage 1 Frontend Blueprint
To enable the end-to-end evidence workflow in Stage 1:
1. **Create `MapRequirementModal.tsx`:**
   - Allows Quality Officers to select:
     - An ISO Requirement from the audit's standard.
     - An Evidence Document and Version from the unit's repository.
   - Submits payload to `api.ts#mapEvidenceRequirement`.
2. **Add "Map Requirement" Button:**
   - In `EvidenceWorkspaceModal.tsx` under the `'mappings'` tab:
     - Render an "Add Mapping" button (`ربط متطلب بدليل`) visible only when `canUpload` is true (`audit.currentStatus === 'EvidenceCollection'` and caller is QM or unit QO).
3. **Optional Upload Mapping Integration:**
   - Add an optional dropdown in `UploadEvidenceModal.tsx` allowing the user to select an ISO requirement during file upload, leveraging `form.append('isoRequirementId', reqId)`.
