# ZU-ISO-System — تقرير اعتماد محرك انتقالات الحالات والانتقال T-01 (Stage 6.1)
**تاريخ التنفيذ:** 30 أكتوبر 2026  
**المرحلة:** Stage 6.1 — Backend Transition Engine & T-01 Activation  
**حالة الاعتماد:** معتمد ومكتمل بنجاح 100% (All 80 Tests Passed)  
**بيئة الاختبار:** `zu_iso_test_db` عبر المستخدم المحمي `zu_iso_test_user`  
**حالة قاعدة البيانات التشغيلية (`zu_iso_db`):** معزولة ومحمية وغير ممسوسة نهائياً (Zero Changes)

---

## 1. Executive Summary (الملخص التنفيذي)

تم بنجاح بناء وتشغيل محرك انتقالات دورة حياة التدقيق الموحد (**Audit Lifecycle Transition Engine**) في الواجهة الخلفية (`Backend`) وتفعيل الانتقال المؤسسي الوحيد المعتمد **`T-01` (`Draft -> Ready`)**، مع الالتزام الصارم بكافة الموجهات والحواجز المعمارية:
1. **تفعيل T-01 فقط:** مخصص حصرياً لدور مدير الجودة (`ROLE_QUALITY_MANAGER`) مع استخراج هوية المنفذ من الـ JWT Claims حصراً، واشتراط تعيين مدقق رئيس نشط وصلاحية تواريخ الجدولة، دون أي مساس بتعيين المدقق كأثر جانبي.
2. **تعطيل الانتقالات T-02 إلى T-10 بحواجز صريحة:** رد جميع الانتقالات غير المعتمدة برمز `409 Conflict` وأكواد أخطاء مؤسسية ثابتة وموثقة.
3. **عقد عدم التكرار المعياري (Idempotency Contract):** تطبيق بصمة تشفيرية رقمية معتمدة عبر خوارزمية SHA-256 بتنسيق مشفر بالأطوال لمنع تصادم الحقول نهائياً (`Length-Prefixed Canonical Encoding`) على الرباعية (`AuditId`, `ToStatus`, `NormalizedReason`, `ActorId`).
4. **حماية التزامن والمعاملات الذرية:** استخدام قفل الصف الحصري الفوري `SELECT ... FOR UPDATE` عبر ADO.NET داخل معاملة ذرية متوافقة مع PostgreSQL لمنع حدوث خطأ `42601`، مع إدارة ذكية لتعارض القيد الفريد `uq_transition_idempotency` (`Postgres 23505`) عند حدوث سباق بين تدقيقات مختلفة.
5. **صفر تعديل على المخطط والبيانات التشغيلية:** لم يُجرَ أي Migration، ولم تُنفذ أي أوامر SQL ضد `zu_iso_db`، وجميع الاختبارات نُفذت حصرياً على `zu_iso_test_db`.
6. **نجاح الاختبارات بنسبة 100%:** اجتياز 80 اختباراً تكاملياً شاملاً (منها 20 اختباراً جديداً خاصاً بمحرك الانتقالات وحالات الحافة والتزامن).

---

## 2. Files Changed (الملفات المعدلة والمضافة)

| المسار الكامل للملف | نوع التعديل | الدور والمسؤولية في المرحلة 6.1 |
| :--- | :---: | :--- |
| `backend/ZU.IsoSystem.Api/Models/DTOs/AuditDtos.cs` | تعديل | إضافة `TransitionAuditRequest`, `TransitionResult`, فئة الأكواد الثابتة `AuditTransitionErrorCodes`، والاستثناءات المخصصة `TransitionValidationException`, `TransitionDisabledException`, `TransitionIdempotencyException`, `AuditNotFoundException`. |
| `backend/ZU.IsoSystem.Api/Services/IAuditService.cs` | تعديل | إضافة توقيع الدالة `TransitionAuditAsync(Guid auditId, TransitionAuditRequest request, Guid callerUserId)`. |
| `backend/ZU.IsoSystem.Api/Services/AuditService.cs` | تعديل | تنفيذ محرك الانتقالات المتكامل، استخراج البصمة الرقمية المشفرة بالأطوال، قفل `FOR UPDATE` عبر ADO.NET، حواجز الحالات T-01 حتى T-10، معالجة سباق التزامن والتراجع الذري. |
| `backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs` | تعديل | إضافة نقطة النهاية `POST /api/v1/audits/{id}/transitions` المقيدة بـ `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]`، ومعالجة ترويسة `Idempotency-Replayed`، وإرجاع بنية موحدة للأخطاء `ErrorResponseDto`. |
| `backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs` | ملف جديد | حزمة اختبارات تكاملية شاملة تضم 20 حالة اختبار دقيقة تغطي كافة المتطلبات الـ 12 المحددة في أمر التكليف. |

---

## 3. Exact API Contract (عقد واجهة برمجة التطبيقات)

### 3.1 نقطة النهاية (Endpoint Details)
- **المسار:** `POST /api/v1/audits/{id:guid}/transitions`
- **التفويض:** يتطلب Bearer JWT صالح بحساب نشط في قاعدة البيانات.
- **الصلاحية:** محصور حصرياً بدور **`ROLE_QUALITY_MANAGER`** (أي دور آخر مثل `ROLE_LEAD_AUDITOR` أو `ROLE_QUALITY_OFFICER` يتلقى فوراً `403 Forbidden`).
- **مصادر البيانات:**
  - `id`: معرف التدقيق المستهدف من المسار (Path Parameter).
  - `ActorId`: يُستخرج حصراً من الـ Claims (`ClaimTypes.NameIdentifier`)، ويُحظر استلامه من الـ Request Body.
  - `IdempotencyKey`: يُستخرج من جسم الطلب، مع دعم التراجع للترويسة `Idempotency-Key` إذا لم يُحدد في الجسم.

### 3.2 نموذج الطلب (Request Payload)
```json
{
  "toStatus": "Ready",
  "reason": "اعتماد وجاهزية التدقيق الميداني بعد استكمال تعيين المدقق الرئيس والتواريخ",
  "idempotencyKey": "T01_TRANSITION_20261030_001"
}
```

### 3.3 نموذج الاستجابة الناجحة (Success Response - 200 OK)
عند تنفيذ انتقال جديد:
- الرمز: `200 OK`
- الترويسات: قياسية.
- الجسم: كائن `AuditDetailDto` الكامل محدثاً بالحالة الجديدة وسجل الانتقالات المحدث.

عند إعادة إرسال نفس الطلب بنفس المفتاح والبصمة (Idempotent Replay):
- الرمز: `200 OK`
- الترويسة المضافة: `Idempotency-Replayed: true`
- الجسم: كائن `AuditDetailDto` لحالة التدقيق دون تكرار إدراج سجل جديد في `workflow_transitions`.

### 3.4 بنية الاستجابات الخاطئة (Error Response Structure)
يتم إرجاع بنية موحدة لجميع الأخطاء (`ErrorResponseDto`):
```json
{
  "errorCode": "LEAD_AUDITOR_REQUIRED",
  "message": "لا يمكن ترقية التدقيق إلى Ready دون تعيين مدقق رئيس."
}
```

---

## 4. Transition Allowlist & Domain Guards (مصفوفة الانتقالات وحواجز الحماية)

| رمز الانتقال | الحالة المصدر | الحالة الهدف | الحالة التشغيلية | الصلاحية المسموحة | الاشتراطات القبلية | رمز الاستجابة وكود الخطأ المؤسسي |
| :---: | :--- | :--- | :---: | :---: | :--- | :--- |
| **`T-01`** | `Draft` | `Ready` | **مفعّل (ENABLED)** | `ROLE_QUALITY_MANAGER` فقط | 1. تعيين مدقق رئيس نشط (`lead_auditor_user_id != null`).<br>2. تواريخ تدقيق صالحة (`end_date >= start_date`). | `200 OK` عند النجاح.<br>`400 BadRequest` مع `LEAD_AUDITOR_REQUIRED` أو `INVALID_AUDIT_SCHEDULE_DATES`.<br>`403 Forbidden` لغير مدير الجودة. |
| **`T-02`** | `Ready` | `EvidenceCollection` | **معطّل (DISABLED)** | - | غير محدد في دليل التدقيق وتأجيل رفع الوثائق (`ARCH-PLAN-01`). | `409 Conflict` مع `TRANSITION_DISABLED_UNRESOLVED_GOVERNANCE` |
| **`T-03`** | `EvidenceCollection` | `Assessment` | **معطّل (DISABLED)** | - | بانتظار استكمال متطلبات مرحلة الأدلة والتسليم الميداني. | `409 Conflict` مع `TRANSITION_BLOCKED_PENDING_MODULE` |
| **`T-04`** | `Assessment` | `QualityReview` | **معطّل (DISABLED)** | - | بانتظار بناء منظومة تسجيل الملاحظات وإعداد المسودات. | `409 Conflict` مع `TRANSITION_BLOCKED_PENDING_MODULE` |
| **`T-05`** | `QualityReview` | `Assessment` | **معطّل (DISABLED)** | - | لغموض دلالته بين تعديل التقرير وإعادة التقييم الميداني وغياب سجل المسودات. | `409 Conflict` مع `TRANSITION_DISABLED_SEMANTIC_AMBIGUITY` |
| **`T-06`** | `QualityReview` | `CapPlanRequired` | **معطّل (DISABLED)** | - | بانتظار بناء منظومة إدارة عدم المطابقة ومسار خطط الـ CAP. | `409 Conflict` مع `TRANSITION_BLOCKED_PENDING_MODULE` |
| **`T-07`** | `QualityReview` | `ReadyForClosure` | **معطّل (DISABLED)** | - | بانتظار اكتمال دورة مراجعة التقارير واعتمادها. | `409 Conflict` مع `TRANSITION_BLOCKED_PENDING_MODULE` |
| **`T-08`** | `CapPlanRequired` | `CorrectiveActions` | **معطّل (DISABLED)** | - | بانتظار اعتماد خطة الـ CAP. | `409 Conflict` مع `TRANSITION_BLOCKED_PENDING_MODULE` |
| **`T-09`** | `CorrectiveActions` | `ReadyForClosure` | **معطّل (DISABLED)** | - | بانتظار التحقق من فاعلية الإجراءات التصحيحية. | `409 Conflict` مع `TRANSITION_BLOCKED_PENDING_MODULE` |
| **`T-10`** | `ReadyForClosure` | `Closed` | **معطّل (DISABLED)** | - | بانتظار صدور قرار الجامعة المؤسسي الحاسم لتقييمات الامتثال ونسب الاحتساب. | `409 Conflict` مع `TRANSITION_BLOCKED_PENDING_INSTITUTIONAL_DECISION` |
| **أي انتقال آخر** | أي حالة | أي حالة غير متسلسلة | **معطّل (DISABLED)** | - | مخالفة تسلسل الحالات المنطقي (مثل القفز من Draft إلى Closed). | `409 Conflict` مع `INVALID_TRANSITION_SEQUENCE` |
| **تدقيق مغلق** | `Closed` | أي حالة | **محظور نهائياً** | - | التدقيق المغلق نهائي ولا يقبل أي تعديل. | `409 Conflict` مع `AUDIT_ALREADY_CLOSED` |
| **حالة غير معرّفة** | أي حالة | غير موجودة في DB | **مرفوض** | - | ليست من الحالات الـ 9 المسموحة في قيد `chk_audits_status`. | `400 BadRequest` مع `UNSUPPORTED_TARGET_STATUS` |

---

## 5. Idempotency & Concurrency Engineering (هندسة عدم التكرار والتزامن)

### 5.1 البصمة المشفرة بالأطوال (Length-Prefixed Canonical Encoding)
لمنع حدوث أي تصادم ناتج عن دمج النصوص البسيط (`Naive Concatenation`)، تم اعتماد ترميز صارم يسبق كل حقل بطوله الحقيقي متبوعاً بنقطتين:
```csharp
var canonical = $"{auditIdStr.Length}:{auditIdStr}|{toStatusStr.Length}:{toStatusStr}|{reasonStr.Length}:{reasonStr}|{actorIdStr.Length}:{actorIdStr}";
```
- **خاصية رياضية قطعية:** يستحيل رياضياً نقل أي رمز من حقل إلى حقل مجاور وتوليد نفس البصمة، لأن تغير طول الحقل يغير بادئة الطول المشفرة مما ينتج قيمة SHA-256 مختلفة تماماً.
- يتم حفظ البصمة في عمود `metadata` بصيغة JSON:
  ```json
  {
    "request_fingerprint": "a3f5b...64hex",
    "canonical_payload": {
      "audit_id": "...",
      "to_status": "Ready",
      "reason": "...",
      "actor_id": "..."
    }
  }
  ```

### 5.2 سلوكيات الأصالة وإعادة التشغيل (Replay Behaviors)
1. **نفس المفتاح + نفس البصمة:** يعيد النظام نتيجة الانتقال السابقة برمز `200 OK` وترويسة `Idempotency-Replayed: true` دون إنشاء سجل مكرر في `workflow_transitions`.
2. **نفس المفتاح + بصمة مختلفة (تغيير السبب أو الحالة):** يرفض النظام الطلب فوراً برمز `409 Conflict` والكود `IDEMPOTENCY_KEY_PAYLOAD_MISMATCH`.
3. **نفس المفتاح مستخدم لتدقيق آخر:** يرفض النظام الطلب برمز `409 Conflict` والكود `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES`.
4. **التحقق من صحة المفتاح:** يجب ألا يكون فارغاً أو مسافات بيضاء، وألا يتجاوز طوله 100 حرف، وإلا يُرفض بـ `400 BadRequest` والكود `INVALID_IDEMPOTENCY_KEY`.

### 5.3 حماية التزامن والمعاملات الذرية (Concurrency & Atomic Transactions)
```mermaid
sequenceDiagram
    autonumber
    actor Client
    participant Controller as AuditsController
    participant Service as AuditService
    participant DB as PostgreSQL (zu_iso_test_db)

    Client->>Controller: POST /api/v1/audits/{id}/transitions
    Controller->>Controller: Validate Claims (Role & ActorId) & IdempotencyKey
    Controller->>Service: TransitionAuditAsync(id, request, actorId)
    Service->>DB: Pre-check IdempotencyKey in workflow_transitions
    alt Key already exists
        Service-->>Controller: Replay or Conflict (409)
        Controller-->>Client: Response (200 + Replay Header or 409)
    else Key is new
        Service->>DB: BeginTransactionAsync()
        Service->>DB: ADO.NET: SELECT ... FROM audits WHERE id = @id FOR UPDATE;
        Note over DB: Exclusive Row-Level Lock Acquired
        Service->>DB: Post-lock idempotency re-check
        Service->>Service: ValidateTransitionRulesAsync (T-01 invariants)
        Service->>DB: UPDATE audits SET current_status = 'Ready'
        Service->>DB: INSERT INTO workflow_transitions (...)
        Service->>DB: CommitAsync()
        Note over DB: Lock Released & Transaction Committed Atomically
        Service-->>Controller: Return TransitionResult
        Controller-->>Client: 200 OK (Updated AuditDetailDto)
    end
```
- **حسم سباق التزامن بين تدقيقات مختلفة:** إذا حاول طلّابان متزامنان استخدام نفس المفتاح لتدقيقين مختلفين، يقفل كل طلب صف تدقيقه الخاص، ثم يحاول أحدهما إدراج المفتاح في `workflow_transitions` وينجح، بينما يصطدم الآخر بقيد `uq_transition_idempotency` (`SqlState == "23505"`). يقوم المحرك باعتراض الاستثناء، وإجراء `Rollback` فوري، ثم استرجاع السجل الفائز والتحقق من `AuditId` وإرجاع `409 Conflict` مع كود `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES` بسلامة تامة دون انهيار الخادم.

---

## 6. Test Database Identity & Isolation Evidence (إثبات عزل وهوية قاعدة الاختبار)

تم تأكيد وتطبيق حواجز العزل الصارمة عبر `TestWebApplicationFactory` و `TestDatabaseIsolationInterceptor`:
1. **اسم قاعدة البيانات المعتمدة للاختبار:** `zu_iso_test_db`.
2. **المستخدم المصرح به للاختبار:** `zu_iso_test_user`.
3. **الاعتراض الفوري (Hard Interceptor):** أي محاولة اتصال بقاعدة البيانات التشغيلية `zu_iso_db` أو باستخدام أي مستخدم آخر تطلق استثناء `InvalidOperationException` وتوقف الاختبارات فورياً.
4. **أدلة الفحص المباشر لقاعدة الاختبار:**
   - جدول `audits` في `zu_iso_test_db` يحتوي على سجلات التدقيق الاختبارية في مختلف الحالات (`Draft`, `Ready`, `Closed`, إلخ).
   - جدول `workflow_transitions` في `zu_iso_test_db` يحتوي على انتقالات `T-01` وتوثيق البصمات الرقمية.

---

## 7. Operational Database Isolation & Zero Touch Proof (إثبات عدم المساس بقاعدة الإنتاج)

أُجري فحص مباشر عبر `psql` تحت حساب النظام `postgres` للتحقق من سلامة قاعدة البيانات التشغيلية `zu_iso_db`:
1. **جدول `quality_officer_appointments`:**
   - تم التحقق من بقاء التكليفات الأصلية دون تعديل.
   - العمود `termination_reason` **غير موجود** أصلاً في `zu_iso_db` (مما يثبت عدم تنفيذ أي Migration عليها).
2. **جدول `audits` في `zu_iso_db`:**
   ```sql
   SELECT id, organizational_unit_id, current_status, lead_auditor_user_id FROM audits;
   -- Result: (0 rows)
   ```
   لا يوجد أي سجل تدقيق أو انتقال في قاعدة البيانات التشغيلية نهائياً.
3. **أوامر Git:**
   - تم الالتزام التام بـ **صفر أوامر Git** (`git status`, `git add`, `git diff`, إلخ لم تُستدعَ مطلقاً).

---

## 8. Full Test Results (نتائج الاختبارات التفصيلية)

تم تشغيل حزمة الاختبارات الكاملة لـ `ZU.IsoSystem.Api.Tests` وتكللت بالنجاح بنسبة 100%:

```text
Passed!  - Failed: 0, Passed: 80, Skipped: 0, Total: 80, Duration: 5 s - ZU.IsoSystem.Api.Tests.dll (net10.0)
```

### تفصيل الاختبارات الـ 20 الجديدة في `AuditTransitionTests.cs`:
1. `T01_QualityManager_SuccessfullyExecutes_Transition_Draft_To_Ready` — ✅ نجاح ترقية المسودة إلى Ready لمدير الجودة.
2. `T01_DraftAudit_WithoutLeadAuditor_IsRejectedWith400` — ✅ رفض الترقية عند غياب المدقق الرئيس بـ 400 و `LEAD_AUDITOR_REQUIRED`.
3. `T01_InvalidSchedulingDates_IsRejectedWith400` — ✅ رفض الترقية بتواريخ غير صالحة بـ 400 و `INVALID_AUDIT_SCHEDULE_DATES`.
4. `T01_LeadAuditor_And_QualityOfficer_Receive403` — ✅ حظر المدقق الرئيس ومسؤول الجودة بـ 403 Forbidden.
5. `Idempotency_SameKey_SameRequest_ReturnsReplay` — ✅ إعادة الاستجابة السابقة وترويسة `Idempotency-Replayed: true` ومنع تكرار السجل.
6. `Idempotency_SameKey_WithChangedReason_Returns409` — ✅ كشف تعديل سبب الانتقال ورفضه بـ 409 و `IDEMPOTENCY_KEY_PAYLOAD_MISMATCH`.
7. `Idempotency_SameKey_ReusedForAnotherAudit_Returns409` — ✅ كشف إعادة استخدام المفتاح لتدقيق آخر ورفضه بـ 409 و `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES`.
8. `Concurrency_ConcurrentSameKeyRequests_DoNotCreateDuplicateTransitions` — ✅ 5 طلبات متزامنة بنفس المفتاح: نجاح تام دون تكرار أي سجل.
9. `Concurrency_ConcurrentSameKeyRequests_AcrossDifferentAudits_AreHandledCorrectly` — ✅ طلبان متزامنان بنفس المفتاح لتدقيقين مختلفين: نجاح أحدهما ورفض الآخر بـ 409 و `IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES`.
10. `Transaction_Failure_RollsBack_BothStatusAndTransitionRecord` — ✅ التراجع الذري التام عند فشل الاشتراطات، ونجاح إعادة المحاولة بعد التصحيح.
11-19. `DisabledTransitions_T02_Through_T10_AreRejectedWithDocumented409` (9 حالات اختبار Theory):
   - `Ready -> EvidenceCollection` -> 409 `TRANSITION_DISABLED_UNRESOLVED_GOVERNANCE` ✅
   - `EvidenceCollection -> Assessment` -> 409 `TRANSITION_BLOCKED_PENDING_MODULE` ✅
   - `Assessment -> QualityReview` -> 409 `TRANSITION_BLOCKED_PENDING_MODULE` ✅
   - `QualityReview -> Assessment` -> 409 `TRANSITION_DISABLED_SEMANTIC_AMBIGUITY` ✅
   - `QualityReview -> CapPlanRequired` -> 409 `TRANSITION_BLOCKED_PENDING_MODULE` ✅
   - `QualityReview -> ReadyForClosure` -> 409 `TRANSITION_BLOCKED_PENDING_MODULE` ✅
   - `CapPlanRequired -> CorrectiveActions` -> 409 `TRANSITION_BLOCKED_PENDING_MODULE` ✅
   - `CorrectiveActions -> ReadyForClosure` -> 409 `TRANSITION_BLOCKED_PENDING_MODULE` ✅
   - `ReadyForClosure -> Closed` -> 409 `TRANSITION_BLOCKED_PENDING_INSTITUTIONAL_DECISION` ✅
20. `UnknownOrUnsupportedTargetStatuses_AreRejectedSafely`:
   - حالة غير موجودة في النظام -> 400 `UNSUPPORTED_TARGET_STATUS` ✅
   - محاولة تعديل تدقيق مغلق -> 409 `AUDIT_ALREADY_CLOSED` ✅
   - غياب مفتاح الأصالة -> 400 `INVALID_IDEMPOTENCY_KEY` ✅
   - قفز غير صالح في التسلسل (Draft -> Closed) -> 409 `INVALID_TRANSITION_SEQUENCE` ✅

---

## 9. Observations & Limitations (الملاحظات والحدود المعمارية)

1. **الواجهة الأمامية (Frontend - Stage 6.2):** لم يتم تعديل أي ملف في الواجهة الأمامية، وهي مهيأة الآن لاستقبال نقطة النهاية `POST /api/v1/audits/{id}/transitions` وربط أزرار التحكم في الشاشة وسجل الانتقالات الزمني.
2. **منظومة الأدلة والملاحظات (Findings & Evidence):** تبقى الجداول `evidence_documents` و `audit_findings` غير مفعلة برمجياً ولا توجد لها مسارات عمل، ولذلك تم إبقاء الانتقالات T-02 حتى T-10 معطلة ومحمية بـ Domain Guards ثابتة.
3. **خادم الواجهة الخلفية قيد التشغيل:** تم إعادة تشغيل الخادم الخلفي بنجاح على `http://localhost:5000` وهو متصل بقاعدة الاختبار `zu_iso_test_db` وجاهز لأي اختبارات أو للمرحلة التالية.

---

> [!IMPORTANT]
> **نقطة توقف تامة:** تم إنجاز Stage 6.1 وإغلاق كافة المتطلبات والاختبارات بنجاح 100%. لن يتم البدء في المرحلة 6.2 (Frontend Controls & Timeline Synchronization) دون صدور تكليف وموافقة صريحة منكم.
