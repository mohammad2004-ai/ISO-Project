# ZU-ISO-System — Phase 1.7.2.A — Stage 3 Readiness Review
## Interactive Visual Timeline (المخطط الزمني التفاعلي لانتقالات التدقيق)
### Stage 0: Read-Only Readiness & Architecture Investigation

**تاريخ التوثيق:** 30 أكتوبر 2026  
**نوع المهمة:** فحص واستقصاء هندسي للقراءة فقط (READ-ONLY INVESTIGATION)  
**المستخدم المستهدف:** مدير الجودة (`Quality Manager` — `qm.dev`)  
**الحالة العامة:** جاهز مع متطلبات النزاهة البيانية (GO WITH DATA-TRUTH CONSTRAINTS)  

---

## 1. الملخص التنفيذي (Executive Summary)

أجريت هذه المراجعة الهندسية الشاملة للتحقق من جاهزية البنية التحتية البرمجية والبيانات اللازمة لبناء المخطط الزمني التفاعلي (**Interactive Visual Timeline**) لحساب مدير الجودة (`Quality Manager`)، قبل الشروع في أي عمل تنفيذي.

### أبرز النتائج المستخلصة:
1. **البيانات والـ API الحالي:**
   - جدول `workflow_transitions` في قاعدة بيانات PostgreSQL وكيان EF Core `WorkflowTransition` يمتلكان بنية قوية ومدعومة بالقيود ومفاتيح التكرار (`idempotency_key UNIQUE`).
   - نقطة النهاية الحالية `GET /api/v1/audits/{id}` تعيد بالفعل قائمة الحركات `Transitions: List<AuditTransitionHistoryDto>` محملة ومفرزة تصاعدياً بحسب `TransitionedAtUtc`.
   - لا حاجة لإنشاء أي endpoint خلفي جديد أو تعديل قاعدة البيانات لبناء المخطط الزمني التفاعلي للقراءة.
2. **الحقيقة البيانية الفارقة (The Critical Data-Truth Finding):**
   - **لا توجد حالياً في النظام بأكمله سوى عملية انتقال واحدة مسجلة برمجياً، وهي حركة الإنشاء الأولية (`None -> Draft` أو `None -> Ready`) المنفذة داخل `AuditService.CreateAuditAsync`.**
   - لا توجد أي خدمات أو نقاط نهاية منفذة حالياً لتسجيل الانتقالات اللاحقة عبر بقية الحالات التسع (`EvidenceCollection`, `Assessment`, `QualityReview`, `CapPlanRequired`, `CorrectiveActions`, `ReadyForClosure`, `Closed`).
   - بناءً على ذلك، **يجب ألا يقوم المخطط الزمني أبداً باختراع أو استنتاج أي خطوات وهمية غير مسجلة في جدول الحركات الفعلي**؛ بل يجب أن يعرض بدقة الحركات الموثقة تاريخياً فقط.
3. **التوصية المعمارية (GO):**
   - التوصية هي **(GO)** لتنفيذ المخطط الزمني التفاعلي كمكون مرئي حديث ومستقل (`QualityManagerAuditTimeline.tsx`) يحل محل نافذة الحركات الحالية المتقادمة (Modal 5)، مع إمكانية تضمينه كقسم اختياري داخل نافذة التفاصيل الشاملة دون إحداث أي انحدار.

---

## 2. البنية الفعلية لقاعدة البيانات والكيانات (Actual Database & Entity Structure)

### 2.1 جدول قاعدة البيانات في PostgreSQL (`workflow_transitions`)
تم الفحص المباشر لجدول `workflow_transitions` في قاعدة `zu_iso_db` عبر `information_schema.columns` و `pg_constraint`:

```sql
                               Table "public.workflow_transitions"
        Column        |           Type           | Nullable |             Default              
----------------------+--------------------------+----------+----------------------------------
 id                   | uuid                     | not null | gen_random_uuid()
 audit_id             | uuid                     | not null | 
 from_status          | character varying(50)    | not null | 
 to_status            | character varying(50)    | not null | 
 triggered_by_user_id | uuid                     | not null | 
 transitioned_at_utc  | timestamp with time zone | not null | clock_timestamp()
 reason               | text                     | not null | 
 idempotency_key      | character varying(100)   | not null | 
 metadata             | jsonb                    | nullable | 
```

#### القيود والفهارس المطبقة (Constraints & Indexes):
- **المفتاح الأساسي:** `PRIMARY KEY (id)`.
- **منع التكرار (Idempotency):** `CONSTRAINT uq_transition_idempotency UNIQUE (idempotency_key)`.
- **المفتاح الخارجي للتدقيق:** `FOREIGN KEY (audit_id) REFERENCES audits(id) ON DELETE CASCADE`.
- **المفتاح الخارجي للفاعل:** `FOREIGN KEY (triggered_by_user_id) REFERENCES users(id) ON DELETE RESTRICT`.
- **فهرس الفرز والبحث:** `idx_wf_trans_audit ON workflow_transitions (audit_id, transitioned_at_utc DESC)`.

---

### 2.2 كيان Entity Framework Core (`WorkflowTransition`)
مُعرّف في الملف [`backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs` (السطور 364-402)](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs#L364-L402):

```csharp
[Table("workflow_transitions")]
public class WorkflowTransition
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("audit_id")]
    public Guid AuditId { get; set; }
    [ForeignKey(nameof(AuditId))]
    public Audit Audit { get; set; } = null!;

    [Column("from_status")]
    [MaxLength(50)]
    public string FromStatus { get; set; } = string.Empty;

    [Column("to_status")]
    [MaxLength(50)]
    public string ToStatus { get; set; } = string.Empty;

    [Column("triggered_by_user_id")]
    public Guid TriggeredByUserId { get; set; }
    [ForeignKey(nameof(TriggeredByUserId))]
    public User TriggeredByUser { get; set; } = null!;

    [Column("transitioned_at_utc")]
    public DateTime TransitionedAtUtc { get; set; } = DateTime.UtcNow;

    [Column("reason")]
    public string Reason { get; set; } = string.Empty;

    [Column("idempotency_key")]
    [MaxLength(100)]
    public string IdempotencyKey { get; set; } = string.Empty;

    [Column("metadata", TypeName = "jsonb")]
    public string? Metadata { get; set; }
}
```

---

## 3. تحليل الـ API وعقود نقل البيانات (API & DTO Analysis)

### 3.1 عقد الاستجابة الخلفي (`AuditTransitionHistoryDto`)
مُعرّف في الملف [`backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs` (السطور 69-78)](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs#L69-L78):

```csharp
public class AuditTransitionHistoryDto
{
    public Guid Id { get; set; }
    public string FromStatus { get; set; } = string.Empty;
    public string ToStatus { get; set; } = string.Empty;
    public string TriggeredByNameAr { get; set; } = string.Empty;
    public DateTime TransitionedAtUtc { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
}
```

### 3.2 مطابقة الحقول المخزنة مع الحقول المعادة (Field Inventory Matrix)

| الحقل المطلوب فحصه | هل مخزن في DB؟ | هل معرّف في الكيان؟ | هل يعاد في DTO؟ | نوع وقيمة الحقل المعادة في API |
|---|:---:|:---:|:---:|---|
| **Transition ID** | نعم (`id uuid`) | نعم (`Guid Id`) | **نعم** | `Id: Guid` (معرف الانتقال الفريد) |
| **Audit ID** | نعم (`audit_id uuid`) | نعم (`Guid AuditId`) | **ضمني** | معرف ضمني في الكائن الأب `AuditDetailDto.Id` |
| **Previous Status** | نعم (`from_status varchar`) | نعم (`string FromStatus`) | **نعم** | `FromStatus: string` (مثلاً: `"None"`) |
| **New Status** | نعم (`to_status varchar`) | نعم (`string ToStatus`) | **نعم** | `ToStatus: string` (مثلاً: `"Draft"`, `"Ready"`) |
| **Transition Timestamp** | نعم (`transitioned_at_utc timestamptz`) | نعم (`DateTime TransitionedAtUtc`) | **نعم** | `TransitionedAtUtc: DateTime` (بتوقيت UTC) |
| **Actor User ID** | نعم (`triggered_by_user_id uuid`) | نعم (`Guid TriggeredByUserId`) | **لا** | *محجوب لأسباب أمنية؛ لا يعاد في الـ DTO* |
| **Actor Display Name** | لا (عبر علاقة المستخدمين) | نعم (`TriggeredByUser`) | **نعم** | `TriggeredByNameAr: string` (الاسم العربي للفاعل) |
| **Reason / Comment** | نعم (`reason text`) | نعم (`string Reason`) | **نعم** | `Reason: string` (سبب أو مبرر الحركة) |
| **Metadata** | نعم (`metadata jsonb`) | نعم (`string? Metadata`) | **لا** | *محجوب؛ لا يمرر للواجهة في DTO الحالي* |
| **Idempotency Info** | نعم (`idempotency_key varchar`) | نعم (`string IdempotencyKey`) | **نعم** | `IdempotencyKey: string` (مفتاح منع التكرار) |

---

### 3.3 نقطة النهاية البرمجية وخدمة الاسترجاع
- **المسار:** `GET /api/v1/audits/{id}`
- **وحدة التحكم:** [`AuditsController.GetAuditById` (السطور 74-109)](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L74-L109).
- **الخدمة:** [`AuditService.GetAuditByIdAsync` (السطور 57-106)](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L57-L106).
- **آلية الاسترجاع والفرز:**
  ```csharp
  Transitions = a.Transitions
      .OrderBy(t => t.TransitionedAtUtc)
      .Select(t => new AuditTransitionHistoryDto
      {
          Id = t.Id,
          FromStatus = t.FromStatus,
          ToStatus = t.ToStatus,
          TriggeredByNameAr = t.TriggeredByUser.FullNameAr,
          TransitionedAtUtc = t.TransitionedAtUtc,
          Reason = t.Reason,
          IdempotencyKey = t.IdempotencyKey
      })
      .ToList()
  ```

---

## 4. اكتمال ونزاهة البيانات التاريخية (Historical Transition Data Completeness)

تم استقصاء دقيق لكافة مسارات النظام للتأكد من سلوك البيانات الفعلي:

1. **انتقال الإنشاء الأولي (Initial Creation Transition):**
   - **متحقق برمجياً:** عند استدعاء `CreateAuditAsync` ([سطور 184-235](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L184-L235))، يتم دائماً إنشاء سجل تدقيق وسجل حركة أولية في نفس معاملة EF Core:
     - `FromStatus = "None"`
     - `ToStatus = "Draft"` (إذا لم يُحدد مدقق رئيس) أو `"Ready"` (إذا حُدد مدقق رئيس).
     - `Reason = "جدولة عملية تدقيق إداري جديدة واعتماد نطاق التدقيق"`.
     - `TriggeredByUserId = currentUserId`.
2. **الانتقالات اللاحقة (Subsequent Lifecycle Transitions):**
   - **حقيقة مؤكدة بالاستقصاء:** لا يوجد في الكود البرمجي الحالي بأكمله أي استدعاء آخر لـ `new WorkflowTransition` أو إضافة لجدول `_db.WorkflowTransitions`.
   - لا توجد آلة حالات نشطة (State Machine Engine) في الباك إند تنقل التدقيق إلى `EvidenceCollection` أو `Assessment` أو `Closed` وتسجل حركات مقابلة.
   - بناءً عليه: جميع التدقيقات المجدولة حالياً ستحتوي على **حركة واحدة فقط** (سجل الإنشاء).
3. **سلامة بيانات الفاعل (Actor Information):**
   - حقل `triggered_by_user_id` ملزم بقيد `NOT NULL` ومفتاح أجنبي `ON DELETE RESTRICT`. لا يمكن وجود سجل انتقال بدون فاعل في قاعدة البيانات.
   - في حال غياب اسم الفاعل العربي في جدول المستخدمين، يعيد الـ DTO نصاً فارغاً `""`.
4. **دقة الترتيب الزمني (Chronological Ordering & UTC):**
   - الحقل مخزن بصيغة `timestamp with time zone` (UTC).
   - الفرز في الباك إند يعتمد `OrderBy(t => t.TransitionedAtUtc)`.
   - *ملاحظة هندسية:* في حال تطابق التوقيت بالمللي ثانية لحدثين، لا يوجد حالياً فاصل تعادل (Tie-breaker) مثل `ThenBy(t => t.Id)`. يجب على الواجهة الأمامية تطبيق فرز حاسم:
     `new Date(a.transitionedAtUtc).getTime() - new Date(b.transitionedAtUtc).getTime() || a.id.localeCompare(b.id)`.

---

## 5. مراجعة معمارية الواجهة الأمامية الحالية (Frontend Architecture Review)

### 5.1 الحالة القائمة لمكونات الحركات
1. **النافذة القديمة لسجل الحركات (Modal 5 في `App.tsx` السطور 1076-1175):**
   - نافذة منبثقة بسيطة تعرض بطاقات نصية عمودية للحركات (`selectedAuditDetail.transitions`).
   - التصميم الحالي بدائي (بطاقات متتالية بدون خط زمني واصل، وبدون مؤشرات بصرية للحالة أو أيقونات تعبيرية).
   - ترتبط بالحالة المستقلة `selectedAuditDetail` والزر `عرض سجل الحالة` في `QualityManagerAuditList.tsx`.
2. **نافذة التفاصيل الشاملة المعتمدة حديثاً (`QualityManagerAuditDetails.tsx`):**
   - مكون مؤسسي منظم في 6 أقسام (الهوية، الوحدة، الجدول، المسؤوليات، المعيار، الإغلاق).
   - يستقبل كائن `AuditDetail` الذي يحوي أصلاً مصفوفة `transitions: AuditTransitionHistory[]`، ولكنه **لا يعرضها حالياً**.
3. **دوال وعقود الواجهة الأمامية (`frontend/src/types/api.ts`):**
   - النوع `AuditTransitionHistory` مطابق بنسبة 100% لعقد الباك إند.
   - الدالة `fetchAuditById(id)` تجلب كائن التدقيق مع حركاته دفعة واحدة.

### 5.2 تقييم البدائل المعمارية للمخطط الزمني
تمت دراسة ثلاثة خيارات معمارية:

| الخيار المعماري | الوصف | الإيجابيات | التحديات |
|---|---|---|---|
| **الخيار 1: استبدال نافذة الحركات الحالية** | تحويل نافذة سجل الحركات (Modal 5) إلى مكون مخطط زمني تفاعلي حديث ومستقل (`QualityManagerAuditTimelineModal.tsx`). | يحافظ على فصل الأدوار، ويبقي على زر "عرض سجل الحالة" دون تغيير وظيفي، ولا يثقل نافذة التفاصيل. | بقاء زرين في كل صف في القائمة (التفاصيل، وسجل الحالة). |
| **الخيار 2: الدمج كقسم جديد (Section 7) في نافذة التفاصيل** | إضافة المخطط الزمني في أسفل `QualityManagerAuditDetails.tsx`. | دمج كافة البيانات في شاشة واحدة، وإلغاء الحاجة لزر ونافذة منفصلة. | يجعل نافذة التفاصيل طويلة جداً ويحتاج إلى تبويبات داخلية أو تمرير طويل، ويستلزم تعديل زر القائمة. |
| **الخيار 3 (الموصى به): مكون زمني مستقل وقابل لإعادة الاستخدام (`QualityManagerAuditTimeline.tsx`)** | بناء المكون بصيغة مستقلة تقبل `transitions` كخاصية، واستخدامه لتحديث نافذة الحركات كـ Visual Timeline متكامل، مع إمكانية تضمينه مستقبلاً في أي شاشة. | أقصى درجات المرونة المعمارية (Modularity)، يطور نافذة الحركات الحالية دون المساس بنافذة التفاصيل أو كسر التوافق. | يتطلب تعريف واجهة Props واضحة ومستقلة. |

---

## 6. قواعد النزاهة البيانية للمخطط الزمني (Data-Truth Rules)

امتثالاً للتوجيهات الصارمة، يجب أن يخضع المخطط الزمني للقواعد الحاكمة التالية:

1. **الاعتماد الحصري على السجلات المخزنة (Persisted Records Only):**  
   يُعرض في المخطط الزمني فقط السجلات الفعلية القادمة في مصفوفة `transitions`. لا يُسمح برسم أي عقدة (Node) لا يقابلها سجل حقيقي.
2. **حظر استنتاج أو تخمين الحركات الوسيطة (No Inferred Transitions):**  
   إذا كانت حالة التدقيق الحالية `Ready` وتاريخ الانتقال الأولي مسجل كـ `None -> Ready`، يُمنع منعاً باتاً استنتاج وجود مرحلة `Draft` أو رسم خط زمني يمر بـ `EvidenceCollection` طالما لم تسجل الحركة.
3. **عدم اختراع أسماء الفاعلين أو الأسباب (No Invented Data):**  
   إذا كان `TriggeredByNameAr` فارغاً، يُعرض الرمز `—` أو `غير محدد`. إذا كان `Reason` فارغاً، لا يتم افتراض مبرر مؤسسي وهمي.
4. **الفصل بين انعدام القيمة والقيمة الفارغة:**  
   التمييز الواضح بين الحقول المفقودة والقيم الخالية نصياً.
5. **الفرز الحتمي (Deterministic Sorting):**  
   ترتيب الأحداث تصاعدياً بالوقت الحقيقي UTC، واستخدام معرف الحركة `id` كفاصل تعادل حاسم عند تساوي التوقيت.
6. **تمثيل حركة الإنشاء الأولى بدقة:**  
   عندما تكون `FromStatus == "None"`، تُصنف الحركة مرئياً كـ **حدث إنشاء وجدولة التدقيق** (Audit Creation & Scheduling Genesis Event).
7. **الحياد المؤسسي لسجل الحركات (Audit Trail Neutrality):**  
   المخطط الزمني هو سجل تقني بحت لما تم تنفيذه في النظام، ولا يعني وجود السجل مصادقة مؤسسية أو قانونية تتجاوز ما هو مدون فعلياً في حقل `reason`.

---

## 7. متطلبات التفاعل والتصميم المرئي المستهدف (Interaction & Visual Design)

1. **خط زمني عمودي تفاعلي (Vertical Chronological Timeline):**
   - خط واصل عمودي ذو استجابة للشاشات، يربط بين العقد بحسب الاتجاه (RTL في العربية، LTR في الإنجليزية).
   - عقد دائرية ملونة تعكس الحالة المستهدفة (`ToStatus`) باستخدام شارات الحالات التسع المعتمدة في Stage 2.1.
2. **تفاصيل الحركة القابلة للتوسيع والطي (Expandable Details):**
   - بطاقة لكل حركة تعرض: الحالة السابقة والجديدة، والتوقيت الزمني الدقيق (تاريخ وساعة)، واسم الفاعل.
   - زر/أيقونة لتوسيع البطاقة لإظهار المبرر الرسمي الكامل (`reason`) ومفتاح عدم التكرار (`idempotencyKey`).
3. **معالجة الحالات الفارغة والاستثنائية:**
   - حالة عدم وجود حركات (`transitions.length === 0`): عرض رسم توضيحي ورسالة واضحة "لا توجد انتقالات مسجلة لهذا التدقيق حتى الآن".
   - حالة الحركة المفردة (الوضع الحالي الفعلي): عرض عقدة الإنشاء المعتمدة بشكل مكتمل وأنيق دون إعطاء انطباع بوجود خلل.
4. **دعم كامل للغتين (Arabic RTL / English LTR):**
   - استخدام الخصائص المنطقية في CSS وتنسيق التواريخ `new Date(...).toLocaleString(isRtl ? 'ar-JO' : 'en-US')`.

---

## 8. المراجعة الأمنية والصلاحيات (Security & Authorization Review)

1. **صلاحيات مدير الجودة (`Quality Manager`):**
   - بموجب `AuditsController.cs:35-42` و `89-96`، يمتلك مدير الجودة صلاحية كاملة وغير مقيدة على مستوى الجامعة للوصول لكافة التدقيقات وسجل حركاتها.
2. **عزل نطاق مسؤولي الجودة (`Quality Officers`):**
   - نقطة النهاية `GET /api/v1/audits/{id}` تطبق عزلاً صارماً عبر `_authService.GetActiveOfficerUnitIdAsync` وتمنع مسؤول الجودة من فحص أي تدقيق أو سجل حركات لا ينتمي لوحدته المعينة (ترجع `Forbid HTTP 403`).
3. **عدم كشف البيانات الحساسة (Information Disclosure Guard):**
   - عقد `AuditTransitionHistoryDto` آمن تماماً، ولا يسرب المعرفات الرقمية الداخلية للمستخدمين أو كلمات المرور أو البريد الإلكتروني أو كائنات الـ JSONB الخام.
4. **عدم الحاجة لـ Endpoints جديدة:**
   - البيانات الحالية متوفرة بالكامل داخل العقد الحالي، مما يقلل سطح الهجوم ويلغي الحاجة لأي تعديلات خلفية.

---

## 9. الملفات المتأثرة والمطلوبة للتنفيذ المستقبلي (Future Scope Inventory)

عند الحصول على الموافقة الرسمية لتنفيذ المرحلة الثالثة، سيكون نطاق العمل محصوراً في:

### أ. ملفات جديدة مقترحة للتنفيذ:
- `frontend/src/components/audits/QualityManagerAuditTimeline.tsx`: مكون المخطط الزمني التفاعلي المستقل الذي يعرض العقد والبطاقات المتدرجة.

### ب. ملفات معدلة مقترحة:
- `frontend/src/App.tsx`: استبدال المحتوى الداخلي لنافذة سجل الانتقالات الحالية (Modal 5) بالمكون التفاعلي الجديد، أو تضمينه.
- `frontend/src/components/audits/QualityManagerAuditList.tsx`: (اختياري) تحسين مسمى أو أيقونة زر الحركات (مثل إضافة أيقونة المخطط الزمني).

### ج. ملفات غير مسموح بتعديلها:
- كود الباك إند بالكامل (`backend/`): لا تعديل.
- قاعدة البيانات والـ Migrations: لا تعديل.
- مستودع Git: لا عمليات حفظ أو تفريع.

---

## 10. التوصية الهندسية الصريحة (Explicit Recommendation)

### التوصية: **الموافقة على البدء (RECOMMENDATION: GO)**

**مبررات الموافقة:**
1. توفر البيانات والعقود البرمجية الكاملة عبر `GET /api/v1/audits/{id}` دون الحاجة لأي تعديلات في Backend أو Database.
2. وضوح القواعد البيانية الحاكمة، وعلى رأسها **عدم استنتاج حركات غير مسجلة وعرض الحركات الموثقة فعلياً فقط**.
3. استقرار واكتمال المرحلة الثانية (Stage 2 و Stage 2.1 و Stage 2.1.1) واجتياز كافة الاختبارات بنسبة 100%.

> [!IMPORTANT]
> **التزام صارم بالقيود:**  
> هذه المراجعة استقصائية للقراءة فقط. لم يتم تعديل أي كود أو قاعدة بيانات أو مستودع Git، وتوقفت بالكامل بانتظار توجيهاتكم وموافقتكم الكريمة قبل اتخاذ أي خطوة تنفيذية في Stage 3.

