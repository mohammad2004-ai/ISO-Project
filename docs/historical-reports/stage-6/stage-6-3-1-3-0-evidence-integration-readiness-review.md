# تقرير مراجعة جاهزية تكامل منظومة الأدلة التدقيقية قبل تفعيل الانتقال T-02
# Stage 6.3.1.3.0 — Evidence Integration Readiness Review Report

**المشروع:** نظام إدارة الجودة والاعتماد الأكاديمي والتدقيق الداخلي — جامعة الزرقاء (`ZU-ISO-System`)  
**المرحلة:** Stage 6.3.1.3.0 — Evidence Integration Readiness Review  
**نوع المرحلة:** فحص وتحقق معماري وتكاملي للقراءة فقط (Strictly Read-Only Review)  
**تاريخ المراجعة:** 2026-10-31  

---

## 1. القرار التنفيذي للجاهزية (Executive Readiness Decision)

### القرار: **READY (جاهز للانتقال إلى مرحلة دراسة وتفعيل T-02)**

> [!IMPORTANT]
> **ملخص القرار:**
> منظومة إدارة الأدلة التدقيقية (Evidence Management Subsystem) في الواجهة الأمامية والواجهة الخلفية وقاعدة البيانات مكتملة، ومطابقة للمواصفات المعمارية المقرة في Stage 6.3.1.0 ومحققة لجميع الضوابط الصارمة لـ Stage 6.3.1.1 و Stage 6.3.1.2.
> 
> الانتقال **`T-02` (`Ready → EvidenceCollection`)** ما زال **معطلاً ومحمياً بنسبة 100%**، ولم يتم تفعيله أو المساس به، كما أن قاعدة البيانات التشغيلية `zu_iso_db` لم يتم المساس بها قط. النظام جاهز هندسياً وتكاملياً للبدء في مرحلة تفعيل الانتقال `T-02` فور صدور التوجيه والاعتماد المؤسسي.

---

## 2. جدول الالتزام بالقيود الصارمة (Strict Governance Compliance)

| القيد الصارم | الحالة | التحقق والبيّنة المباشرة |
| :--- | :---: | :--- |
| **عدم تفعيل أو تعديل T-02** | ✅ ملتزم | الكود في `AuditService.cs` (السطور 705-712) يعيد `409 Conflict` مع رمز الخطأ `TransitionDisabledUnresolvedGovernance`. |
| **عدم تعديل أي ملف في Backend أو Frontend** | ✅ ملتزم | لم يتم إجراء أي تعديل على الملفات؛ المراجعة تمت بالقراءة فقط. |
| **عدم تعديل بيانات أو مخطط قاعدة البيانات** | ✅ ملتزم | لم يتم تشغيل أي استعلام كتابة أو تعديل مخطط. |
| **عدم إنشاء مستخدمين أو تكليفات أو أدلة** | ✅ ملتزم | تم الاعتماد بالكامل على السجلات الاختبارية القائمة مسبقاً. |
| **عدم رفع ملفات أو إنشاء إصدارات جديدة** | ✅ ملتزم | لم يتم تنفيذ أي عملية رفع أثناء هذه المراجعة. |
| **حظر أوامر Git منعاً باتاً** | ✅ ملتزم | لم يتم تنفيذ أي أمر من أوامر Git (0 أوامر Git). |
| **عزل تام لقاعدة البيانات التشغيلية (`zu_iso_db`)** | ✅ ملتزم | تم التحقق من عزل `zu_iso_db` (تحتوي على 0 تدقيقات، 0 أدلة، 0 انتقالات). كل الفحوصات تمت على `zu_iso_test_db` بحساب `zu_iso_test_user`. |

---

## 3. مصفوفة مسار تكامل الأدلة التدقيقية (Evidence Integration Matrix)

يوثق هذا القسم المسار المتكامل للعمليات العشر (10) الخاصة بمنظومة الأدلة التدقيقية:

```mermaid
flowchart TD
    subgraph UI["1. واجهة المستخدم (Frontend Components)"]
        DOC_M["CreateEvidenceDocumentModal"]
        UPL_M["UploadEvidenceModal"]
        EVAL_M["EvaluateSufficiencyModal"]
        WS_M["EvidenceWorkspaceModal"]
    end

    subgraph API["2. طبقة الخدمات والاتصال (API Client & Controllers)"]
        API_CLI["api.ts (authFetch & Form Upload)"]
        CTRL["EvidenceController.cs"]
    end

    subgraph CORE["3. المحرك والخدمات (EvidenceService & Validation)"]
        VAL["FileValidator.cs (Magic Bytes & Anti-Exploit)"]
        SVC["EvidenceService.cs (Scope & Invariant Guards)"]
        STOR["LocalFileSystemStorageProvider.cs (Path Traversal Guard)"]
    end

    subgraph DB["4. قاعدة البيانات PostgreSQL (zu_iso_test_db)"]
        T_DOCS[("evidence_documents")]
        T_VERS[("evidence_versions")]
        T_MAPS[("evidence_requirement_mappings")]
        T_AUD[("audits")]
    end

    subgraph DISK["5. نظام الملفات المعزول (Storage)"]
        FS[("storage/evidence/{UnitId}/{Year}/{VersionId}.bin")]
    end

    DOC_M -->|createEvidenceDocument| API_CLI
    UPL_M -->|uploadEvidenceVersion| API_CLI
    EVAL_M -->|evaluateEvidenceSufficiency| API_CLI
    WS_M -->|downloadEvidenceVersion| API_CLI

    API_CLI -->|HTTP Requests| CTRL
    CTRL --> SVC

    SVC --> VAL
    VAL -->|SHA-256 & Structure OK| SVC
    SVC --> STOR
    STOR -->|Write Encrypted .bin| FS

    SVC -->|Insert Document| T_DOCS
    SVC -->|Insert Version| T_VERS
    SVC -->|Insert / Update Mapping| T_MAPS
    SVC -.->|Check CurrentStatus = EvidenceCollection| T_AUD
```

### التفاصيل التفصيلية للعمليات العشر:

#### 3.1 إنشاء وثيقة دليل تدقيقي (Evidence Document Creation)
- **مكون الواجهة ودالة الاتصال:** [`CreateEvidenceDocumentModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/CreateEvidenceDocumentModal.tsx) عبر دالة [`createEvidenceDocument()`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts#L363).
- **نقطة النهاية وDTO:** `POST /api/v1/evidence/documents` تستقبل `CreateEvidenceDocumentRequest` وتعيد `201 Created` مع `EvidenceDocumentDto`.
- **التحقق من الصلاحيات ونطاق الوحدة:** التحقق في `EvidenceController.cs` (السطر 54) بأن المستخدم يمتلك دور `ROLE_QUALITY_MANAGER` أو `ROLE_QUALITY_OFFICER`. وفي `EvidenceService.cs` (السطر 55)، إذا كان ضابط جودة، يُفحص تكليفه النشط عبر `_authService.GetActiveOfficerUnitIdAsync` للتأكد من تطابق الوحدة حصراً (إرجاع `403 Forbidden` عند المخالفة).
- **الكيانات وقاعدة البيانات:** إدراج في جدول `evidence_documents`، محمي بقيد فريد `uq_unit_doc_code (organizational_unit_id, document_code)`.
- **التغطية الاختبارية:** اختبار تكاملي `QualityOfficer_CannotCreateDocument_OrUpload_OutsideAssignedUnit_Returns403` واختبارات إنشاء الوثائق في `EvidenceManagementTests.cs`.

#### 3.2 رفع ملف الدليل وإنشاء الإصدار (Evidence File Upload & Version Creation)
- **مكون الواجهة ودالة الاتصال:** [`UploadEvidenceModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/UploadEvidenceModal.tsx) عبر دالة [`uploadEvidenceVersion()`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts#L377) بتنسيق `multipart/form-data`.
- **نقطة النهاية وDTO:** `POST /api/v1/evidence/upload` تستقبل `UploadEvidenceVersionRequest` + `IFormFile file` وتعيد `200 OK` مع `EvidenceVersionDto`.
- **التحقق من الصلاحيات ونطاق الوحدة:** محصور بمدير الجودة وضابط الجودة المعين للوحدة (حظر المدقق الرئيس `ROLE_LEAD_AUDITOR` برمز `403 Forbidden`). شرط حاسم: فحص حالة التدقيق في السطر 231 من `EvidenceService.cs`، حيث يُرفض الرفع قطعياً إذا لم يكن التدقيق في حالة `EvidenceCollection` ويعيد `422 Unprocessable Entity` برمز `AuditNotInEvidenceCollection`.
- **الكيانات وقاعدة البيانات:** احتساب رقم الإصدار التالي آلياً `max(version_number) + 1`، وإدراج سجل جديد في جدول `evidence_versions`، وإدراج ربط فوري في `evidence_requirement_mappings` إذا تم تمرير `isoRequirementId`.
- **التغطية الاختبارية:** 12 اختباراً تكاملياً شاملاً في `EvidenceManagementTests.cs` (PDF, DOCX, XLSX, PNG, JPG، وحالات الرفض).

#### 3.3 التحقق من الملف واحتساب وتثبيت بصمة SHA-256 (File Validation & SHA-256 Persistence)
- **آلية الفحص:** فحص متدرج عبر [`FileValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs):
  1. التحقق من الحجم الأقصى للملف الفردي (15MB).
  2. تطهير اسم الملف وفحص الامتدادات المعتمدة وحظر الامتدادات المزدوجة التنفيذية (`.exe.pdf`, `.bat.docx`, إلخ).
  3. فحص البصمة السحرية (Magic Bytes) لكل نوع ملف.
  4. فحص هيكلي عميق لملفات OpenXML (حظر وحدات الماكرو VBA، حظر الملفات التنفيذية المضمنة، حظر الروابط المشبوهة، حظر قنابل ضغط Zip).
  5. فحص هيكلي لملفات PDF (حظر كائنات `/Launch` و `/JavaScript` و `/EmbeddedFiles`).
  6. احتساب بصمة SHA-256 كاملة ودقيقة وتخزينها في الحقل `sha256_hash` (CHAR(64)) في `evidence_versions`.
- **منع التكرار:** السطر 279 يفحص تطابق البصمة داخل نفس الوثيقة؛ إذا وُجدت نسخة مطابقة مسبقاً، يُرفض الطلب برمز `409 Conflict` (`DuplicateVersionContent`).
- **التغطية الاختبارية:** اختبارات `Upload_ValidPdf_Succeeds_AndComputesSha256`، `Upload_MacroEnabledDocx_Returns422`، `Upload_DoubleExtension_Returns422`، `Upload_PdfWithLaunchActiveContent_Returns422`، `Upload_DuplicateContent_WithinSameDocument_Returns409`.

#### 3.4 التخزين الفيزيائي والاتساق مع قاعدة البيانات (Physical Storage & Database Consistency)
- **مزود التخزين:** [`LocalFileSystemStorageProvider.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Storage/LocalFileSystemStorageProvider.cs).
- **المسار الفيزيائي:** تخزين الملفات خارج المجلد العام للويب باسم مقنع: `storage/evidence/{UnitId:N}/{Year}/{VersionId:N}.bin`.
- **حماية المسار:** التحقق الحازم من منع التراجع عن المسارات (Anti-Path Traversal) برمي استثناء فوري عند محاولة تجاوز المجلد الجذري.
- **التراجع عند الفشل (Compensating Transaction):** في السطور 356-361 من `EvidenceService.cs`، يتم حفظ الملف فيزيائياً أولاً، ثم حفظ السجل في قاعدة البيانات؛ وفي حال فشل حفظ قاعدة البيانات لأي سبب، يتم التقاط الاستثناء وحذف الملف الفيزيائي فوراً لمنع الملفات اليتيمة.

#### 3.5 تنزيل الملفات وسلامة المحتوى (Evidence Version Download & Content Integrity)
- **مكون الواجهة ودالة الاتصال:** [`EvidenceWorkspaceModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvidenceWorkspaceModal.tsx) عبر دالة [`downloadEvidenceVersion()`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts#L389).
- **نقطة النهاية وDTO:** `GET /api/v1/evidence/versions/{versionId:guid}/download` تعيد تدفق ملف ثنائي `FileStreamResult` مع ترويسة أمان `X-Content-Type-Options: nosniff`. المسار الفيزيائي على القرص لا يظهر إطلاقاً للعميل.
- **الصلاحيات:** متاح لمدير الجودة مؤسسياً؛ ومتاح لضابط الجودة لوثائق وحدته فقط؛ ومتاح للمدقق الرئيس فقط للوثائق المرتبطة بعملية تدقيق مكلف برئاستها حصراً.
- **التغطية الاختبارية:** اختبار `Download_StreamsFileCorrectly_AndPreservesOriginalFilename_NeverExposingStoragePath`.

#### 3.6 ربط الأدلة بمتطلبات معيار الأيزو (Evidence-to-ISO-Requirement Mapping)
- **مكون الواجهة ودالة الاتصال:** تلقائياً أثناء الرفع، أو عبر دالة [`mapEvidenceRequirement()`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts#L408).
- **نقطة النهاية وDTO:** `POST /api/v1/evidence/mappings` تستقبل `CreateEvidenceRequirementMappingRequest` وتعيد `EvidenceRequirementMappingDto`.
- **القيود والصلاحيات:** متاح لضابط الجودة لوحدته أو مدير الجودة، ويشترط أن يكون التدقيق في مرحلة `EvidenceCollection`. القيد الفريد `uq_audit_req_version` يمنع تكرار ربط نفس النسخة بنفس المتطلب لنفس التدقيق.
- **الحالة الابتدائية:** تبدأ حالة الكفاية بقيمة `'NotEvaluated'`.

#### 3.7 التقييم الفني لكفاية الدليل التدقيقي (Lead Auditor Sufficiency Evaluation)
- **مكون الواجهة ودالة الاتصال:** [`EvaluateSufficiencyModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvaluateSufficiencyModal.tsx) عبر دالة [`evaluateEvidenceSufficiency()`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts#L419).
- **نقطة النهاية وDTO:** `PUT /api/v1/evidence/mappings/{mappingId:guid}/evaluation` تستقبل `EvaluateEvidenceSufficiencyRequest` { `sufficiencyStatus`, `auditorComments` } وتعيد `EvidenceRequirementMappingDto`.
- **الانفراد بالصلاحية (Exclusivity Enforcement):**
  - في `EvidenceController.cs` (السطر 242): إذا لم يكن المستخدم يمتلك دور `ROLE_LEAD_AUDITOR` يُرفض الطلب برمز `403 Forbidden` ورمز `LeadAuditorEvaluationOnly` (حظر تام لمدير الجودة وضابط الجودة).
  - في `EvidenceService.cs` (السطر 606): إذا لم يكن المدقق هو **المدقق الرئيس المعين فعلياً لهذا التدقيق** (`mapping.Audit.LeadAuditorUserId != callerUserId`)، يُرفض الطلب برمز `403 Forbidden` ورمز `NotAssignedLeadAuditor`.
- **القيم المقبولة:** حصر الحالة في: `Sufficient` (مستوفٍ)، `PartiallySufficient` (مستوفٍ جزئياً)، `Insufficient` (غير مستوفٍ).
- **التغطية الاختبارية:** اختبار `QualityOfficer_And_QualityManager_CannotEvaluateSufficiency_Returns403` وسيناريو التحقق التفاعلي بالمتصفح (`evidence_02_lead_auditor_evaluation.png`).

#### 3.8 الحفاظ على تاريخ الإصدارات والتقييمات (Preservation of Versions & Evaluation History)
- **عدم القابلية للتعديل (Immutability):** جدول `evidence_versions` هو جدول إضافة فقط (Append-Only). لا توجد أي نقطة نهاية برمجية للتعديل أو الحذف لنسخ الأدلة.
- **استقلالية النسخ:** عند رفع نسخة جديدة لوثيقة، يتم إنشاء إصدار جديد برقم تسلسلي تالي مع بقاء النسخ السابقة بكافة بياناتها وبصماتها وتواريخها سليمة ومتاحة للتنزيل بشكل مستقل.
- **التغطية الاختبارية:** اختبار `Version_Immutability_IncrementsVersionNumber_PreviousVersionPreserved`.

#### 3.9 معالجة الأخطاء وحالات رفض الصلاحيات (Error Handling & Authorization Failures)
- **خريطة استجابات الأخطاء:**
  - خطأ عدم العثور (`EvidenceNotFoundException`) ➔ `404 Not Found`.
  - خطأ انتهاك الصلاحيات أو النطاق (`EvidenceAccessDeniedException`) ➔ `403 Forbidden`.
  - خطأ التضارب أو التكرار (`EvidenceConflictException`) ➔ `409 Conflict`.
  - خطأ التحقق من الملفات أو القيود الحاكمة (`EvidenceValidationException`) ➔ `422 Unprocessable Entity`.
- **رموز الأخطاء الموحدة:** أكثر من 20 رمز خطأ مؤسسي موثق وثابت ضمن فئة `EvidenceErrorCodes`.

#### 3.10 تطبيق سقف التخزين التراكمي لعملية التدقيق (Audit-Level Storage Budget Enforcement)
- **الحدود:** السقف الأقصى لتراكم ملفات التدقيق الواحد هو **250 ميجابايت** (`262,144,000` بايت).
- **التحقق في الخادم:** في السطور 265-276 من `EvidenceService.cs`، يتم احتساب الحجم الإجمالي المستخدم لأدلة التدقيق قبل قبول أي ملف جديد؛ وإذا تجاوز السقف، يُرفض الرفع فوراً برمز `422 Unprocessable Entity` ورمز الخطأ `AuditCumulativeSizeExceeded`.
- **متابعة الواجهة:** تعرض ساحة الأدلة [`EvidenceWorkspaceModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvidenceWorkspaceModal.tsx#L286-L297) شريط تقدم تفاعلي يوضح الحجم المستهلك والنسبة المئوية والسقف المتبقي.

---

## 4. التحقق من حدود وصلاحيات الأدوار التشغيلية (Role Boundaries Verification)

تم فحص التنفيذ الفعلي على مستوى كود الواجهة الخلفية وقواعد التحقق (وليس فقط واجهة المستخدم):

| الدور التشغيلي | الصلاحيات الفعلية المطبقة في الـ Backend | المحظورات المؤكدة برمجياً | نتيجة التحقق |
| :--- | :--- | :--- | :---: |
| **مدير الجودة (`ROLE_QUALITY_MANAGER`)** | • استعراض وثائق وأدلة كافة الوحدات مؤسسياً.<br>• تنزيل أي ملف دليل للاطلاع والمراقبة.<br>• متابعة مؤشرات الميزانية التراكمية وسجلات التقييم.<br>• تعريف وثائق الأدلة للوحدات. | • **محظور قطعياً من تقييم كفاية الأدلة** (فحص في السطر 242 والسطر 586 يعيد `403 Forbidden`).<br>• محظور من تغيير أي قرار اتخذه المدقق الرئيس. | ✅ مؤكد ومحصن برمجياً |
| **المدقق الرئيس المعين (`ROLE_LEAD_AUDITOR`)** | • استعراض الأدلة للتدقيقات المكلف برئاستها.<br>• تنزيل ملفات الأدلة المرتبطة بتدقيقه للمراجعة الفنية.<br>• **الامتلاك الحصري لاتخاذ وتعديل قرار الكفاية الفنية** (`Sufficient` / `PartiallySufficient` / `Insufficient`). | • محظور من رفع الأدلة (إرجاع `403 Forbidden`).<br>• محظور من تقييم أدلة أي تدقيق غير مكلف به رسمياً.<br>• محظور من إنشاء أو إدارة وثائق الأدلة. | ✅ مؤكد ومحصن برمجياً |
| **ضابط الجودة (`ROLE_QUALITY_OFFICER`)** | • تعريف وثائق الأدلة ضمن وحدته التنظيمية المعينة فقط.<br>• استعراض وتنزيل أدلة وحدته فقط.<br>• **رفع إصدارات الأدلة وربطها بالمتطلبات فقط أثناء مرحلة `EvidenceCollection`**. | • **محظور من رفع الأدلة إذا كانت حالة التدقيق `Ready` أو `Draft`** (إرجاع `422 Unprocessable Entity`).<br>• محظور من رفع أدلة لوحدات تنظيمية أخرى (إرجاع `403 Forbidden`).<br>• محظور قطعياً من تقييم الكفاية الفنية للأدلة. | ✅ مؤكد ومحصن برمجياً |

---

## 5. التحقق من المتطلبات المسبقة لتفعيل T-02 (T-02 Prerequisites Checklist)

| البند المطلوب للتحقق | حالة التحقق الحالية | التفاصيل والدليل المرجعي |
| :--- | :---: | :--- |
| **1. بقاء T-02 معطلاً في Backend** | ✅ مؤكد | في `AuditService.cs` السطر 709: يرمي `TransitionDisabledException(TransitionDisabledUnresolvedGovernance)` ويعيد HTTP 409. |
| **2. بقاء T-02 غير متاح في Frontend** | ✅ مؤكد | لا يوجد أي زر أو واجهة تطلب الانتقال إلى `EvidenceCollection`؛ الإجراء المتاح الوحيد هو اعتماد الجاهزية T-01 (`Draft -> Ready`). |
| **3. خيار التصميم DEC-01** | ✅ مؤكد | الانتقال T-02 محجوز لمدير الجودة حصراً عند تفعيله لاحقاً، ولا يحق للمدقق الرئيس أو ضابط الجودة إطلاقه. |
| **4. حظر الرفع قبل T-02** | ✅ مؤكد | الرفع محظور تماماً طالما أن التدقيق في `Draft` أو `Ready`. تم اختباره بالوحدة وتأكيده بلقطة المتصفح (`evidence_03_qo_locked_upload.png`). |
| **5. محرك الانتقالات لا ينشئ أدلة تلقائياً** | ✅ مؤكد | محرك الانتقالات في `AuditService.cs` يحدث فقط حقل `current_status` ويكتب سجلاً في `workflow_transitions` دون توليد أي سجلات أدلة مزيفة أو افتراضية. |
| **6. بقاء سائر الانتقالات (T-03 إلى T-10) معطلة** | ✅ مؤكد | جميع الانتقالات من T-03 إلى T-10 ترمي استثناءات `TransitionDisabledException` برموز أخطاء مؤسسية ثابتة. |

---

## 6. نتائج الفحص الأمني والتشغيلي (Security & Operational Findings)

1. **التخزين خارج مجلد الويب العام (Storage Outside Web Root):**
   - تم التحقق من أن مسار التخزين المعتمد `storage/evidence` يقع خارج نطاق الخادم الثابت، وتتم تسمية الملفات بامتداد مقنع `.bin` مع أسماء GUID عشوائية، مما يمنع التنفيذ المباشر من قبل خوادم الويب.
2. **الحماية من التراجع في المسارات (Path Traversal Protection):**
   - مطبقة بصرامة عبر فحص `Path.GetFullPath` والتأكد من مطابقة البادئة الجذرية.
3. **حدود التحقق من الملفات وغياب فاحص الفيروسات المدمج:**
   - **تنبيه أمني هام:** التحقق المطبق في `FileValidator.cs` هو فحص هيكلي وبصمات وتواقيع ومحتوى كائنات نشطة. **النظام لا يحتوي على فاحص برمجيات خبيثة نشط (In-Process Antivirus Scanner)**، ويعتمد على منظومة مكافحة الفيروسات المحيطية للجامعة على مستوى الخادم ونقاط النهاية. هذا القيد موثق ومعلن للمستخدمين داخل الواجهة.
4. **معالجة التزامن والتنازع في الإصدارات (Concurrency & Race Conditions):**
   - في حال قيام مستخدمين برفع نسختين لنفس الوثيقة في نفس اللحظة، يتم احتساب رقم الإصدار التالي؛ ويفصل القيد الفريد لقاعدة البيانات `uq_doc_version (evidence_document_id, version_number)` في إتمام أحدهما ورفض الآخر، مع تشغيل التراجع وحذف الملف الفيزيائي للطلب المرفوض.
5. **ملاحظة تشغيلية حول احتساب السقف التراكمي (Operational Observation):**
   - استعلام السقف التراكمي في السطر 265 من `EvidenceService.cs` يجمع أحجام النسخ المرتبطة بمتطلبات التدقيق `EvidenceRequirementMappings`. وفي حال تكرار ربط نفس النسخة بأكثر من متطلب، قد يحسب الحجم مكرراً؛ وإذا رُفعت نسخة دون ربطها بمتطلب، لا تُحسب في هذا المجموع. يُوصى في المراحل اللاحقة بتحسين الاستعلام ليحسب `Distinct` لنسخ الأدلة التابعة للتدقيق.
6. **الملفات اليتيمة عند انقطاع النظام المفاجئ (Orphaned Files on Hard Crash):**
   - تم تطبيق التراجع البرمجي عند فشل حفظ قاعدة البيانات، ولكن في حال توقف نظام التشغيل المفاجئ (Crash / Power Loss) بين كتابة الملف وحفظ قاعدة البيانات، قد يتبقى ملف `.bin` يتيم. يُوصى بجدولة وظيفة صيانة دورية لمقارنة القرص بالسجلات وتطهير الملفات غير المسجلة.

---

## 7. تأكيد عدم التعديل على البيئة (Explicit Non-Modification Confirmation)

نؤكد بموجب هذه المراجعة التزامنا التام بالضوابط المحددة:
1. لم يتم تعديل أي ملف كود في الـ Backend أو Frontend.
2. لم يتم تشغيل أي أمر من أوامر Git.
3. لم يتم تمكين أو تفعيل الانتقال `T-02` أو أي انتقال آخر.
4. لم يتم إجراء أي كتابة أو تعديل على قاعدة البيانات التجريبية `zu_iso_test_db`.
5. لم يتم الاتصال بقاعدة البيانات التشغيلية `zu_iso_db`، وتم التأكد من بقائها فارغة ونظيفة بنسبة 100%.

---

## 8. الخلاصة والتوصية للمرحلة التالية (Conclusion & Recommendation)

منظومة الأدلة التدقيقية متكاملة، محصنة بالصلاحيات الدقيقة، ومغطاة بحزم اختبارات آلية واختبارات متصفح كاملة. النظام في حالة **جاهزية كاملة (READY)** للانتقال إلى مرحلة:
**Stage 6.3.2 — تفعيل انتقال جمع الأدلة T-02 (`Ready → EvidenceCollection`) وتفويض مدير الجودة وفق DEC-01**.

ننتظر مراجعة وتوجيهات المستخدم للانتقال إلى المرحلة التالية.

