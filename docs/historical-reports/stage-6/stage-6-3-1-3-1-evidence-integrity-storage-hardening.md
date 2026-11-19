# تقرير تنفيذ وقبول المرحلة 6.3.1.3.1 — سلامة تخزين الأدلة وتصلب التزامن والميزانية التراكمية
# Stage 6.3.1.3.1 — Evidence Integrity & Storage Hardening Acceptance Report

**المشروع:** نظام إدارة الجودة والاعتماد الأكاديمي والتدقيق الداخلي — جامعة الزرقاء (`ZU-ISO-System`)  
**المرحلة:** Stage 6.3.1.3.1 — Evidence Integrity & Storage Hardening  
**الحالة:** منجز بنجاح ومثبت بالاختبارات (Completed & Verified)  
**تاريخ التنفيذ:** 2026-10-31  

---

## 1. ملخص تنفيذي (Executive Summary)

استجابة للملاحظات التشغيلية التي تم رصدها في مراجعة الجاهزية التكاملية (Stage 6.3.1.3.0)، تم في هذه المرحلة إنجاز التصلب الفني الشامل لمنظومة تخزين الأدلة التدقيقية، ومعالجة جذور المشكلات المتعلقة بحساب الميزانية التراكمية والتزامن في إنشاء الإصدارات والتحقق من الطبيعة الفعلية للتخزين المشفر، وذلك وفقاً للضوابط التالية:
1. **تصحيح احتساب الميزانية التراكمية:** تم ربط نسخ الأدلة التدقيقية بعملية التدقيق مباشرة عبر إضافة حقل `audit_id` للكيان `EvidenceVersion`، وتعديل استعلام الميزانية ليحتسب كل نسخة دليل مميزة **مرة واحدة فقط** بغض النظر عن عدد مرات ربطها بمتطلبات المعيار، واحتساب النسخ غير المربوطة بمتطلبات ضمن سقف التدقيق بدقة متناهية.
2. **تصلب التزامن في إنشاء الإصدارات:** تم استبدال الحساب المتسابق البسيط لـ `max(version_number) + 1` بآلية قفل الصفوف الحصرية على مستوى قاعدة البيانات PostgreSQL (`SELECT ... FOR UPDATE`) لكل من سجل التدقيق وسجل الوثيقة بترتيب حتمي مانع للتنازع؛ مما يضمن تسلسلاً فريداً ودقيقاً للإصدارات تحت ضغط الطلبات المتزامنة، مع التراجع التلقائي وحذف الملفات الفيزيائية عند أي فشل.
3. **التحقق من سلوك التشفير الفعلي:** تم فحص طبقة التخزين الفيزيائي وتوثيق أن الملفات تُحفظ كتدفقات ثنائية غير مشفرة برمجياً بامتداد مقنع `.bin` داخل مجلدات معزولة بالـ GUID، مع تصحيح أي ادعاء مضلل بوجود تشفير على مستوى التطبيق، وتوثيق الاعتماد الحالي على التشفير المحيطي لنظام التشغيل والأقراص.
4. **توصيات التعامل مع الملفات اليتيمة:** تقديم تصميم معماري تفصيلي لخدمة مطابقة دورية للتعامل مع أي ملفات قد تنشأ في حالات الانهيار الحرج للنظام مع فترة سماح آمنة وعدم الحذف التلقائي في هذه المرحلة.

---

## 2. جدول الالتزام بالقيود الصارمة (Strict Governance Compliance)

| القيد الصارم | الحالة | البيّنة والتحقق |
| :--- | :---: | :--- |
| **عدم تفعيل T-02 أو T-03 إلى T-10** | ✅ ملتزم | الكود في `AuditService.cs` لا يزال يرمي `TransitionDisabledException` ويعيد HTTP 409 لكافة الانتقالات. |
| **حظر تعديل قاعدة البيانات التشغيلية (`zu_iso_db`)** | ✅ ملتزم | تم فحص `zu_iso_db` مباشرة: 0 تدقيقات، 0 أدلة، 0 انتقالات (سليمة ومعزولة بنسبة 100%). |
| **حظر أوامر Git منعاً باتاً** | ✅ ملتزم | لم يتم تنفيذ أي أمر `git` طوال فترة المرحلة (0 أوامر Git). |
| **قصر التعديلات والاختبارات على قاعدة الاختبار** | ✅ ملتزم | جميع التعديلات والاختبارات تمت على `zu_iso_test_db` بحساب `zu_iso_test_user`. |
| **الحفاظ على حدود الصلاحيات المقرة** | ✅ ملتزم | استمرار حظر مدير الجودة من التقييم، وحصر التقييم بالمدقق الرئيس، وحصر الرفع بضابط الجودة أثناء `EvidenceCollection`. |

---

## 3. تحليل الجذور التأسيسية والمعالجات المنجزة (Root Cause Analysis & Solutions)

### 3.1 احتساب الميزانية التراكمية (Cumulative Storage Budget Accounting)

- **الجذر الأساسي (Root Cause):**
  كان الكود السابق في `EvidenceService.cs` يحسب الحجم التراكمي المستهلك عبر جمع أحجام النسخ من جدول `EvidenceRequirementMappings`:
  ```csharp
  // الكود القديم المعيب
  var currentUsage = await _db.EvidenceRequirementMappings
      .Where(m => m.AuditId == audit.Id)
      .Select(m => m.EvidenceVersion.FileSizeBytes)
      .SumAsync();
  ```
  هذا الأسلوب أدى إلى خللين جوهريين:
  1. إذا تم ربط نسخة دليل واحدة (V1 بحجم 5MB) بمتطلبين (REQ-1 و REQ-2)، كان الاستعلام يحسبها مرتين (10MB بدلاً من 5MB).
  2. إذا رُفعت نسخة دليل لعملية تدقيق دون تحديد متطلب أيزو، لم تكن تُدرج في جدول المراجعات وبالتالي أُفلتت من احتساب الميزانية التراكمية.
- **الحل الهندسي المنفذ:**
  1. إضافة حقل `audit_id` (UUID NULLABLE) في جدول `evidence_versions` مع قيد المفتاح الأجنبي وفهرس `idx_evidence_versions_audit_id`.
  2. تحديث الكيان `EvidenceVersion` في `Entities.cs` و `EvidenceVersionDto` في C# والواجهة الأمامية.
  3. تعديل استعلام احتساب الحجم في `UploadVersionAsync` و `GetAuditEvidenceAsync` ليحسب النسخ المميزة التابعة للتدقيق:
  ```csharp
  // الكود المصحح المعتمد
  var currentUsage = await _db.EvidenceVersions
      .Where(v => v.AuditId == audit.Id || _db.EvidenceRequirementMappings.Any(m => m.AuditId == audit.Id && m.EvidenceVersionId == v.Id))
      .Select(v => v.FileSizeBytes)
      .SumAsync();
  ```
  يضمن هذا الاستعلام:
  - احتساب كل نسخة دليل مميزة تابعة للتدقيق **مرة واحدة فقط**.
  - شمول النسخ المرفوعة دون ربط متطلب في سقف الميزانية التراكمية.
  - بقاء السقف التراكمي الهندسي عند **250 ميجابايت** (`262,144,000` بايت) والملف الفردي عند **15 ميجابايت**.

---

### 3.2 تصلب التزامن في إنشاء الإصدارات (Concurrent Version Hardening)

- **الجذر الأساسي (Root Cause):**
  كان حساب رقم الإصدار التالي يعتمد على استعلام قراءة غير مقفل: `max(version_number) + 1` متبوعاً بحفظ الملف ثم إدراج قاعدة البيانات. عند تزامن 5 طلبات رفع لنفس الوثيقة:
  - تقرأ كافة الطلبات نفس الرقم القديم (مثلاً 1).
  - تحاول جميعها حجز الإصدار (2).
  - ينجح طلب واحد فقط، وتفشل 4 طلبات باستثناء تنازع المفتاح الفريد في قاعدة البيانات `uq_doc_version` مما يتسبب في إرجاع أخطاء غير منضبطة.
- **الحل الهندسي المنفذ:**
  1. تطبيق معاملة قاعدة بيانات صريحة (`BeginTransactionAsync`).
  2. تطبيق أقفال صفوف حصرية على مستوى قاعدة البيانات PostgreSQL (`SELECT ... FOR UPDATE`):
     - أولاً: قفل صف عملية التدقيق `SELECT id FROM audits WHERE id = {0} FOR UPDATE` لتسلسل ومزامنة احتساب الميزانية التراكمية منعاً لتجاوز السقف في اللحظات المتزامنة.
     - ثانياً: قفل صف وثيقة الدليل `SELECT id FROM evidence_documents WHERE id = {0} FOR UPDATE` لتسلسل احتساب أرقام الإصدارات.
  3. بما أن ترتيب القفل ثابت ومحدد (التدقيق أولاً ثم الوثيقة)، فإن احتمالية حدوث قفل متبادل (Deadlock) معدومة تماماً.
  4. تضمن أقفال الصفوف أن الطلبات الخمسة المتزامنة تُنفذ بتسلسل منتظم، بحيث يقرأ كل طلب رقم الإصدار المحكوم ويحصل على أرقام متتالية (`v1, v2, v3, v4, v5`) دون أي تكرار ودون أي تنازع فاشل.
  5. معالجة الإلغاء والتراجع: في حال حدوث أي خطأ في التحقق أو فشل في المعاملة، تتولى كتلة `catch` التراجع عن المعاملة وحذف الملف الفيزيائي المؤقت فوراً.

---

### 3.3 التحقق من سلوك التشفير الفعلي (Verification of Actual Encryption Behavior)

- **فحص مزود التخزين (`LocalFileSystemStorageProvider.cs`):**
  أظهر الفحص الدقيق لأسطر الكود أن الملفات تُكتب مباشرة عبر `fileStream.CopyToAsync(destinationStream)` دون أي معالجة تشفير برمجي على مستوى التطبيق:
  ```csharp
  using (var destinationStream = new FileStream(physicalPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
  {
      await fileStream.CopyToAsync(destinationStream, 81920, cancellationToken);
  }
  ```
- **الحقيقة الهندسية المثبتة:**
  1. **الملفات مخزنة بتنسيق ثنائي صريح (Plaintext Binary Streams)** وليست مشفرة برمجياً.
  2. استخدام الامتداد المقنع `.bin` والمسارات المبنية على معرفات GUID يمنع التنفيذ التلقائي على نظام التشغيل ويمنع الوصول المباشر من الويب، ولكنه **لا يشكل تشفيراً للمحتوى**.
  3. تم تصحيح المخططات والوثائق السابقة بإزالة عبارة `Write Encrypted .bin` واستبدالها بـ `Write Opaque .bin`.
- **التوصية الأمنية:**
  الاعتماد الحالي في حماية الملفات المخزنة يعتمد كلياً على التشفير المحيطي لوحدات التخزين على مستوى نظام التشغيل (OS-level Volume Encryption مثل BitLocker أو LUKS أو التشفير الافتراضي لأقراص السحابة). يُوصى بطرح قرار معماري منفصل لدراسة إدخال تشفير المغلف (Envelope Encryption AES-256) وإدارة المفاتيح المركزية (KMS).

---

### 3.4 إدارة الملفات اليتيمة (Orphaned Files Design Recommendation)

- **نافذة الخطر:**
  في حالات نادرة جداً (مثل انقطاع الطاقة المفاجئ عن الخادم أو إيقاف المعالج قسرياً عبر SIGKILL بين خطوة `SaveAsync` وخطوة `SaveChangesAsync`)، قد يتبقى ملف `.bin` على القرص دون وجود سجل مطابق له في جدول `evidence_versions`.
- **التصميم المعماري الموصى به لخدمة المطابقة:**
  1. إنشاء خدمة خلفية مجدولة دورياً (`EvidenceStorageReconciliationService`).
  2. تقوم الخدمة بمسح المجلد الفيزيائي `storage/evidence/` واستخراج معرفات الإصدارات من أسماء الملفات.
  3. مطابقة المعرفات الفيزيائية مع جدول `evidence_versions`.
  4. تطبيق **فترة سماح أمان (Grace Period لا تقل عن 24 ساعة)** استناداً إلى وقت إنشاء الملف، لاستبعاد أي ملفات قيد الرفع والمعالجة الحالية.
  5. عند وجود ملف يتيم تجاوز فترة السماح:
     - يتم نقله أولاً إلى مجلد عزل مؤقت (`storage/evidence/.quarantine/`).
     - تسجيل بيّنة تدقيقية كاملة في سجلات النظام.
     - لا يتم الحذف النهائي إلا بعد انقضاء مدة حجز العزل (مثلاً 14 يوماً) أو بموافقة مسؤول النظام.
  6. **التزام:** لم يتم تنفيذ الحذف التلقائي في هذه المرحلة وفقاً للتعليمات الصارمة.

---

## 4. قائمة الملفات وتغييرات المخطط (Files Modified & Database Schema Changes)

### 4.1 تعديلات مخطط قاعدة البيانات (Applied to `zu_iso_test_db` Only):
```sql
ALTER TABLE evidence_versions ADD COLUMN IF NOT EXISTS audit_id uuid REFERENCES audits(id) ON DELETE RESTRICT;
CREATE INDEX IF NOT EXISTS idx_evidence_versions_audit_id ON evidence_versions(audit_id);
UPDATE evidence_versions ev
SET audit_id = m.audit_id
FROM evidence_requirement_mappings m
WHERE ev.id = m.evidence_version_id AND ev.audit_id IS NULL;
```

### 4.2 الملفات البرمجية المعدلة:
1. **[`backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs):**
   - إضافة خاصية `AuditId` و `Audit` للكيان `EvidenceVersion`.
2. **[`backend/ZU.IsoSystem.Api/Models/DTOs/EvidenceDtos.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/EvidenceDtos.cs):**
   - إضافة `public Guid? AuditId { get; set; }` إلى `EvidenceVersionDto`.
3. **[`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs):**
   - إدخال معاملة صريحة وأقفال صفوف `SELECT ... FOR UPDATE` في `UploadVersionAsync`.
   - تصحيح استعلام فحص الميزانية التراكمية ليحسب النسخ المميزة التابعة للتدقيق.
   - تصحيح ملخص التدقيق `GetAuditEvidenceAsync` لاحتساب `TotalEvidenceCount` و `TotalFileSizeBytes` بدقة تامة.
   - تمكين تنزيل النسخ التابعة للتدقيق للمدقق الرئيس حتى قبل ربطها بمتطلب.
4. **[`frontend/src/types/api.ts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/types/api.ts):**
   - إضافة `auditId?: string;` إلى واجهة `EvidenceVersionDto`.
5. **[`backend/ZU.IsoSystem.Api.Tests/EvidenceHardeningAndConcurrencyTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceHardeningAndConcurrencyTests.cs) (ملف جديد):**
   - حزمة اختبارات شاملة لاختبار الميزانية والتزامن التنافسي.

---

## 5. نتائج الاختبارات المؤتمتة (Automated Test Execution Results)

### 5.1 اختبارات الميزانية التراكمية والتزامن (`EvidenceHardeningAndConcurrencyTests.cs`):
تم تنفيذ 8 اختبارات متقدمة وجديدة كلياً تغطي كافة متطلبات المرحلة:

| رقم الاختبار | اسم الاختبار | النتيجة | الوصف والتحقق |
| :---: | :--- | :---: | :--- |
| **1** | `StorageBudget_1_OneVersion_MappedToOneRequirement_CountsExactlyOnce` | ✅ ناجح | التحقق من احتساب النسخة المربوطة بمتطلب واحد مرة واحدة بالتمام. |
| **2** | `StorageBudget_2_OneVersion_MappedToMultipleRequirements_CountsExactlyOnce` | ✅ ناجح | **اختبار جوهري:** ربط نفس النسخة بمتطلبين أيزو مختلفين؛ أثبت الاختبار أن عدد النسخ وحجم الميزانية لم يتضاعف إطلاقاً وعُدّت النسخة مرة واحدة فقط. |
| **3** | `StorageBudget_3_VersionWithoutRequirementMapping_IncludedInCumulativeBudget` | ✅ ناجح | **اختبار جوهري:** رفع نسخة دون تمرير أي متطلب أيزو؛ أثبت الاختبار إدراجها واحتساب حجمها ضمن الميزانية التراكمية للتدقيق. |
| **4** | `StorageBudget_4_MultipleDistinctVersions_SummedCorrectly` | ✅ ناجح | رفع نسخ متعددة والتأكد من جمع أحجامها تراكمياً بدقة تامة. |
| **5** | `StorageBudget_5_UploadExceedingSingleFileSize_OrCumulativeBudget_ReturnsAppropriateError` | ✅ ناجح | فحص السقف الحدي للملفات وإرجاع `422 Unprocessable Entity` برمز `FileSizeExceeded`. |
| **6** | `Concurrency_FiveSimultaneousUploads_ToSameDocument_AssignsUniqueSequentialVersions` | ✅ ناجح | **اختبار التزامن الصارم:** إطلاق 5 طلبات رفع متزامنة لنفس الوثيقة في نفس اللحظة عبر خيوط معالجة متوازية؛ نجحت كافة الطلبات الخمسة بنسبة 100% وحصلت على إصدارات متسلسلة فريدة (`v1, v2, v3, v4, v5`) وتطابقت سجلات قاعدة البيانات والملفات الفيزيائية. |
| **7** | `Concurrency_DuplicateContent_ConcurrentUploads_ExactlyOneSucceeds_OtherFailsWith409` | ✅ ناجح | إطلاق طلبين متزامنين بنفس المحتوى تماماً؛ نجح أحدهما برمز 200 ورُفض الآخر برمز `409 Conflict` لمنع التكرار. |
| **8** | `Concurrency_RetryAfterConflict_WithModifiedContent_SucceedsWithNextVersion` | ✅ ناجح | التحقق من سلوك إعادة المحاولة بعد تعارض التكرار، ونجاح الرفع الجديد وتوليد الإصدار التالي. |

### 5.2 الحصيلة الإجمالية لحزم الاختبارات:
- **اختبارات الـ Backend الإجمالية:** **107 ناجح / 0 فاشل / 0 تم تجاوزه** (في زمن 6 ثوانٍ).
- **اختبارات الواجهة الأمامية:** **36 ناجح / 0 فاشل** (عبر 4 ملفات اختبار).
- **بناء الإنتاج للواجهة الأمامية:** بناء نظيف في **758ms** بدون أي أخطاء أو تحذيرات.

---

## 6. التحقق من بقاء الترانزيشن T-02 معطلاً وعزل قاعدة البيانات

1. **حالة الانتقال T-02:**
   - تم التحقق من استمرار تعطيل `T-02` في محرك الانتقالات (`AuditService.cs` السطر 709).
   - تم التحقق من نجاح اختبار `Transition_T02_RemainsStrictlyDisabled_Returns409` الذي يثبت رفض الانتقال برمز `409 Conflict` ورمز الخطأ المؤسسي `TransitionDisabledUnresolvedGovernance`.
2. **عزل قاعدة البيانات التشغيلية `zu_iso_db`:**
   - تم إجراء فحص مباشر على `zu_iso_db`:
     - عدد عمليات التدقيق = `0`.
     - عدد وثائق وإصدارات الأدلة = `0`.
     - عدد سجلات الانتقال = `0`.
   - لم يتم تنفيذ أي تعديل أو كتابة عليها قط.

---

## 7. الخاتمة وحالة التوقف (Conclusion & Stop Condition)

تم استكمال كافة أهداف **المرحلة 6.3.1.3.1** بالكامل ونجاح حزمة الاختبارات الشاملة (107 اختبار خادم و 36 اختبار واجهة).

النظام في أعلى درجات التصلب والسلامة الهندسية، ووفقاً لتعليمات التوقف الصارمة، **نتوقف هنا تماماً دون تفعيل الانتقال T-02 أو الانتقال إلى أي مرحلة لاحقة**، بانتظار مراجعتكم واعتمادكم النهائي.

