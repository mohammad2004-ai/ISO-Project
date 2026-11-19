# ZU-ISO-System — تقرير الاستكشاف المعماري للواجهة الأمامية لتفعيل الانتقال T-01 (Stage 6.2.0)
**تاريخ التحليل:** 31 أكتوبر 2026  
**طبيعة المرحلة:** استكشاف معماري وتخطيط تنفيذي صارم في وضع القراءة فقط (**Strict Read-Only Discovery**) — دون أي تعديل على كود المصدر أو الاختبارات أو قواعد البيانات أو حالة Git.  
**الهدف:** فحص الواجهة الأمامية الحالية وإعداد خطة تنفيذية دقيقة لتفعيل إجراء واحد فقط: **ترقية التدقيق من مسودة (Draft) إلى جاهز للبدء (Ready) [الانتقال T-01]** لمدير الجودة حصرياً، مع ضمان مزامنة الخط الزمني وعدم تفعيل أو إتاحة الانتقالات T-02 إلى T-10.

---

## 1. Existing Frontend Architecture Relevant to T-01 (البنية الحالية ذات الصلة)

### 1.1 المكونات الحالية ومسار تدفق البيانات (Component Hierarchy)
```mermaid
flowchart TD
    App["App.tsx (Root Component)"]
    
    subgraph StateManagement["إدارة الحالة المركزية في App.tsx"]
        AuditsState["audits: AuditItem[]"]
        SelectedDetailState["selectedAuditDetail: AuditDetail | null<br>(حاوية الخط الزمني)"]
        ActiveDetailsState["activeDetailsAudit: AuditDetail | null<br>(نافذة التفاصيل الشاملة)"]
        CurrentUserState["currentUser: UserProfile | null<br>(الصلاحيات والهوية)"]
    end

    subgraph Components["مكونات التدقيق الحالية"]
        List["QualityManagerAuditList.tsx<br>(جدول التدقيقات والتصفية)"]
        DetailsModal["QualityManagerAuditDetails.tsx<br>(نافذة تفاصيل التدقيق الكاملة)"]
        TimelineModal["نافذة سجل الحركات المضمنة في App.tsx"]
        Timeline["QualityManagerAuditTimeline.tsx<br>(الخط الزمني التفاعلي للحالات)"]
    end

    App --> StateManagement
    StateManagement --> List
    StateManagement --> DetailsModal
    StateManagement --> TimelineModal
    TimelineModal --> Timeline
```

### 1.2 فحص المكون `QualityManagerAuditList.tsx`
- **الموقع:** `frontend/src/components/audits/QualityManagerAuditList.tsx`.
- **الخصائص المستلمة (`Props`):**
  - `audits: AuditItem[]`: مصفوفة التدقيقات المسترجعة من الخادم.
  - `loading: boolean`: مؤشر حالة التحميل أثناء الفلترة.
  - `units`, `standards`: قوائم الوحدات والمعايير للتصفية.
  - `onOpenDetails(auditId)`: فتح نافذة التفاصيل الشاملة (`QualityManagerAuditDetails`).
  - `onOpenAuditDetails(auditId)`: فتح نافذة سجل الحركات والخط الزمني (`QualityManagerAuditTimeline`).
  - `getStatusBadge(status)`: توليد الشارات اللونية للحالة.
  - `isRtl`: دعم الاتجاهين RTL/LTR.
- **أعمدة الجدول الحالية:**
  1. رقم التدقيق المرجعي (`Audit Reference ID`).
  2. رمز واسم الوحدة التنظيمية (`Unit Code & Name`).
  3. دورة التدقيق (`Audit Cycle`).
  4. المعيار المرجعي (`ISO Standard`).
  5. الحالة الحالية (`Current Status Badge`).
  6. المدقق الرئيس (`Lead Auditor`).
  7. الفترة المجدولة (`Scheduled Range`).
  8. تاريخ الإنشاء (`Created`).
  9. **الإجراءات (`Actions`):** يحتوي حالياً على زرين فقط:
     - زر `التفاصيل` (`onOpenDetails`).
     - زر `عرض سجل الحالة` (`onOpenAuditDetails`).
- **الموقع الأمثل لإضافة إجراء T-01:**
  - في عمود الإجراءات (`Actions`) لكل صف في جدول التدقيقات.
  - **قيد الظهور الصارم:** يظهر زر الترقية **حصرياً** عندما يتحقق الشرطان معاً:
    1. المستخدم الحالي يمتلك دور مدير الجودة: `currentUser.roles.includes('ROLE_QUALITY_MANAGER')`.
    2. حالة التدقيق في هذا الصف هي مسودة: `a.currentStatus === 'Draft'`.
  - بالنسبة لأي حالة أخرى (`Ready`, `Closed`, إلخ)، **لا يُعرض أي زر للانتقال مطلقاً** منعاً لأي تعريض غير مقصود للانتقالات المعطلة T-02 حتى T-10.

### 1.3 إدارة الأدوار والمصادقة الحالية (Authentication & Authorization)
- ملف `frontend/src/services/api.ts` يحتفظ بالجلسة في `sessionStorage`:
  - `TOKEN_STORAGE_KEY = 'zu_iso_jwt_token'`
  - `USER_STORAGE_KEY = 'zu_iso_user_profile'`
- الدالة المساعدة `authFetch` تحقن ترويسة التوثيق `Authorization: Bearer ${currentToken}` تلقائياً في كل طلب.
- يتم التحقق من الصلاحيات في الواجهة عبر مصفوفة `currentUser.roles`.
- لا يمكن للواجهة الأمامية تمرير `ActorId` في جسم الطلب؛ حيث يستخرجه الـ Backend حصراً من مطالبات JWT المعتمدة.

---

## 2. Exact Files Requiring Modification (الملفات المحددة للتعديل في المرحلة 6.2.1)

| مسار الملف | نوع التعديل | نطاق التعديل المحدد |
| :--- | :---: | :--- |
| `frontend/src/types/api.ts` | تعديل | إضافة واجهة نموذج طلب الانتقال `TransitionAuditRequest`. |
| `frontend/src/services/api.ts` | تعديل | إضافة دالة استدعاء نقطة النهاية `transitionAudit(auditId, request): Promise<AuditDetail>`. |
| `frontend/src/components/modals/PromoteAuditModal.tsx` | **ملف جديد** | نافذة تأكيد وترقية التدقيق المستقلة (مرحلتان: إدخال المبرر ثم مراجعة القرار والتأكيد)، مع حماية من التكرار والتحقق من صحة المبرر وعرض الأخطاء. |
| `frontend/src/components/audits/QualityManagerAuditList.tsx` | تعديل | إضافة خاصية `onPromoteAudit?: (audit: AuditItem) => void` وعرض زر "اعتماد الجاهزية" للصفوف التي حالتها `Draft` حصراً. |
| `frontend/src/App.tsx` | تعديل | إدارة حالة فتح نافذة الترقية `auditToPromote`، واستدعاء دالة الترقية وتحديث مصفوفة التدقيقات ومزامنة الخط الزمني فور نجاح العملية. |
| `frontend/src/components/modals/PromoteAuditModal.test.tsx` | **ملف جديد** | حزمة اختبارات وحدة وتكامل لنافذة الترقية وحالات التحقق والرفض وإعادة المحاولة. |

---

## 3. Proposed Component & API Design (تصميم المكونات وواجهة الاستخدام)

### 3.1 تصميم نافذة التأكيد `PromoteAuditModal.tsx`
اتباعاً للنمط المعماري المعتمد والناجح في `RemoveOfficerModal.tsx`، يتم بناء نافذة مستقلة بنظام الخطوتين (**Two-Step Wizard**):

```mermaid
sequenceDiagram
    autonumber
    actor QM as مدير الجودة
    participant Modal as PromoteAuditModal
    participant API as transitionAudit (api.ts)
    participant Parent as App.tsx

    QM->>Modal: فتح نافذة الترقية (من زر اعتماد الجاهزية)
    Note over Modal: Step 1: إدخال المبرر المؤسسي
    Modal->>Modal: التحقق من المبرر (>= 5 أحرف، غير فارغ)
    QM->>Modal: النقر على "متابعة للمراجعة"
    Note over Modal: Step 2: مراجعة القرار النهائي
    Note over Modal: عرض هوية التدقيق، الوحدة، المدقق، التواريخ، والمبرر
    QM->>Modal: النقر على "تأكيد اعتماد الجاهزية (Ready)"
    Modal->>Modal: تفعيل submitting = true (تعطيل الأزرار لمنع التكرار)
    Modal->>API: POST /api/v1/audits/{id}/transitions
    API-->>Modal: 200 OK مع كائن AuditDetail المحدث
    Modal->>Parent: onSuccess(updatedAudit)
    Note over Parent: تحديث قائمة التدقيقات والخط الزمني فوراً
    Modal-->>QM: إشعار نجاح أخضر وإغلاق النافذة
```

#### محتويات النافذة (Modal Content Contract):
1. **الخطوة 1: إدخال المبرر وتفاصيل التدقيق (Input Step):**
   - **الرقم المرجعي للتدقيق (`Audit ID`):** عرض المعرف المرجعي الكامل بنمط خط أحادي مع زر نسخ.
   - **الوحدة التنظيمية المعنية:** الاسم الرسمي باللغة الحالية ورمز الوحدة.
   - **المعيار المرجعي ودورة التدقيق:** مثل `ISO_9001_2015`.
   - **المدقق الرئيس المعين:** التحقق البصري من وجود مدقق رئيس نشط (مع تنبيه تحذيري واضح إذا لم يكن مكلّفاً).
   - **مسار الحركة الواضح:** مسودة (`Draft`) ➔ جاهز للبدء (`Ready`).
   - **حقل المبرر الإلزامي (`Reason`):**
     - عنصر `textarea` متعدد الأسطر مع عداد أحرف.
     - شرط الصلاحية: لا يقل عن 5 أحرف (باستثناء المسافات البيضاء) ولا يتجاوز 500 حرف.
     - زر "متابعة للمراجعة" يكون معطلاً حتى استيفاء المبرر.
2. **الخطوة 2: المراجعة النهائية والتأكيد (Review Step):**
   - ملخص نهائي للقرار وتأكيد نقل التدقيق إلى المرحلة التنفيذية الجاهزة.
   - عرض المبرر المدخل مسبقاً.
   - **زر "رجوع للتعديل":** يعيد المستخدم للخطوة 1 مع **الاحتفاظ التام بالمبرر المدخل مسبقاً دون مسحه**.
   - **زر "تأكيد اعتماد الجاهزية":** ينفذ الاستدعاء البرمجي للـ API.
   - **حماية منع التكرار:** أثناء الإرسال يتم تعطيل الزرين، وإظهار مؤشر دوران `RefreshCw animate-spin`، وتجاهل أي نقرات متكررة.

---

## 4. Exact Request & Response Mapping (مطابقة البيانات البرمجية)

### 4.1 نموذج الطلب من الواجهة الأمامية (`TransitionAuditRequest`)
يُضاف إلى `frontend/src/types/api.ts`:
```typescript
export interface TransitionAuditRequest {
  toStatus: string;         // 'Ready' حصراً
  reason: string;           // المبرر المعتمد (>= 5 أحرف)
  idempotencyKey: string;   // مفتاح الأصالة الفريد لمنع التكرار
}
```

### 4.2 آلية توليد مفتاح عدم التكرار (`Idempotency Key Strategy`)
- يتم توليد المفتاح تلقائياً داخل المكون عند فتح النافذة بصيغة معيارية فريدة:
  ```typescript
  const idempotencyKey = `T01_${audit.id}_${Date.now()}`;
  ```
- **حماية إعادة المحاولة:** يظل هذا المفتاح ثابتاً طالما بقيت النافذة مفتوحة؛ فإذا فشل الطلب بسبب انقطاع شبكة وأعاد المستخدم النقر على تأكيد، يُرسل **نفس المفتاح** مما يضمن أمان المعاملة في الـ Backend واسترجاع النتيجة دون تكرار. وعند إغلاق النافذة بنجاح أو إلغائها، يتم تفريغ المفتاح.

### 4.3 دالة الاستدعاء في `frontend/src/services/api.ts`
```typescript
export async function transitionAudit(auditId: string, request: TransitionAuditRequest): Promise<AuditDetail> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/transitions`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': request.idempotencyKey
    },
    body: JSON.stringify(request)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to transition audit: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  return res.json();
}
```

### 4.4 مطابقة كائن الاستجابة مع كائنات الواجهة الحالية
- يستجيب الـ Backend بكائن `AuditDetailDto` الكامل.
- هذا الكائن يطابق بنسبة 100% الواجهة `AuditDetail` المعرفة مسبقاً في `frontend/src/types/api.ts`:
  - `id`: المعرف المرجعي.
  - `currentStatus`: القيمة المحدثة `"Ready"`.
  - `leadAuditorUserId`, `leadAuditorNameAr`, `leadAuditorEmail`.
  - `startDate`, `endDate`.
  - `transitions: AuditTransitionHistory[]`: سجل الحركات الكامل بما فيه حركة T-01 المعتمدة حديثاً.

---

## 5. Timeline Synchronization Strategy (استراتيجية مزامنة الخط الزمني)

يفرض الموجه الصارم: **"The timeline must display only transitions returned by the backend. Do not create optimistic or synthetic transition records."**

### الآلية المعتمدة للمزامنة:
```mermaid
flowchart TD
    SuccessResponse["استلام استجابة Backend الناجحة (AuditDetail)"]
    
    subgraph SynchronousUpdates["التحديث الفوري بالبيانات الفعلية المؤكدة فقط"]
        UpdateAuditsList["1. تحديث صف التدقيق في audits state:<br>تعديل currentStatus إلى 'Ready'"]
        UpdateSelectedDetail["2. تحديث selectedAuditDetail state (إذا كانت نافذة الخط الزمني مفتوحة):<br>إسناد detail.transitions المعتمدة من الخادم"]
        UpdateActiveDetails["3. تحديث activeDetailsAudit state (إذا كانت نافذة التفاصيل مفتوحة):<br>إسناد detail بالكامل"]
        BackgroundReload["4. إعادة تحميل صامتة لقائمة التدقيقات عبر fetchAudits للتطابق التام"]
    end

    SuccessResponse --> UpdateAuditsList
    SuccessResponse --> UpdateSelectedDetail
    SuccessResponse --> UpdateActiveDetails
    SuccessResponse --> BackgroundReload
```

1. **الاعتماد الكلي على بيانات الخادم:** كائن `AuditDetail` المستلم من استجابة `transitionAudit` يحتوي على مصفوفة `transitions` المؤكدة في قاعدة بيانات PostgreSQL.
2. **تحديث الخط الزمني:** بتمرير `updatedAudit.transitions` إلى المكون `QualityManagerAuditTimeline`، يتم رسم العقدة الجديدة للحركة `Draft -> Ready` فورياً، مع توثيق:
   - رقم الحركة المتسلسل.
   - اسم مدير الجودة المنفّذ (`TriggeredByNameAr`).
   - التوقيت الدقيق بـ UTC المحول محلياً.
   - مبرر الترقية (`Reason`).
   - مفتاح الأصالة ومعرّف الحركة القابلين للنسخ.
3. **صفر سجلات اصطناعية:** لا يتم تخليق أي كائن محلي مؤقت أو افتراضي.

---

## 6. Error Handling Matrix (مصفوفة معالجة الأخطاء وثنائية اللغة)

| رمز الحالة | كود الخطأ البرمجي (`errorCode`) | سبب الخطأ المؤسسي والتقني | الرسالة باللغة العربية (RTL) | الرسالة باللغة الإنجليزية (LTR) |
| :---: | :--- | :--- | :--- | :--- |
| **`400`** | `LEAD_AUDITOR_REQUIRED` | مسودة التدقيق لا تحتوي على مدقق رئيس معين أو حسابه معطل. | لا يمكن ترقية التدقيق إلى «جاهز للبدء» دون تعيين مدقق رئيس نشط أولاً. | Cannot promote audit to Ready without an active assigned Lead Auditor. |
| **`400`** | `INVALID_AUDIT_SCHEDULE_DATES` | تاريخ نهاية التدقيق يسبق تاريخ البدء في بيانات الجدولة. | تواريخ فترة التدقيق غير صالحة؛ تاريخ النهاية يسبق تاريخ البدء. | Invalid audit dates; end date cannot precede start date. |
| **`400`** | `INVALID_IDEMPOTENCY_KEY` | مفتاح الأصالة فارغ أو يتجاوز 100 حرف. | مفتاح عدم التكرار غير صالح أو فارغ. | Invalid or empty idempotency key. |
| **`400`** | `UNSUPPORTED_TARGET_STATUS` | طلب حالة غير مدعومة في نظام التدقيق. | الحالة المستهدفة غير مدعومة في النظام. | Target audit status is unsupported by the system. |
| **`401`** | — | انتهاء صلاحية الجلسة أو غياب الـ Bearer Token. | انتهت صلاحية الجلسة؛ يرجى تسجيل الدخول مجدداً. | Session expired. Please log in again. |
| **`403`** | `FORBIDDEN_TRANSITION_ROLE` | المستخدم الحالي ليس لديه دور مدير الجودة. | ليس لديك الصلاحية لاعتماد هذا الإجراء؛ هذه العملية مخصصة لمدير الجودة حصرياً. | Forbidden: You do not have permission to execute this transition. |
| **`404`** | `AUDIT_NOT_FOUND` | معرف التدقيق غير موجود في قاعدة البيانات. | عملية التدقيق المحددة غير موجودة أو تم حذفها. | The specified audit does not exist or has been deleted. |
| **`409`** | `IDEMPOTENCY_KEY_PAYLOAD_MISMATCH` | استخدام نفس المفتاح بمبرر أو حالة مختلفة. | تعارض في مفتاح العملية: المفتاح مستخدم مسبقاً بمعاملات غير متطابقة. | Idempotency conflict: Key was previously used with different payload. |
| **`409`** | `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES` | محاولة استخدام نفس المفتاح لتدقيق آخر. | تعارض في مفتاح العملية: المفتاح مستخدم مسبقاً لعملية تدقيق أخرى. | Idempotency conflict: Key is already used for another audit. |
| **`409`** | `INVALID_TRANSITION_SEQUENCE` | محاولة ترقية تدقيق ليس في حالة مسودة (`Draft`). | تسلسل الانتقال غير صالح؛ لا يمكن الترقية إلى Ready إلا من حالة Draft. | Invalid sequence; promotion to Ready is only permitted from Draft. |
| **`409`** | `AUDIT_ALREADY_CLOSED` | محاولة ترقية تدقيق مغلق نهائياً. | عملية التدقيق مغلقة نهائياً ولا تقبل أي تعديل. | Audit is permanently closed and cannot be modified. |
| **`409`** | `TRANSITION_DISABLED_*` | محاولة تنفيذ انتقال معطل (T-02 إلى T-10). | هذا الانتقال معطل حالياً وفقاً لسياسات الحوكمة المؤسسية. | This transition is currently disabled under institutional governance. |
| **`Network / 500`** | — | انقطاع الشبكة أو فشل غير متوقع في الخادم. | تعذر الاتصال بالخادم؛ يرجى التحقق من الشبكة وإعادة المحاولة. | Failed to connect to server; please check network and retry. |

---

## 7. Regression Protection & Test Plan (حماية الميزات السابقة وخطة الاختبار)

### 7.1 المكونات والمسارات المحمية من الانحدار (Existing Workflows)
- مسار تسجيل الدخول وإدارة الجلسات (`LoginPage.tsx`, `DevLoginModal.tsx`).
- مسارات مسؤولي الجودة الثلاثة المعتمدة سابقاً بالكامل:
  1. التكليف الأولي (`First Appointment Wizard`).
  2. الاستبدال ونقل المهام (`Replacement Wizard`).
  3. إنهاء التكليف والإزالة (`Removal Workflow` عبر `RemoveOfficerModal`).
  4. سجل التكليفات التاريخي (`Appointment History Drawer`).
- جدول عمليات التدقيق والتصفية متعددة المعايير (`QualityManagerAuditList`).
- نافذة تفاصيل التدقيق الشاملة (`QualityManagerAuditDetails`).
- الخط الزمني التفاعلي للحركات السابقة (`QualityManagerAuditTimeline`).

### 7.2 خطة الاختبار المقترحة للمرحلة 6.2.1 (`PromoteAuditModal.test.tsx`)
سيتم إنشاء ملف اختبارات جديد ومستقل يغطي الحالات التالية دون المساس بالاختبارات القديمة:
1. **عدم الرندرة:** التحقق من عدم ظهور النافذة إذا كان `isOpen = false` أو `audit = null`.
2. **عرض البيانات الأساسية (Step 1):** التحقق من ظهور رقم التدقيق المرجعي، اسم الوحدة، مسار `Draft -> Ready`، وحقل المبرر.
3. **التحقق من صحة المبرر (Validation):**
   - تعطيل زر المتابعة إذا كان المبرر فارغاً.
   - تعطيل الزر إذا كان المبرر أقل من 5 أحرف أو مسافات بيضاء فقط.
   - تفعيل الزر بمجرد إدخال مبرر صالح (>= 5 أحرف).
4. **الانتقال للمراجعة (Step 2):**
   - التحقق من الانتقال للخطوة 2 دون إرسال أي طلب شبكة (No API request).
   - التحقق من بقاء المبرر سليماً عند الضغط على "رجوع" للخطوة 1.
5. **إرسال الطلب ومنع التكرار (Single Submission Protection):**
   - التأكد من استدعاء `transitionAudit` بالمعاملات الدقيقة: `toStatus = 'Ready'`, `reason`, `idempotencyKey`.
   - التأكد من تعطيل زر التأكيد وعرض مؤشر التحميل فور النقر لمنع النقرات المزدوجة.
6. **معالجة الاستجابة الناجحة:** استدعاء الدالة `onSuccess` وتحديث الواجهة وإغلاق النافذة.
7. **معالجة الأخطاء:** اختبار استجابات `400` (غياب المدقق الرئيس)، و `403`، و `409` (تعارض المفتاح أو التسلسل) وعرض رسائل الخطأ بوضوح.

---

## 8. Risks, Edge Cases & Guardrails (المخاطر وحالات الحافة)

1. **حالة غياب المدقق الرئيس أثناء محاولة الترقية:**
   - **الخطر:** إذا قام مدير الجودة بإنشاء تدقيق مسودة دون تحديد مدقق رئيس (`leadAuditorUserId = null`)، فإن النقر على ترقية سيُرفض من الـ Backend بـ `400 BadRequest` مع كود `LEAD_AUDITOR_REQUIRED`.
   - **الحل الوقائي:** في الخطوة الأولى من النافذة، يفحص المكون خاصية `audit.leadAuditorNameAr`؛ فإذا كانت غير موجودة أو `null`، يظهر شريط تنبيه برتقالي واضح يوضح: *"تنبيه: يجب تعيين مدقق رئيس للعملية قبل اعتماد الجاهزية"* مع تعطيل زر المتابعة، وتوجيه المستخدم لإغلاق النافذة وتعيين المدقق أولاً، مما يمنع حدوث أخطاء شبكية غير ضرورية.
2. **منع تصدير أي زر للانتقالات المعطلة T-02 إلى T-10:**
   - الالتزام التام بعدم إضافة أي زر لحالات `Ready` أو غيرها في هذه المرحلة، مما يضمن استحالة وصول المستخدم لأي انتقال معطل.
3. **حماية ثنائية اللغة واتجاه الشاشة:**
   - الالتزام بأنماط Tailwindcss المنطقية (`ms-`, `me-`, `text-start`, `text-end`) لضمان تناسق العرض 100% في الاتجاهين RTL و LTR.

---

## 9. Narrowly Scoped Implementation Plan for Stage 6.2.1 (خطة التنفيذ للمرحلة 6.2.1)

عند صدور أمر التكليف والموافقة على الانتقال إلى المرحلة 6.2.1، سيقتصر التنفيذ بدقة على الخطوات التالية:

- [ ] **الخطوة 1: تعريف الأنواع في `frontend/src/types/api.ts`:**
  - إضافة `TransitionAuditRequest`.
- [ ] **الخطوة 2: إضافة استدعاء الـ API في `frontend/src/services/api.ts`:**
  - كتابة الدالة `transitionAudit(auditId, request): Promise<AuditDetail>`.
- [ ] **الخطوة 3: إنشاء المكون `PromoteAuditModal.tsx`:**
  - بناء النافذة المستقلة بنظام الخطوتين (`Step 1: Reason`, `Step 2: Review & Confirm`).
  - تطبيق التحقق الصارم، وتوليد مفتاح عدم التكرار، ومصفوفة ترجمة الأخطاء.
- [ ] **الخطوة 4: تحديث `QualityManagerAuditList.tsx`:**
  - إضافة زر "اعتماد الجاهزية" للصفوف ذات الحالة `Draft` لمدير الجودة حصراً.
- [ ] **الخطوة 5: ربط الأحداث وتحديث الحالة في `App.tsx`:**
  - تعريف حالة `auditToPromote: AuditItem | null`.
  - معالجة `handlePromoteSuccess` لتحديث قائمة التدقيقات وتحديث `selectedAuditDetail` فورياً لسجل الحركات.
- [ ] **الخطوة 6: كتابة حزمة اختبارات Vitest في `PromoteAuditModal.test.tsx`:**
  - تغطية كافة حالات الفحص والتحقق والأخطاء.
- [ ] **الخطوة 7: التحقق والتشغيل:**
  - بناء المشروع والتأكد من اجتياز اختبارات الـ Frontend بالكامل (`npm run test:run` أو `npx vitest run`).

---

> [!IMPORTANT]
> **نقطة توقف تامة:** تم الالتزام الكامل بوضع القراءة فقط الصارم (**Strict Read-Only Mode**). لم يتم تعديل أي ملف، ولم تُنفذ أي أوامر Git أو اتصالات بقواعد البيانات. التقرير جاهز بانتظار توجيهاتكم وموافقتكم الكريمة للبدء في تنفيذ **Stage 6.2.1**.
