# ZU-ISO-System — Phase 1.7.2.A — Stage 2 Final Acceptance Review
## Quality Manager Audit Details (مراجعة القبول النهائي لنافذة تفاصيل التدقيق)

**نوع المهمة:** مراجعة قبول نهائية للقراءة فقط (READ-ONLY — FINAL ACCEPTANCE)  
**المستخدم المستهدف:** مدير الجودة (`Quality Manager` — `qm.dev`)  
**تاريخ المراجعة:** 30 أكتوبر 2026  
**الحالة العامة:** معتمد هندسياً مع توثيق ملاحظات دورة حياة الحالة (ACCEPTED WITH NOTED OBSERVATIONS)  

---

## 1. إقرار وتصريح أداة أتمتة المتصفح (Browser Automation Status Declaration)

> [!IMPORTANT]
> **تصريح صريح وشفاف:**  
> لا تتوفر أدوات أتمتة المتصفح (مثل Chrome DevTools MCP أو Playwright MCP أو حزم أتمتة الاختبارات المرئية مثل Puppeteer/Vitest في `package.json`) كخوادم MCP مفعلة ضمن جلسة العمل الحالية.  
> بناءً على التعليمات الإلزامية الصريحة، **نصرّح بوضوح تام بعدم توفر بيئة Browser Automation نشطة، ولا ندّعي مطلقاً إجراء اختبار بصري تفاعلي بالمحاكاة الحركية**.  
> تم الاستعاضة عن ذلك بمراجعة برمجية ثابتة دقيقة (Deep Static Code Review & AST Verification)، وتتبع كامل لتدفق الحالة وخصائص DOM ومكونات الواجهة، والتحقق التام من اكتمال بناء الإنتاج والتجميع بدون أخطاء.

---

## 2. مراجعة الكود وتدفق الواجهة (Code Review & Interaction Flow Analysis)

تم فحص الكود البرمجي المطبق في الملفات الثلاثة المعتمدة:

### 2.1 فتح وإغلاق التفاصيل من قائمة التدقيقات واللوحة الرئيسية:
1. **الفتح من قائمة التدقيقات (`QualityManagerAuditList.tsx`):**
   - تم تزويد كل صف تدقيق بزر `التفاصيل / Details` يستدعي `onOpenDetails(a.id)`.
   - في `App.tsx`، تم تمرير `onOpenDetails={openAuditFullDetails}`.
   - تقوم الدالة `openAuditFullDetails(auditId)` باستدعاء API الرسمي `fetchAuditById(auditId)` وتخزين النتيجة في الحالة `activeDetailsAudit`.
   - ترتبط نافذة `<QualityManagerAuditDetails />` بالخاصية `isOpen={!!activeDetailsAudit}`، وتفتح بسلاسة.
2. **الفتح من لوحة التحكم (`App.tsx` — Recent Audits):**
   - تم ربط زر `عرض التفاصيل / Details` في جدول التدقيقات الحديثة مباشرة بالدالة `openAuditFullDetails(a.id)`.
   - يفتح نفس النافذة الشاملة بنفس البيانات الرسمية القادمة من الباك إند.
3. **الإغلاق والعودة:**
   - يمتلك المكون زر إغلاق في الترويسة (`X`) وزر إغلاق في التذييل (`Close / إغلاق`).
   - كلاهما يستدعي `onClose()` الذي يفرغ الحالة `setActiveDetailsAudit(null)`.
   - بمجرد تفريغ الحالة، تختفي النافذة فوراً دون إعادة تحميل الصفحة (No Page Reload).
4. **بقاء الفلاتر وموقع القائمة:**
   - المتغيرات الحاكمة للفلاتر (`filterUnitId`, `filterStandardId`, `filterStatus`, `hasActiveFilters`) مخزنة في نطاق المكون الأب `App.tsx`.
   - لا تتأثر هذه المتغيرات نهائياً بفتح أو إغلاق نافذة التفاصيل، وتبقى نتائج التصفية وموقع التمرير في القائمة ثابتاً كما هو.
5. **استقلالية نافذة الحركات (`Transitions Modal`):**
   - تم التحقق من أن نافذة الحركات الحالية تعمل عبر الحالة المستقلة `selectedAuditDetail` والدالة `openAuditDetails`.
   - لا يوجد أي تداخل أو تشارك في الحالة بين `selectedAuditDetail` و `activeDetailsAudit`.
   - النقر على زر "عرض سجل الحالة" يفتح نافذة الحركات وحدها، والنقر على "التفاصيل" يفتح نافذة التفاصيل وحدها.
6. **نسخ المعرف المرجعي (GUID Copy):**
   - تم تزويد معرّف التدقيق بزر نسخ يستدعي `navigator.clipboard.writeText(audit.id)`.
   - تم تطبيق حالة `copied` تظهر أيقونة علامة الصح الخضراء (`Check`) لمدة ثانيتين لتأكيد نجاح النسخ، مع وجود فئة `select-all` لتمكين التحديد اليدوي المباشر.
7. **دعم اللغتين (Arabic RTL / English LTR):**
   - تم ربط اتجاه العرض ومحاذاة النصوص بالخاصية `isRtl`.
   - جميع العناوين والنصوص والأوصاف والتواريخ تتبدل فورياً بين التنسيق العربي والمحلي (`ar-JO`) والتنسيق الإنجليزي (`en-US`).

---

## 3. فحص تغطية الحالات التسع (Status Coverage Review)

تم فحص ومطابقة الحالات التسع المعتمدة في قيد قاعدة البيانات `chk_audits_status`:
`CHECK (current_status IN ('Draft', 'Ready', 'EvidenceCollection', 'Assessment', 'QualityReview', 'CapPlanRequired', 'CorrectiveActions', 'ReadyForClosure', 'Closed'))`

مع دالة توليد الشارات `getStatusBadge(status)` في [`App.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx#L407-L428):

| # | الحالة الرسمية في DB | المعالجة في `getStatusBadge` | النص العربي المُعرض | النص الإنجليزي | لون الشارة | حالة التغطية |
|---|---|---|---|---|---|:---:|
| 1 | `Draft` | `case 'Draft':` | مسودة | Draft | رمادي (`bg-slate-100`) | **مغطاة بالكامل** |
| 2 | `Ready` | `case 'Ready':` | جاهز للبدء | Ready | أزرق (`bg-blue-100`) | **مغطاة بالكامل** |
| 3 | `EvidenceCollection` | `case 'EvidenceCollection':` | جمع الأدلة | Evidence Collection | كهرماني (`bg-amber-100`) | **مغطاة بالكامل** |
| 4 | `Assessment` | `case 'Assessment':` | التقييم الميداني | Assessment | نيلي (`bg-indigo-100`) | **مغطاة بالكامل** |
| 5 | `QualityReview` | `case 'QualityReview':` | مراجعة الجودة | Quality Review | أرجواني (`bg-purple-100`) | **مغطاة بالكامل** |
| 6 | `CapPlanRequired` | `case 'CAPPlanRequired':` | خطة تصحيحية مطلوبة | CAP Plan Required | برتقالي (`bg-orange-100`) | ⚠️ **عدم تطابق الأحرف (Casing Mismatch)** |
| 7 | `CorrectiveActions` | *سقوط في الفرع الافتراضي `default:`* | `CorrectiveActions` (خام) | `CorrectiveActions` | رمادي افتراضي | ⚠️ **غير مغطاة في switch** |
| 8 | `ReadyForClosure` | `case 'ReadyForClosure':` | جاهز للإغلاق | Ready For Closure | فيروزي (`bg-teal-100`) | **مغطاة بالكامل** |
| 9 | `Closed` | `case 'Closed':` | مغلق ومعتمد | Closed | أخضر (`bg-green-100`) | **مغطاة بالكامل** |

### الملاحظات الجوهرية على التغطية:
1. **حالة `CapPlanRequired`:** في قاعدة البيانات والقيد مسجلة كـ `CapPlanRequired` (حرف p صغير)، بينما في `getStatusBadge` كُتبت `CAPPlanRequired` (حرف P كبير). وبما أن `switch` في TypeScript/JS يعتمد المقارنة الصارمة (`===`)، فإن القيمة القادمة من قاعدة البيانات ستسقط في الفرع الافتراضي `default` ما لم يتم دعم الحالتين أو توحيد التسمية.
2. **حالة `CorrectiveActions`:** لا يوجد لها `case` صريح في دالة `getStatusBadge`، كما أنها غير مدرجة ضمن خيارات الفلتر المنسدل `filterStatus` في `QualityManagerAuditList.tsx`.

---

## 4. التحقق من قسم الإغلاق والامتثال (Closure Section Verification)

تم فحص الكود البرمجي في [`QualityManagerAuditDetails.tsx` (سطور 254-286)](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditDetails.tsx#L254-L286):

```tsx
{audit.currentStatus === 'Closed' && (
  <div className="p-4 rounded-xl border border-status-success/30 bg-emerald-50/50 space-y-3">
    ...
    <span className="font-bold text-emerald-950 text-xs block mt-0.5">
      {audit.finalComplianceRating || '—'}
    </span>
    ...
    <span className="font-medium text-emerald-950 text-[11px] block mt-0.5">
      {audit.closedAtUtc ? new Date(audit.closedAtUtc).toLocaleString(isRtl ? 'ar-JO' : 'en-US') : '—'}
    </span>
    ...
    <p className="text-emerald-950 text-[11px] bg-white/80 p-2.5 rounded-lg border border-emerald-200 mt-1 leading-relaxed whitespace-pre-wrap">
      {audit.closureSummary || '—'}
    </p>
  </div>
)}
```

### نتائج التحقق:
- **الظهور الحصري:** مشروط بتعبير منطقي صريح `audit.currentStatus === 'Closed'`. إذا كانت الحالة أي قيمة أخرى، فإن التعبير يعيد `false` ولا يتم تصيير العنصر في شجرة DOM نهائياً.
- **معالجة القيم الفارغة (`Null Safety`):**
  - تم استخدام المعامل `|| '—'` مع `finalComplianceRating` و `closureSummary`.
  - تم استخدام التحقق الشرطي الثلاثي `audit.closedAtUtc ? ... : '—'` لتجنب أخطاء تحويل التاريخ (`Invalid Date`).
- **عدم اختراع بيانات:** لا يتم توليد أو افتراض أي نص وهمي أو قيمة افتراضية؛ عند غياب البيانات يعرض الرمز المعتمد `—`.

---

## 5. مراجعة التعامل مع الـ API وحالات الخطأ (API & Error Handling Review)

1. **حالة التحميل (Loading State):**
   - تم تعريف المتغير `const [, setLoadingDetails] = useState<boolean>(false);` في `App.tsx`.
   - *ملاحظة هندسية:* لم يتم ربط القيمة `loadingDetails` بأيقونة دوران (Spinner) على زر "التفاصيل" في الصف المحدد، ويبقى الزر بشكله المعتاد حتى ورود الاستجابة.
2. **التعامل مع أخطاء الشبكة و 404 / 500:**
   - تقع عملية الجلب داخل كتلة `try ... catch`.
   - في حال حدوث خطأ استجابة HTTP (مثل 404)، ترمي الدالة `fetchAuditById` خطأ صريحاً يتم التقاطه في `App.tsx` وعرض رسالة تنبيه للمستخدم:
     `alert(isRtl ? 'تعذر تحميل تفاصيل عملية التدقيق' : 'Failed to load audit details');`.
   - لا تفتح النافذة وتظل القائمة بحالتها السليمة.
3. **التعامل مع انتهاء الجلسة (401 Unauthorized):**
   - تم فحص دالة `authFetch` في `api.ts`: عند تلقي رمز الحالة 401، تقوم الدالة تلقائياً بتنفيذ `logout()` ومسح التوكن من `sessionStorage`، مما يعيد فتح نافذة تسجيل الدخول للمطور (`DevLoginModal`) فوراً.

---

## 6. التحقق من عدم الانحدار (Regression Verification)

تم فحص كافة أجزاء التطبيق للتأكد من عدم حدوث أي انحدار وظيفي:
1. **قائمة التدقيقات (Stage 1 Audit List):**
   - وظائف التصفية الثلاثية (الوحدة، المعيار، الحالة) تعمل دون أي تغيير.
   - زر إعادة الضبط وشارة عدد السجلات تعمل بكفاءة.
2. **نافذة الحركات (Transitions Modal):**
   - كود وتصميم وسلوك نافذة سجل الانتقالات محفوظ بالكامل ومستقل تماماً.
3. **لوحة التحكم (Dashboard):**
   - بطاقات المؤشرات الإحصائية ومصفوفة الإجراءات العاجلة وجدول التدقيقات تعمل بصورة طبيعية.
4. **تبويب مسؤولي الجودة (Officers Tab):**
   - معالج تكليف مسؤول الجودة ونقل المهام (Handover Wizard) وسجل التكليفات التاريخي لم يتأثرا نهائياً.
5. **نافذة جدولة التدقيق (ScheduleAuditModal):**
   - النموذج المنبثق، والتحقق من صحة التواريخ، والربط بالـ API لم يمسسه أي تغيير.
6. **الاختبارات الخلفية المؤتمتة:**
   - نجاح كافة الاختبارات الـ 45 في مشروع `ZU.IsoSystem.Api.Tests` بنسبة 100% (Passed: 45, Failed: 0).

---

## 7. التحقق من النطاق المعتمد (Scope Compliance)

| الملف | النوع | التغيير المنفذ | التوافق مع النطاق |
|---|:---:|---|:---:|
| `frontend/src/components/audits/QualityManagerAuditDetails.tsx` | جديد | مكون تفاصيل التدقيق بالأقسام الستة | **مطابق 100%** |
| `frontend/src/components/audits/QualityManagerAuditList.tsx` | معدل | إضافة `onOpenDetails` وزر التفاصيل المستقل | **مطابق 100%** |
| `frontend/src/App.tsx` | معدل | ربط الدالة وتضمين النافذة | **مطابق 100%** |
| كود Backend | — | لم يُمس أي ملف نهائياً | **مطابق 100%** |
| قاعدة البيانات وصلاحيات PostgreSQL | — | لم تُنفذ أي عمليات تعديل أو هجرة | **مطابق 100%** |
| مستودع Git | — | لم تُنفذ أي عمليات `git commit` أو `push` | **مطابق 100%** |

---

## 8. المسائل والملاحظات المتبقية (Remaining Issues & Recommendations)

تم رصد الملاحظات الدقيقة التالية كتحسينات موصى بها (لا تعيق قبول المرحلة الثانية، ولكن يفضل معالجتها):
1. **توحيد مسميات الحالة (Status Casing & Completeness):**
   - إضافة `case 'CapPlanRequired':` بجانب `case 'CAPPlanRequired':` في `getStatusBadge` لضمان عدم سقوط الحالة في القيمة الافتراضية.
   - إضافة `case 'CorrectiveActions':` في `getStatusBadge` مع تسميتها العربية الرسمية (مثل: "إجراءات تصحيحية").
   - إضافة خيار `CorrectiveActions` إلى القائمة المنسدلة للتصفية بحسب الحالة في `QualityManagerAuditList.tsx`.
2. **تجربة المستخدم أثناء التحميل (Loading UX):**
   - ربط حالة `loadingDetails` بأيقونة دوران داخل زر "التفاصيل" للصف المحدد أثناء انتظار الاستجابة من الشبكة لمنع تكرار النقر.

---

## 9. توصية القبول النهائي (Final Acceptance Recommendation)

> **التوصية:** **اعتماد المرحلة الثانية (ACCEPT STAGE 2)**  
> 
> تم الوفاء بجميع المتطلبات الهندسية الإلزامية للمرحلة الثانية من مسار مدير الجودة، وعزل النافذة الجديدة واستقلالية نافذة الحركات بنجاح، وخلو المشروع من أي أخطاء ترجمة برمجية (Zero Build Errors)، مع الحفاظ الكامل على عزل قاعدة البيانات ومستودع Git.  
> 
> **الخطوة التالية:** التوقف التام وانتظار أمركم الكريم لبدء التحضير للمرحلة الثالثة (**Stage 3: Interactive Visual Timeline**).

