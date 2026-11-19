# ZU-ISO-System — تقرير اعتماد المرحلة 6.3.1.1
# Stage 6.3.1.1 — Backend Evidence Storage & Service Layer Acceptance Report

**المشروع:** نظام إدارة الجودة المؤسسي — جامعة الزرقاء (`ZU-ISO-System`)  
**المرحلة:** Stage 6.3.1.1 — Backend Evidence Storage & Service Layer  
**نوع التنفيذ:** BACKEND IMPLEMENTATION & VERIFICATION  
**الحالة:** تم التنفيذ بنجاح واجتياز كافة الاختبارات بنسبة 100% (99/99 اختبار)  
**المرحلة السابقة:** Stage 6.3.1.0 — Evidence Architecture & Governance Finalization  
**تاريخ الإنجاز:** 31 أكتوبر 2026  

---

## 1. ملخص تنفيذي (Executive Summary)

تم بحمد الله وتوفيقه إنجاز المرحلة التنفيذية الأولى لمنظومة **إدارة وتخزين الأدلة التدقيقية (Evidence Management Subsystem)** بالكامل في الـ Backend وفق المعمارية المعتمدة في Stage 6.3.1.0.

تم بناء وتفعيل:
1. **مزود التخزين المحلي المعزول (`LocalFileSystemStorageProvider`):** لتخزين وإدارة الملفات الفعلية خارج مسار الويب العام مع حماية صارمة ضد هجمات تجاوز المسارات (`Anti-Path Traversal`).
2. **محرك التحقق الأمني والفني متعدد الطبقات (`FileValidator`):** لفحص بصمات البايتات الأولى (`Magic Bytes`)، والتحقق العميق من سلامة حزم OpenXML (Word/Excel)، وحظر الماكرو والملفات التنفيذية والسكريبتات المشبوهة، والتصدي لهجمات القنابل المضغوطة (`Zip Bombs`)، وفحص أوامر التشغيل التنفيذية في ملفات PDF (`/Launch`)، وحساب البصمة التشفيرية `SHA-256`.
3. **طبقة الخدمات ومحرك إدارة الأدلة (`EvidenceService`):** لتطبيق قواعد الحوكمة المؤسسية المعتمدة، وفرز صلاحيات ضباط الجودة والمدققين الرئيسيين ومدير الجودة، وحفظ سجل النسخ المتسلسلة غير القابلة للتعديل (`Immutable Versions`)، مع معالجة آمنة لأي فشل جزئي في الحفظ (`Safe Rollback`).
4. **وحدة التحكم وواجهات برمجة التطبيقات (`EvidenceController`):** إتاحة نقاط نهاية RESTful آمنة لرفع الوثائق، وتنزيلها كبث مباشر (`Stream`)، وربطها بمتطلبات الأيزو، وتقييم كفايتها الفنية مع حجب مسارات التخزين الفيزيائية ومنع مسار الحذف الفيزيائي نهائياً.
5. **حزمة اختبارات تكاملية موسعة:** شملت 19 اختباراً جديداً متخصصاً غطت كافة سيناريوهات الرفع، والفحص الأمني، والرفض، والصلاحيات، والتحقق من بقاء الانتقال `T-02` معطلاً، ليصل إجمالي الاختبارات الناجحة في النظام إلى **99 اختباراً من أصل 99**.

---

## 2. قائمة الملفات التي تم إنشاؤها وتعديلها (Files Changed)

### 2.1 الملفات التي تم إنشاؤها حديثاً (New Files)
1. [`backend/ZU.IsoSystem.Api/Models/Configuration/EvidenceSettings.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Configuration/EvidenceSettings.cs): فئة إعدادات تكوين التخزين والأحجام القصوى والحدود الأمنية.
2. [`backend/ZU.IsoSystem.Api/Common/EvidenceExceptions.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Common/EvidenceExceptions.cs): أكواد الأخطاء والاستثناءات المخصصة لمنظومة الأدلة.
3. [`backend/ZU.IsoSystem.Api/Models/DTOs/EvidenceDtos.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/EvidenceDtos.cs): كائنات نقل البيانات (DTOs) للوثائق، والنسخ، والربط، والتقييم، والملخص.
4. [`backend/ZU.IsoSystem.Api/Services/Storage/IEvidenceStorageProvider.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Storage/IEvidenceStorageProvider.cs): واجهة مزود التخزين المجردة.
5. [`backend/ZU.IsoSystem.Api/Services/Storage/LocalFileSystemStorageProvider.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Storage/LocalFileSystemStorageProvider.cs): تطبيق التخزين المحلي المعزول على القرص.
6. [`backend/ZU.IsoSystem.Api/Services/Validation/IFileValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/IFileValidator.cs): واجهة التحقق الأمني والفني من الملفات.
7. [`backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs): محرك الفحص والتحقق الأمني المتقدم.
8. [`backend/ZU.IsoSystem.Api/Services/IEvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/IEvidenceService.cs): واجهة خدمة إدارة دورة حياة الأدلة.
9. [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs): تطبيق خدمة الأدلة والربط والتحقق من الحوكمة.
10. [`backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs): وحدة تحكم واجهات برمجة التطبيقات للأدلة.
11. [`backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs): فئة الاختبارات التكاملية الشاملة لمنظومة الأدلة.

### 2.2 الملفات التي تم تحديثها (Modified Files)
1. [`backend/ZU.IsoSystem.Api/Program.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Program.cs#L22): تسجيل إعدادات `EvidenceSettings` ومزود التخزين `IEvidenceStorageProvider` وفاحص الملفات `IFileValidator` وخدمة الأدلة `IEvidenceService` في حاوية حقن التبعيات.
2. [`backend/ZU.IsoSystem.Api/appsettings.json`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/appsettings.json): إضافة قسم الإعدادات الافتراضية للتخزين والحدود الأمنية.

---

## 3. عقود واجهات برمجة التطبيقات ونقاط النهاية (API Endpoints & Contracts)

تم بناء وحدة التحكم [`EvidenceController`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs) بنقاط النهاية التالية، مع حماية كل نقطة بالتحقق من صحة JWT والأدوار المصرح بها:

| الدالة والمسار (HTTP Method & Route) | الدور المخول (Authorized Role) | الغرض التشغيلي (Purpose) | كود الاستجابة الناجحة | أكواد الأخطاء المتوقعة |
| :---| :---| :---| :---: | :---|
| `POST /api/v1/evidence/documents` | `ROLE_QUALITY_MANAGER`, `ROLE_QUALITY_OFFICER` (لوحدته فقط) | إنشاء بطاقة وثيقة دليل جديدة لوحدة تنظيمية | `201 Created` | `400`, `403`, `404`, `409` |
| `GET /api/v1/evidence/documents` | كافة الأدوار التشغيلية (وفق النطاق) | استعراض قائمة وثائق الأدلة مع إمكانية التصفية بـ `unitId` | `200 OK` | `403` |
| `GET /api/v1/evidence/documents/{id}` | كافة الأدوار التشغيلية (وفق النطاق) | استعراض تفاصيل بطاقة وثيقة محددة | `200 OK` | `403`, `404` |
| `POST /api/v1/evidence/upload` | `ROLE_QUALITY_OFFICER` (لوحدته)، `ROLE_QUALITY_MANAGER` | رفع نسخة ملف جديدة لوثيقة أثناء حالة `EvidenceCollection` | `200 OK` | `400`, `403`, `404`, `409`, `422` |
| `GET /api/v1/evidence/audits/{auditId}` | مدير الجودة، المدقق الرئيس المكلف، ضابط الجودة للوحدة | استعراض ملخص الأدلة والربط بالمتطلبات لتدقيق معين | `200 OK` | `403`, `404` |
| `GET /api/v1/evidence/versions/{id}/download` | مدير الجودة، المدقق المكلف، ضابط الجودة للوحدة | تنزيل ملف الدليل عبر البث الآمن (`Streaming`) بالاسم الأصلي | `200 OK (Stream)` | `403`, `404` |
| `POST /api/v1/evidence/mappings` | `ROLE_QUALITY_OFFICER` (لوحدته)، `ROLE_QUALITY_MANAGER` | ربط نسخة دليل معتمدة بمتطلب أيزو محدد في تدقيق معين | `200 OK` | `400`, `403`, `404`, `409`, `422` |
| `PUT /api/v1/evidence/mappings/{id}/evaluation` | **`ROLE_LEAD_AUDITOR` حصرياً** | تسجيل التقييم الفني لكفاية الدليل (`Sufficient`, إلخ) | `200 OK` | `400`, **`403`**, `404`, `422` |

> [!IMPORTANT]
> **قاعدة الحظر الصارم للحذف:**  
> التزاماً بالشرط المؤسسي رقم (6)، **لم يتم إنشاء أي نقطة نهاية للحذف الفيزيائي للملفات (`HTTP DELETE`)** في وحدة التحكم، مما يحمي سجل الأدلة والأرشيف التدقيقي من أي تلاعب أو فقدان للبيانات.

---

## 4. تصميم التخزين والتكوين (Storage Design & Configuration)

### 4.1 نمط مزود التخزين المجرد (`Storage Provider Pattern`)
تم تطبيق النمط التجريدي عبر الواجهة [`IEvidenceStorageProvider`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Storage/IEvidenceStorageProvider.cs) مع التطبيق الفعلي [`LocalFileSystemStorageProvider`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Storage/LocalFileSystemStorageProvider.cs):

```mermaid
classDiagram
    class IEvidenceStorageProvider {
        <<interface>>
        +SaveAsync(Stream stream, string relativePath) Task~string~
        +OpenReadAsync(string storagePath) Task~Stream~
        +DeleteAsync(string storagePath) Task
        +ExistsAsync(string storagePath) Task~bool~
        +GetPhysicalPath(string storagePath) string
    }

    class LocalFileSystemStorageProvider {
        -string _rootDirectory
        -ILogger _logger
        +SaveAsync(Stream stream, string relativePath) Task~string~
        +OpenReadAsync(string storagePath) Task~Stream~
        +DeleteAsync(string storagePath) Task
        +ExistsAsync(string storagePath) Task~bool~
        +GetPhysicalPath(string storagePath) string
    }

    IEvidenceStorageProvider <|.. LocalFileSystemStorageProvider : Implements
```

### 4.2 مسار التخزين وحماية الخادم
- تم ضبط المسار الافتراضي في `appsettings.json`: `"EvidenceRootPath": "storage/evidence"`.
- المسار يقع **خارج مسار خادم الويب العام تماماً** (`Outside Web Root`)، مما يمنع الوصول المباشر عبر المتصفح.
- تم تطبيق دالة فحص وتطهير المسار [`GetPhysicalPath`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Storage/LocalFileSystemStorageProvider.cs#L35) التي تعترض أي محاولة لتمرير رموز تجاوز الدليل (`..` أو مسارات جذرية) وتلقي استثناء فورياً `InvalidOperationException`.
- يتم توليد مسار التخزين النسبي برمجياً دون استخدام اسم الملف الأصلي:
  `{organizationalUnitId}/{year}/{versionId}.bin`
- لا يتم إرجاع المسار الفيزيائي في أي رد لـ API إطلاقاً.

---

## 5. ضوابط التحقق الأمني والفني المنفذة فعلياً (Implemented Validation Controls)

خضع محرك التحقق [`FileValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs) لتدقيق أمني صارم، ويطبق الضوابط التالية:

1. **التحقق من التوقيع الرقمي للبايتات الأولى (`Magic Bytes Verification`):**
   - **PDF:** يبدأ بـ `%PDF-` (`0x25, 0x50, 0x44, 0x46`).
   - **PNG:** يبدأ بـ `\x89PNG\r\n\x1a\n` (`0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A`).
   - **JPEG:** يبدأ بـ `0xFF, 0xD8, 0xFF`.
   - **DOCX / XLSX:** يبدأ بتوقيع حزمة Zip (`0x50, 0x4B, 0x03, 0x04`).
   - أي عدم تطابق بين الامتداد والبايتات الأولى يُرفض فوراً بكود `EVIDENCE_INVALID_FILE_SIGNATURE` (422).
2. **فحص حزم OpenXML بعمق (Deep DOCX / XLSX Inspection):**
   - **فحص الماكرو:** حظر ملفات الماكرو (`vbaProject.bin`, `vbaData.xml`, `macrosheet`) وتصريحات `macroEnabled` في `[Content_Types].xml` بكود `EVIDENCE_MACRO_ENABLED_NOT_ALLOWED`.
   - **فحص الملفات التنفيذية المدمجة:** حظر أي ملفات تنفيذية مدمجة (`.exe`, `.dll`, `.bat`, إلخ) بكود `EVIDENCE_EMBEDDED_EXECUTABLE_NOT_ALLOWED`.
   - **فحص الروابط الخارجية المشبوهة:** فحص ملفات `.rels` ورفض أي أهداف تبدأ بـ `javascript:`, `script:`, `vbscript:`, `data:`, `file:` بكود `EVIDENCE_SUSPICIOUS_EXTERNAL_RELATIONSHIP`.
   - **الحماية من القنابل المضغوطة (`Zip Bombs`):** اشتراط ألا يتجاوز عدد العناصر 500 عنصر، وألا يتجاوز الحجم المفكوك 50 ميجابايت، وألا تتجاوز نسبة الضغط `100:1`.
3. **فحص الأوامر التنفيذية في ملفات PDF (`PDF Active-Content Validation`):**
   - مسح دفق بايتات الـ PDF للتحقق من خلوها من أوامر التشغيل الخارجية `/Launch` ورفضها بكود `EVIDENCE_MALICIOUS_ACTIVE_CONTENT`.
4. **توثيق وضع فحص الفيروسات والبرمجيات الخبيثة (Malware Scanning Status):**
   - **إقرار صريح وشفاف:** لا يوجد حالياً برنامج مضاد فيروسات خارجي (مثل ClamAV Daemon أو Windows Defender API) متصل مباشرة بدفق الرفع. الحماية الحالية تعتمد على الفحص الهيكلي متعدد الطبقات وتطهير الأسماء والمسارات وتوليد ملفات `.bin` معزولة خارج مسار الويب.
5. **سلامة المحتوى والتكرار (`SHA-256 Hash`):**
   - احتساب بصمة `SHA-256` للملف بالكامل وتخزينها بصيغة سداسي عشري من 64 محرفاً.
   - منع رفع نفس المحتوى (بصمة متطابقة) لنفس الوثيقة مرتين بكود `EVIDENCE_DUPLICATE_VERSION_CONTENT` (409).
6. **سقف الأحجام:**
   - حد أقصى **15 ميجابايت** للملف الفردي (`EVIDENCE_FILE_SIZE_EXCEEDED`).
   - سقف تراكمي **250 ميجابايت** لأدلة التدقيق الواحد (`EVIDENCE_AUDIT_CUMULATIVE_SIZE_EXCEEDED`).

---

## 6. حوكمة الصلاحيات ودورة حياة التدقيق (Governance & RBAC Verification)

1. **حصرية تقييم الكفاية للمدقق الرئيس (Lead Auditor Exclusivity):**
   - تم التحقق اختبارياً من أن نقطة نهاية تقييم الكفاية `PUT /api/v1/evidence/mappings/{id}/evaluation` ترفض طلبات ضابط الجودة ومدير الجودة وتعيد `403 Forbidden` بكود `EVIDENCE_LEAD_AUDITOR_EVALUATION_ONLY`.
   - تقبل فقط المدقق الرئيس المكلف رسمياً بهذا التدقيق (`audit.LeadAuditorUserId == callerUserId`).
2. **عزل ضباط الجودة (Quality Officer Unit Isolation):**
   - ضابط الجودة يستطيع إدارة الوثائق ورفع الأدلة **فقط ضمن الوحدة التنظيمية المعين فيها بنشاط**.
   - محاولة رفع دليل أو إنشاء وثيقة لوحدة أخرى (مثل المركز الصحي) تُرفض بكود `EVIDENCE_FORBIDDEN_UNIT_ACCESS` (403).
3. **حصر رفع الأدلة بمرحلة جمع الأدلة (`EvidenceCollection`):**
   - أي محاولة رفع ملف لتدقيق في حالة `Draft` أو `Ready` تُرفض فوراً بكود `EVIDENCE_AUDIT_NOT_IN_EVIDENCE_COLLECTION` (422).
4. **عدم قابلية النسخ للتعديل (`Version Immutability`):**
   - عند رفع نسخة ثانية للوثيقة، يُنشأ سجل جديد في `evidence_versions` برقم تصاعدي `VersionNumber = 2` مع ملف فيزيائي مستقل وبصمة مستقلة.
   - تظل النسخة الأولى مؤرشفة وقابلة للتنزيل والتدقيق بشكل مستقل دون أي تعديل في محتواها.

---

## 7. نتائج تنفيذ حزمة الاختبارات الشاملة (Tests Executed & Results)

أُجري فحص كامل لحزمة الاختبارات باستخدام الأداة الرسمية `dotnet test backend/ZU.IsoSystem.Api.Tests`:

```
Test run for C:\Users\moham\Desktop\ISO Frontend\backend\ZU.IsoSystem.Api.Tests\bin\Debug\net10.0\ZU.IsoSystem.Api.Tests.dll (.NETCoreApp,Version=v10.0)
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:    99, Skipped:     0, Total:    99, Duration: 6 s - ZU.IsoSystem.Api.Tests.dll (net10.0)
```

### تفاصيل الاختبارات الـ 19 الجديدة لمنظومة الأدلة:
1. `Upload_ValidPdf_Succeeds_AndComputesSha256`: رفع ملف PDF سليم والتأكد من حساب وتخزين بصمة SHA-256 الصحيحة. (نجح)
2. `Upload_ValidDocx_Succeeds`: رفع ملف DOCX صالح والتحقق من نوع الوسائط والتحقق الهيكلي. (نجح)
3. `Upload_ValidXlsx_Succeeds`: رفع ملف XLSX صالح والتأكد من نجاح حفظه. (نجح)
4. `Upload_ValidPng_Succeeds`: رفع صورة PNG صالحة وتخزينها كشاهد ميداني. (نجح)
5. `Upload_ValidJpeg_Succeeds`: رفع صورة JPEG صالحة وتخزينها. (نجح)
6. `Upload_InvalidSignature_ExtensionMismatch_Returns422`: رفض ملف نصي تم تغيير امتداده إلى `.pdf`. (نجح)
7. `Upload_DoubleExtension_Returns422`: كشف الامتداد المزدوج والملفات التنفيذية المخادعة (`Manual.pdf.exe`). (نجح)
8. `Upload_MacroEnabledDocx_Returns422`: اعتراض ملفات الأوفيس المزودة بماكرو VBA (`vbaProject.bin`). (نجح)
9. `Upload_EmbeddedExecutableInDocx_Returns422`: كشف الملفات التنفيذية المدمجة داخل حزم OpenXML. (نجح)
10. `Upload_SuspiciousRelationshipInDocx_Returns422`: اعتراض الروابط النصية المشبوهة (`javascript:alert(1)`). (نجح)
11. `Upload_PdfWithLaunchActiveContent_Returns422`: اعتراض أوامر تشغيل البرامج الخارجية داخل ملفات الـ PDF (`/Launch`). (نجح)
12. `Upload_DuplicateContent_WithinSameDocument_Returns409`: منع تكرار رفع نفس المحتوى للوثيقة الواحدة استناداً للـ Hash. (نجح)
13. `Upload_WhenAuditNotInEvidenceCollection_Returns422`: منع رفع الأدلة إذا لم يكن التدقيق في حالة `EvidenceCollection`. (نجح)
14. `QualityOfficer_CannotCreateDocument_OrUpload_OutsideAssignedUnit_Returns403`: التحقق من العزل التنظيمي لضابط الجودة. (نجح)
15. `LeadAuditor_CannotUploadEvidence_Returns403`: التحقق من منع المدقق الرئيس من رفع الأدلة لضمان الحيادية. (نجح)
16. `QualityOfficer_And_QualityManager_CannotEvaluateSufficiency_Returns403`: إثبات حصرية التقييم الفني للمدقق الرئيس ورفض تدخل مدير الجودة أو ضابط الجودة. (نجح)
17. `Download_StreamsFileCorrectly_AndPreservesOriginalFilename_NeverExposingStoragePath`: التحقق من بث الملفات بالاسم الأصلي دون كشف المسار الفيزيائي. (نجح)
18. `Version_Immutability_IncrementsVersionNumber_PreviousVersionPreserved`: التحقق من تسلسل النسخ وعدم الكتابة فوق النسخ القديمة. (نجح)
19. `Transition_T02_RemainsStrictlyDisabled_Returns409`: التحقق القطعي من بقاء الانتقال `T-02` معطلاً حتى هذه اللحظة. (نجح)

---

## 8. التحقق من عزل قواعد البيانات (Database & Identity Verification)

### 8.1 هوية الاتصال أثناء الاختبارات
تم تأكيد تشغيل الاختبارات عبر وسيط الحماية الصارم [`TestDatabaseIsolationInterceptor`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/TestWebApplicationFactory.cs#L125):
- **المستخدم المتصل:** `zu_iso_test_user`
- **قاعدة البيانات المستهدفة:** `zu_iso_test_db`

### 8.2 التأكيد القطعي لعزل قاعدة البيانات التشغيلية (`zu_iso_db`)
أظهر الفحص المباشر عبر استعلام `SELECT` لقاعدة البيانات التشغيلية ما يلي:
```sql
SELECT COUNT(*) FROM evidence_documents;            --> 0
SELECT COUNT(*) FROM evidence_versions;             --> 0
SELECT COUNT(*) FROM evidence_requirement_mappings; --> 0
SELECT COUNT(*) FROM audits;                        --> 0
```
> [!IMPORTANT]
> قاعدة البيانات التشغيلية **`zu_iso_db` لم يمسها أي استعلام كتابة، وظلت معزولة وسليمة تماماً (0 سجلات)**.

---

## 9. حالة محرك الانتقالات (Transitions Status Confirmation)

- **الانتقال `T-01` (`Draft` ➔ `Ready`):** مفعّل ويعمل للمدققين ومدير الجودة كما تم اعتماده سابقاً.
- **الانتقال `T-02` (`Ready` ➔ `EvidenceCollection`):** **لا يزال معطلاً تماماً** في محرك الانتقالات [`AuditService.cs#L510`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L510) ويرد بكود `TRANSITION_DISABLED_UNRESOLVED_GOVERNANCE` (409 Conflict)، وقد تم إثبات ذلك اختبارياً في `Transition_T02_RemainsStrictlyDisabled_Returns409`.
- **الانتقالات `T-03` إلى `T-10`:** **معطلة تماماً ومحمية** بكود `TRANSITION_BLOCKED_PENDING_MODULE` أو القرارات الحوكمية.

---

## 10. التوصية للخطوة التالية وشرط التوقف (Next Steps & Stop Condition)

اكتملت المرحلة **Stage 6.3.1.1** بنجاح تام وفق كافة المعايير الهندسية والحوكمية والأمنية المطلوبة.

**الخطوة التالية الموصى بها بعد اعتماد التقرير:**
- **الانتقال إلى Stage 6.3.1.2:** تفعيل الانتقال `T-02` (`Ready -> EvidenceCollection`) حصرياً لمدير الجودة (`ROLE_QUALITY_MANAGER`) في محرك الانتقالات [`AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs) مع التوثيق التزامني والبصمي في `workflow_transitions`.

يتوقف المساعد تماماً الآن بانتظار مراجعة المستخدم للمخرجات وتوجيهه الصريح.

