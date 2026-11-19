# ZU-ISO-System — Phase 1.7.2.A
# Stage 2: Quality Manager Audit Details — Pre-Implementation Readiness Review
**مشروع:** ZU-ISO-System — Zarqa University (ZU)  
**المرحلة:** Phase 1.7.2.A — Stage 2 (Quality Manager Audit Details)  
**طبيعة المراجعة:** فحص معماري وهندسي استقصائي للقراءة فقط (Read-Only Readiness Review)  
**تاريخ المراجعة:** 30 أكتوبر 2026  
**الحالة:** الجاهزية مؤكدة بالكامل — بانتظار الموافقة الصريحة للبدء في التنفيذ

---

## 1. Executive Summary (الملخص التنفيذي)

أُجريت هذه المراجعة المعمارية المسبقة لتحديد جاهزية بناء صفحة ومكون تفاصيل التدقيق (`Audit Details`) لحساب مدير الجودة (`qm.dev` - Quality Manager) كخطوة ثانية في استراتيجية التنفيذ المتدرج للدفعة 1.7.2.A.

### أهم خلاصات الفحص:
1. **جاهزية الـ Backend:** نقطة النهاية `GET /api/v1/audits/{id}` منفذة ومحققة بالكامل في [`AuditsController.cs` سطر 74-109](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L74-L109). وهي تعيد كائناً غنياً ومتكاملاً من نوع `AuditDetailDto`.
2. **صلاحيات مدير الجودة:** يتمتع مدير الجودة بنطاق مؤسسي شامل (**Institutional-Wide Scope**)، ولا يُطبق عليه قيد حصر الوحدات (Unit-Scoping) المطبق على مسؤولي الجودة؛ مما يتيح له استعراض تفاصيل أي تدقيق على مستوى كافة كليات وعمادات ومراكز الجامعة بأمان تام.
3. **واقع حقل نطاق التدقيق (Scope Description):**  
   - كشفت المراجعة الدقيقة أن حقل `ScopeDescription` يُستقبل عند إنشاء التدقيق في `CreateAuditRequest`، ويُخزن كجزء من بيانات الـ Metadata في سجل الحركة الأول بجدول `workflow_transitions`.
   - **الحقل غير موجود كحقل مباشر في الكيان `Audit` أو في `AuditDetailDto`**. وبالتالي يجب ألا تفترض واجهة التفاصيل وجود حقل مباشر بهذا الاسم، بل تعتمد على الحقول الرسمية المرجعة في الـ Response.
4. **معمارية الواجهة الأمامية:**  
   - التطبيق حالياً يعمل بنظام الصفحة الواحدة (SPA) دون مكتبة توجيه خارجية (`react-router`).
   - أفضل أسلوب لتنفيذ صفحة التفاصيل دون كسر معمارية التطبيق أو فقدان حالة الفلاتر هو بناء **مكون نافذة تفاصيل متقدمة ومنظمة بالأقسام (Structured Modal / Dialog)** تحت اسم [`frontend/src/components/audits/QualityManagerAuditDetails.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditDetails.tsx) بدلاً من النافذة البدائية الحالية.
5. **صفر مساس بالـ Backend وقاعدة البيانات:**  
   المرحلة الثانية لا تتطلب أي تعديل في كود C# أو أي Migration أو أي تغيير في صلاحيات PostgreSQL.

---

## 2. Backend API Inventory (فحص الـ API الخلفي)

### 2.1 نقطة النهاية (Endpoint Details)
- **المسار:** `GET /api/v1/audits/{id:guid}`
- **المتحكم:** [`AuditsController.cs` سطر 74-109](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L74-L109)
- **الحماية:** `[Authorize]` مع فحص الأدوار البرمجي داخل الدالة.
- **الخدمة المسؤولة:** `_auditService.GetAuditByIdAsync(id)` في [`AuditService.cs` سطر 57-111](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L57-L111).
- **الاستعلام وقواعد البيانات:**
  ```csharp
  var a = await _db.Audits
      .Include(x => x.OrganizationalUnit)
      .Include(x => x.IsoStandard)
      .Include(x => x.LeadAuditorUser)
      .Include(x => x.AuditCycle)
      .Include(x => x.Transitions)
          .ThenInclude(t => t.TriggeredByUser)
      .FirstOrDefaultAsync(x => x.Id == id);
  ```

### 2.2 حالات الاستجابة وأكواد HTTP
- `200 OK`: يعيد كائن `AuditDetailDto` متضمناً كافة البيانات وتاريخ الحركات.
- `401 Unauthorized`: عند عدم توفر أو انتهاء صلاحية رمز JWT.
- `404 Not Found`: عند طلب معرّف تدقيق غير موجود في قاعدة البيانات (`message: "عملية التدقيق المحددة غير موجودة"`).
- `403 Forbidden`: عند محاولة مستخدم بدون دور مصرح به، أو محاولة مسؤول جودة الدخول إلى تدقيق لا يخص وحدته النشطة.

---

## 3. DTO Field Mapping (خريطة حقول الـ Response وتوثيق مصادرها)

يعيد الـ API كائناً من نوع `AuditDetailDto` يرث من `AuditItemDto` معرفاً في [`AuditDtos.cs` سطر 39-78](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs#L39-L78). يوضح الجدول التالي كل حقل ومصدره ودرجة أمان وملاءمة عرضه في الواجهة:

| اسم الحقل في الـ DTO | نوع البيانات | المصدر في قاعدة البيانات | حالة توفره في الـ Response | أمان وملاءمة العرض في الواجهة |
| :--- | :--- | :--- | :---: | :--- |
| `Id` | `Guid` | `audits.id` | إلزامي | آمن تماماً؛ يمثل المعرف الحقيقي للتدقيق. |
| `AuditCycleId` | `Guid?` | `audits.audit_cycle_id` | اختياري (قد يكون `null`) | آمن؛ معرّف تقني. |
| `AuditCycleCode` | `string?` | `audit_cycles.code` | اختياري (قد يكون `null`) | آمن؛ يعرض كود الدورة (مثل `CYCLE-2025-2026`) أو «غير محدد». |
| `OrganizationalUnitId` | `Guid` | `audits.organizational_unit_id` | إلزامي | آمن؛ معرّف تقني للوحدة. |
| `OrganizationalUnitCode` | `string` | `organizational_units.code` | إلزامي | آمن؛ كود الوحدة (مثل `FAC_IT`). |
| `OrganizationalUnitNameAr` | `string` | `organizational_units.name_ar` | إلزامي | آمن؛ الاسم العربي للكلية أو العمادة. |
| `OrganizationalUnitNameEn` | `string` | `organizational_units.name_en` | إلزامي | آمن؛ الاسم الإنجليزي للوحدة. |
| `UnitType` | `string` | `organizational_units.unit_type` | إلزامي | آمن؛ تصنيف الوحدة (Faculty, Deanship, Center). |
| `IsoStandardId` | `Guid` | `audits.iso_standard_id` | إلزامي | آمن؛ معرّف المعيار. |
| `StandardCode` | `string` | `iso_standards.code` | إلزامي | آمن؛ كود المعيار (مثل `ISO 9001:2015`). |
| `StandardTitleAr` | `string` | `iso_standards.title_ar` | إلزامي | آمن؛ العنوان العربي الرسمي للمواصفة. |
| `CurrentStatus` | `string` | `audits.current_status` | إلزامي | آمن؛ الحالة التشغيلية الحالية من بين الحالات الـ 9. |
| `StartDate` | `DateTime` | `audits.start_date` | إلزامي | آمن؛ تاريخ بداية أعمال التدقيق. |
| `EndDate` | `DateTime` | `audits.end_date` | إلزامي | آمن؛ تاريخ نهاية أعمال التدقيق. |
| `LeadAuditorUserId` | `Guid?` | `audits.lead_auditor_user_id` | اختياري | آمن؛ معرّف حساب المدقق. |
| `LeadAuditorNameAr` | `string?` | `users.full_name_ar` | اختياري | آمن؛ الاسم الكامل للمدقق الرئيس (أو «غير محدد»). |
| `LeadAuditorEmail` | `string?` | `users.email` | اختياري | آمن؛ البريد الإلكتروني الأكاديمي للتواصل. |
| `ClosureSummary` | `string?` | `audits.closure_summary` | اختياري (`null` قبل الإغلاق) | آمن؛ خلاصة التدقيق يظهر فقط بعد الإغلاق. |
| `FinalComplianceRating`| `string?` | `audits.final_compliance_rating`| اختياري (`null` قبل الإغلاق) | آمن؛ تصنيف المطابقة المعتمد بعد إغلاق التدقيق. |
| `ClosedAtUtc` | `DateTime?`| `audits.closed_at_utc` | اختياري (`null` قبل الإغلاق) | آمن؛ التاريخ والوقت النظامي لاعتماد الإغلاق. |
| `CreatedAtUtc` | `DateTime` | `audits.created_at_utc` | إلزامي | آمن؛ تاريخ ووقت الجدولة والتوثيق بالنظام. |
| `Transitions` | `List<Dto>` | `workflow_transitions` | مصفوفة | آمن؛ سجل الحركات المعتمد (يستخدم خطه الزمني في المرحلة 3). |

> [!IMPORTANT]
> **ملاحظة معمارية حاسمة:** حقل `ScopeDescription` **غير موجود** في كائن `AuditDetailDto`. لا يجوز للواجهة افتراض وجوده، بل يجب عرض معيار الآيزو والوحدة التنظيمية كنطاق رسمي للتدقيق.

---

## 4. Authorization Review (مراجعة الصلاحيات وحماية الوصول)

1. **الوصول لحساب مدير الجودة (`ROLE_QUALITY_MANAGER`):**  
   - الكود في [`AuditsController.cs` سطر 89-96](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L89-L96) يتحقق من:
     ```csharp
     var isQualityManager = User.IsInRole("ROLE_QUALITY_MANAGER");
     ```
   - مدير الجودة يمر بنجاح من فحص الأدوار المصرح لها.
2. **عزل النطاق (Unit Scoping):**  
   - الكود في السطر 99-106 يطبق حصر الوحدة **حصراً** على مسؤول الجودة عندما لا يحمل دور مدير الجودة:
     ```csharp
     if (isQualityOfficer && !isQualityManager && !isLeadAuditor)
     {
         var assignedUnitId = await _authService.GetActiveOfficerUnitIdAsync(userId);
         if (!assignedUnitId.HasValue || audit.OrganizationalUnitId != assignedUnitId.Value)
         {
             return Forbid();
         }
     }
     ```
   - **النتيجة المحققة:** يستطيع حساب مدير الجودة الوصول لتفاصيل تدقيقات كافة كليات وعمادات ومراكز الجامعة دون أي حظر.
3. **الحماية ضد المعرفات غير الصحيحة:**  
   - في حال إرسال GUID غير موجود، يعيد الـ API فوراً `404 Not Found` دون أي تسريب لبيانات أو أخطاء خادم داخلية 500.

---

## 5. Frontend Architecture (معمارية الواجهة الحالية والتحليل البديل)

### 5.1 الوضع الحالي
- دالة الاستدعاء موجودة بالفعل ومحققة في [`frontend/src/services/api.ts` سطر 200](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts#L200):
  ```typescript
  export async function fetchAuditById(id: string): Promise<AuditDetail>
  ```
- في [`App.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx)، يتم حفظ الكائن المسترجع في الحالة:
  ```typescript
  const [selectedAuditDetail, setSelectedAuditDetail] = useState<AuditDetail | null>(null);
  ```
- عند استرجاع البيانات، تعرض نافذة منبثقة بسيطة (مدمجة في `App.tsx` الأسطر 1047-1150) لا تعرض معظم البيانات الحيوية المتاحة في الـ DTO.

### 5.2 مقارنة الخيارات المعمارية لعرض التفاصيل

| المعيار | الخيار أ: صفحة مستقلة عبر Route جديد | الخيار ب: درج جانبي (Slide-over Drawer) | الخيار ج: نافذة تفاصيل متقدمة (Structured Modal Dialog) — **الموصى به** |
| :--- | :--- | :--- | :--- |
| **التوافق مع التطبيق الحالي** | ضعيف؛ يتطلب إضافة `react-router` وإعادة هيكلة التطبيق بالكامل. | متوسط؛ قد يسبب مشاكل في التجاوب على الشاشات المتوسطة والصغيرة. | **ممتاز؛ متوافق 100% مع أسلوب النوافذ المعتمد في المشروع (`ScheduleAuditModal`, `DevLoginModal`).** |
| **الحفاظ على حالة الفلاتر** | يضيع الفلاتر المحددة وموقع التمرير في الجدول عند الانتقال والعودة. | يحافظ على الفلاتر. | **يحافظ تماماً على الفلاتر المحددة وموقع التمرير في جدول التدقيقات.** |
| **سرعة وسلاسة الاستجابة** | تتطلب إعادة تحميل أو تهيئة الصفحة. | سريعة وسلسة. | **فورية؛ تنبثق فور اكتمال استدعاء `fetchAuditById`.** |
| **دعم RTL و LTR** | يتطلب ضبط التوجيه للصفحة. | يتطلب ضبط حركة الانزلاق يميناً ويساراً. | **مبني بنظام Grid و Flexbox المتوافق تلقائياً مع الاتجاهين.** |

> **القرار المعماري الموصى به:** اعتماد **الخيار ج (Structured Modal Dialog)** تحت المكون المستقل [`frontend/src/components/audits/QualityManagerAuditDetails.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditDetails.tsx).

---

## 6. Proposed UI Design (تصور وتنظيم واجهة التفاصيل)

سيتم تنظيم نافذة تفاصيل التدقيق لمدير الجودة في **6 أقسام منظمة وبصرية**، مقتصرة حصراً على الحقول الفعلية المدعومة:

```mermaid
flowchart TD
    Header["ترويسة النافذة: اسم الوحدة + كود المعيار + زر الإغلاق"]
    Sec1["1. هوية التدقيق (Audit Identification)\n- المعرف المرجعي ID (GUID) كامل مع زر النسخ\n- دورة التدقيق (Audit Cycle Code)\n- تاريخ وتوقيت الإنشاء"]
    Sec2["2. المعلومات التنظيمية (Organizational Information)\n- اسم الوحدة التنظيمية (عربي/إنجليزي)\n- كود الوحدة (مثل FAC_IT)\n- تصنيف الوحدة (كلية/عمادة/مركز)"]
    Sec3["3. الجدول الزمني (Audit Schedule)\n- تاريخ البداية (Start Date)\n- تاريخ النهاية (End Date)\n- حساب مدة التدقيق بالأيام"]
    Sec4["4. الحالة والمسؤوليات (Status & Accountability)\n- شارة الحالة الحالية (Current Status Badge)\n- المدقق الرئيس (Lead Auditor Name)\n- البريد الإلكتروني للمدقق"]
    Sec5["5. المعيار المرجعي (Reference Standard)\n- رمز المعيار المرجعي (مثل ISO 9001:2015)\n- العنوان العربي الكامل للمواصفة"]
    Sec6["6. نتائج الإغلاق والاعتماد (Closure & Compliance)\n*يظهر فقط للتدقيقات المغلقة*\n- تاريخ الإغلاق المعتمد\n- التقييم النهائي للامتثال\n- الملخص التنفيذي للإغلاق"]
    Footer["تذييل النافذة: زر إغلاق النافذة"]

    Header --> Sec1
    Sec1 --> Sec2
    Sec2 --> Sec3
    Sec3 --> Sec4
    Sec4 --> Sec5
    Sec5 --> Sec6
    Sec6 --> Footer
```

### الميزات التصميمية:
- **دعم كامل للغتين:** قراءة الأسماء العربية في الوضع العربي والإنجليزية في الوضع الإنجليزي.
- **التوجيه القسري LTR:** للمعرفات التقنية (GUID، التواريخ، البريد الإلكتروني، كود المعيار) لمنع انعكاسها في الواجهة العربية.
- **معالجة القيم الاختيارية:** عرض شارة «غير محدد» أو شرطة هادئة «—» عند غياب أي حقل اختياري دون ترك فراغات مشوهة أو حدوث أخطاء runtime.

---

## 7. Expected File Changes (الملفات المتوقع إنشاؤها وتعديلها في المرحلة 2)

### 7.1 الملف الجديد المسموح بإنشائه:
- [`frontend/src/components/audits/QualityManagerAuditDetails.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditDetails.tsx):  
  مكون مستقل يعرض النافذة المنظمة للأقسام الستة بدقة وأمان عاليين.

### 7.2 الملف الوحيد المسموح بتعديله:
- [`frontend/src/App.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx):  
  استيراد `QualityManagerAuditDetails` واستبدال كود الـ Modal البدائي المدمج (الأسطر 1047-1150) باستدعاء المكون الجديد مع تمرير `selectedAuditDetail` ودالة الإغلاق `onClose={() => setSelectedAuditDetail(null)}`.

### 7.3 ملفات خارج النطاق قطعياً:
- لا تعديل على [`QualityManagerAuditList.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditList.tsx) (المرحلة 1 المعتمدة).
- لا تعديل على الـ Backend (المتحكمات أو الخدمات أو الـ DTOs).
- لا تعديل على قاعدة البيانات (لا Migrations ولا SQL).

---

## 8. Test Plan (خطة الاختبار المسبقة للمرحلة 2)

عند الحصول على الموافقة، سيتم تطبيق خطة التحقق الصارمة التالية:

1. **اختبار فتح تفاصيل تدقيق سليم:**  
   النقر على زر "عرض سجل الحالة" / "Transitions" والتأكد من فتح النافذة المنظمة وعرض المعرف الحقيقي، والوحدة، والدورة، والتواريخ، والمدقق.
2. **اختبار التعامل مع معرف تدقيق غير موجود (404 Handling):**  
   التحقق من إظهار تنبيه لطيف للمستخدم وعدم انهيار الواجهة (Crash).
3. **اختبار فشل الاتصال بالشبكة (Network/API Failure):**  
   محاكاة انقطاع الاتصال والتأكد من التعامل مع الاستثناء برمجياً وعرض رسالة خطأ ملائمة للمستخدم.
4. **اختبار انتهاء صلاحية الجلسة (401 Handling):**  
   التأكد من أن استجابة 401 تؤدي لإظهار نافذة تسجيل الدخول دون ترك الواجهة في حالة معلقة.
5. **اختبار القيم الاختيارية المفقودة (Null Safety):**  
   فحص تدقيق بدون دورة، أو بدون مدقق رئيس، أو غير مغلق، والتأكد من ظهور الشارات البديلة («غير محدد» / «—») بثبات.
6. **التحقق من عزل الصلاحيات ونطاق مدير الجودة (Unit-Scoping Verification):**  
   - التأكد من قدرة `qm.dev` على فتح تدقيقات كافة الكليات.
   - التأكد من أن مسؤول الجودة `qo.it` ممنوع من فتح تدقيقات الوحدات الأخرى ويعيد له الخادم 403.
7. **التحقق من التناسق ثنائي اللغة (RTL/LTR Layout):**  
   التبديل بين العربية والإنجليزية وفحص محاذاة الأقسام والخطوط والأيقونات.
8. **التحقق من عدم تأثر قائمة التدقيقات المعتمدة (Stage 1 Non-Regression):**  
   التأكد من بقاء قائمة التدقيقات والفلاتر وشارات الحالات بكامل وظائفها.
9. **التحقق من عدم تأثر لوحة التحكم وبقية التبويبات (Dashboard & Officers Tab Non-Regression).**
10. **نجاح بناء الواجهة إنتاجياً (Frontend Production Build):**  
    تشغيل `npm run build` والتحقق من تحصيل **0 أخطاء و 0 تحذيرات**.
11. **أدوات أتمتة المتصفح (Browser Automation Readiness):**  
    في حال توفر خادم Dev قيد التشغيل وأدوات DevTools/Playwright، سيتم استخدامها حصراً لقراءة عناصر DOM وعمل فحص بصري (Visual Inspection) دون تنفيذ أي عمليات كتابة أو تعديل على البيانات.

---

## 9. Risks and Dependencies (المخاطر والتبعيات)

| الخطر المحتمل | درجة التأثير | أسلوب الوقاية والتحييد |
| :--- | :---: | :--- |
| **محاولة قراءة حقول غير موجودة بالـ DTO (مثل ScopeDescription)** | عالي | الالتزام الصارم بالخريطة الموثقة للـ Response وعدم تضمين أي حقل غير ممرر بالـ DTO. |
| **كسر فلاتر قائمة التدقيقات المعتمدة** | متوسط | عزل كود التفاصيل كلياً داخل نافذة منبثقة، وتمرير دوال الإغلاق دون التلاعب بحالة الفلاتر. |
| **تشوه المعرفات في الواجهة العربية** | منخفض | فرض خاصية `dir="ltr"` الصريحة لكافة الـ GUIDs والتواريخ والأكواد. |

---

## 10. Final Readiness Recommendation (التوصية النهائية بالجاهزية)

بناءً على اكتمال الـ Backend API، وثبات الصلاحيات المؤسسية لمدير الجودة، واستقرار الواجهة الأمامية وبنائها النظيف:

**نؤكد الجاهزية الهندسية التامة للبدء في تنفيذ المرحلة 2 (Quality Manager Audit Details) فور تلقي موافقتكم الكريمة.**

---
*(تم التوقف التام دون إجراء أي تعديل برمجي أو تنفيذي بانتظار توجيهاتكم وموافقتكم الكريمة).*

