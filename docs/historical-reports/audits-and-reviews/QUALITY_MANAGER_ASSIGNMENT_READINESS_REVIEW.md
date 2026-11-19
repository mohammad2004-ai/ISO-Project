# ZU-ISO-System — Quality Manager Assignment Readiness Review
## تقرير المراجعة الشاملة لجاهزية الاختبار التشغيلي الأول: تعيين مسؤول جودة للمركز الصحي

**تاريخ المراجعة:** 30 أكتوبر 2026  
**نوع المراجعة:** مراجعة قراءة فقط (READ-ONLY Architecture & Data Review)  
**العملية المستهدفة:** قيام حساب مدير الجودة (`qm.dev`) بتعيين سامر خالد (`samer.khaled`) مسؤول جودة لوحدة المركز الصحي (`HEALTH_CENTER`).  
**التصنيف الإجمالي للجاهزية:** **جاهز مع ملاحظات توثيقية (READY WITH OBSERVATIONS)**  
**حالة الاختبار اليدوي:** **جاهز للتنفيذ فوراً من الواجهة دون أي موانع تشغيلية أو تقنية.**

---

## 1. مراجعة الحسابات وقواعد البيانات (Accounts & Databases Audit)

أُجري فحص قاعدي دقيق ومباشر لقاعدة البيانات التشغيلية وقاعدة الاختبار المعزولة:

### 1.1 قاعدة البيانات الحاضنة للمستخدمين الاصطناعيين
- **قاعدة البيانات التشغيلية (`zu_iso_db`):** تحتوي حالياً على المستخدمين الاصطناعيين الثلاثة الذين تم بذرهم بنجاح وببيانات ثنائية اللغة سليمة:
  1. **سامر خالد** (`samer.khaled` — `d1111111-1111-1111-1111-111111111111`): نشط (`is_active = true`)، لا يمتلك أي أدوار مسندة حالياً (`0` أدوار في `user_role_assignments`).
  2. **ليان أحمد** (`layan.ahmad` — `d2222222-2222-2222-2222-222222222222`): نشطة (`is_active = true`)، مستخدمة إدارية تجريبية.
  3. **عمر محمود** (`omar.mahmoud` — `d3333333-3333-3333-3333-333333333333`): نشط (`is_active = true`)، مرشح تدقيق تجريبي.

### 1.2 حالة قاعدة بيانات الاختبار (`zu_iso_test_db`)
- **التحقق والتوثيق:** يتواجد المستخدمون الاصطناعيون الثلاثة أيضاً في قاعدة الاختبار `zu_iso_test_db` كنتيجة مقصودة وموثقة في تقرير التجهيز السابق ([TEST_USERS_PREPARATION_REPORT.md](file:///c:/Users/moham/Desktop/ISO%20Frontend/TEST_USERS_PREPARATION_REPORT.md))، وذلك لضمان تطابق مخطط البيانات وعدم تعارض سيناريوهات اختبارات التكامل المؤتمتة (`dotnet test` — 45 اختباراً ناجحاً بنسبة 100%) مع أي قيود مرجعية مشتركة.

### 1.3 حالة وحدة المركز الصحي (`HEALTH_CENTER`)
- **المعرف الفريد (GUID):** `66666666-6666-6666-6666-666666666666`
- **الرمز والاسم:** `HEALTH_CENTER` / `وحدة المركز الصحي` (`Health Center Unit`)
- **حالة التكليفات في `quality_officer_appointments`:**
  - عدد السجلات في `zu_iso_db`: **0 سجلات**.
  - عدد السجلات في `zu_iso_test_db`: **0 سجلات**.
- **النتيجة:** وحدة المركز الصحي **شاغرة تماماً وغير مكلّفة** في كلا القاعدتين، وجاهزة لاستقبال التكليف الأول.

### 1.4 حماية الأسرار وحساب مدير الجودة (`qm.dev`)
- تم التحقق من سلامة حساب مدير الجودة (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa`) وبقاء دوره المؤسسي الوحيد `ROLE_QUALITY_MANAGER`.
- التزاماً بالمعايير الصارمة: **لم يتم ولن يتم عرض أو تضمين أي مفاتيح تشفير JWT أو أسرار DevAuth Secret في هذا التقرير.**

---

## 2. مراجعة واجهة مدير الجودة (Quality Manager UI Inspection)

تم فحص كود الواجهة الأمامية في [`frontend/src/App.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx) بدقة:

### 2.1 صفحة ومكون إدارة مسؤولي الجودة
- تقع الواجهة داخل المكون الرئيسي تحت التبويب الثالث:
  - شرط التفعيل: `activeTab === 'officers'` (الأسطر 895–985).
  - عنوان الشاشة: **حوكمة وتكليف مسؤولي الجودة بالجامعة / Quality Officers Governance & Handover**.
  - تتصل الواجهة بالخلفية عبر دالة `fetchQualityOfficers()` المستدعية لنقطة النهاية `GET /api/v1/quality-officers`.

### 2.2 إمكانية اختيار المركز الصحي
- تعرض شبكة مسؤولي الجودة (`Officers Grid`) بطاقة مستقلة لكل وحدة تنظيمية.
- بالنسبة للمركز الصحي: نظراً لكونه غير مكلّف (`item.appointmentStatus !== 'Active'`)، تعرض البطاقة:
  - شارة الحالة: `غير مكلف` / `Unassigned` (باللون الرمادي).
  - اسم المسؤول: `غير مكلّف حالياً`.
  - الزر الإجرائي الأساسي: **تكليف مسؤول جودة / Appoint Officer** (السطر 969).
  - عند النقر على هذا الزر، يتم استدعاء الدالة `openHandoverWizard(item)` وتمرير كائن وحدة المركز الصحي.

### 2.3 ظهور سامر خالد في قائمة المرشحين
- في الخطوة الثانية من معالج التكليف والتسليم (`wizardStep === 2` — الأسطر 1241–1260)، يتم ملء قائمة الاختيار المنسدلة `<select>` من مصفوفة `candidates` المسترجعة عبر `GET /api/v1/quality-officers/candidates`.
- حيث أن دالة الباك إند [`QualityOfficerService.GetCandidatesAsync()`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/QualityOfficerService.cs#L124-L138) تستعلم عن كافة المستخدمين النشطين مرتبين بالاسم العربي، فإن **سامر خالد** يظهر صراحة في القائمة:
  ```html
  <option value="d1111111-1111-1111-1111-111111111111">
    سامر خالد (samer.khaled@zu.edu.jo)
  </option>
  ```

### 2.4 التحقق من عدم التعيين التلقائي
- **التحقق المعماري الصارم:**
  1. النقر على "تكليف مسؤول جودة" يقوم فقط بتعيين حالة React المحلية `setSelectedUnitForHandover(item)` و `setWizardStep(1)` لفتح النافذة المنبثقة.
  2. لا يتم إرسال أي طلب شبكي من نوع `POST` عند فتح النافذة أو عند التنقل بين خطوات المعالج الثلاث.
  3. اختيار المستخدم من القائمة المنسدلة في الخطوة 2 يغير فقط قيمة الحالة المحلية `newOfficerId` عبر `onChange` دون أي استدعاء للـ API.
  4. الانتقال من الخطوة 2 إلى الخطوة 3 يتطلب إجبارياً اختيار مرشح وكتابة مبرر مؤسسي `appointmentReason.trim()` وإلا يتم إيقاف المستخدم برسالة تنبيهية.
  5. الاستدعاء الفعلي لنقطة النهاية `POST /api/v1/quality-officers/appoint` محصور حصراً وصراحة في دالة `handleExecuteAppointment` (السطر 292)، والتي لا تُستدعى إلا عند قيام المستخدم بالنقر المباشر على زر الاعتماد النهائي في الخطوة الثالثة: **اعتماد قرار التكليف ونقل المهام** (`Confirm Appointment`).

---

## 3. مراجعة API التعيين (`POST /api/v1/quality-officers/appoint`)

تمت مراجعة وحدة التحكم [`QualityOfficersController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/QualityOfficersController.cs#L82-L113) والخدمة [`QualityOfficerService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/QualityOfficerService.cs#L140-L231):

### 3.1 الحقول المطلوبة في الطلب (`AppointOfficerRequest`)
تتطلب بنية الطلب في كود الباك إند:
1. `OrganizationalUnitId` (`Guid` — إلزامي `[Required]`): معرف وحدة المركز الصحي.
2. `NewOfficerUserId` (`Guid` — إلزامي `[Required]`): معرف المستخدم المراد تعيينه (سامر خالد).
3. `Reason` (`string` — إلزامي `[Required]` مع حد أدنى 5 أحرف `[MinLength(5)]`): المبرر الإداري الرسمي للتعيين.
4. `TaskHandovers` (`List<TaskHandoverItemDto>?` — اختياري): مصفوفة تصريف المهام الجارية في حال وجود مهام منقولة.

### 3.2 اشتراط دور مدير الجودة (Quality Manager Role Enforcement)
- نقطة النهاية محمية بالسمة الصريحة: `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]`.
- إذا حاول أي مستخدم لا يحمل هذا الدور طلب النقطة، يعيد إطار العمل فوراً: `HTTP 403 Forbidden`.
- يتم التحقق الإضافي من أن معرف المستخدم المتصل `callerUserId` مسجل ونشط في قاعدة البيانات عبر `await _authService.IsUserActiveAsync(callerUserId)` وإلا يُرفض بـ `403 Forbid()`.

### 3.3 التحقق البرمجي من صحة وصلاحية أطراف التعيين
تتحقق الدالة `AppointOfficerAsync` قبل إجراء أي تعديل من:
1. وجود الوحدة التنظيمية المستهدفة في قاعدة البيانات (`_db.OrganizationalUnits.FindAsync`).
2. وجود المستخدم المراد تعيينه في جدول المستخدمين (`_db.Users.FindAsync`).
3. وجود المستخدم القائم بالتعيين في النظام.
- في حال عدم تحقق أي من هذه الشروط، يتم رمي `ArgumentException`، مما يجعل المتحكم يعيد استجابة واضحة من نوع `HTTP 400 Bad Request` برسالة الخطأ المناسبة.

### 3.4 المعاملة الآمنة والذرية (Transactional Safety)
- تتم كافة عمليات الإنشاء والتعديل والإسناد ضمن سياق واحد لـ Entity Framework Core (`IsoDbContext`):
  1. تحديث التكليف النشط السابق (إن وجد) وإغلاقه.
  2. إضافة سجل التكليف الجديد في `quality_officer_appointments`.
  3. إسناد الدور المؤسسي `ROLE_QUALITY_OFFICER` في جدول `user_role_assignments` مقيداً بوحدة المركز الصحي.
  4. استدعاء أمر الحفظ الذري الموحد: `await _db.SaveChangesAsync();`.
- ينفذ EF Core هذه العمليات ضمن معاملة قاعدة بيانات ضمنية (Implicit Database Transaction)؛ إذا حدث أي خطأ أثناء الحفظ، تفشل المعاملة بالكامل وتتراجع (Automatic Rollback)، مما يمنع حدوث أي حالة بيانات مجزأة أو غير متناسقة.

### 3.5 منع التكليفات المتعارضة أو المكررة
- **منع التعارض المؤسسي:** يستعلم الكود عن التكليف النشط القائم للوحدة `AppointmentStatus == "Active"`؛ إن وجد، يحوله فوراً إلى `Superceded` ويسجل تاريخ انتهاء الصلاحية `EffectiveToUtc = DateTime.UtcNow`، مما يضمن استحالة وجود أكثر من مسؤول جودة نشط واحد في نفس الوقت للوحدة.
- **منع تكرار الدور:** يفحص الكود جدول `user_role_assignments` للتأكد من عدم وجود الدور `ROLE_QUALITY_OFFICER` مسبقاً لنفس المستخدم والوحدة، ولا يضيفه إلا إذا كان غير موجود.

### 3.6 حفظ السجل التاريخي للأنساب (ADR-12 Lineage Preservation)
- النظام لا يقوم نهائياً بأي حذف فيزيائي (No Hard Deletes).
- التكليفات السابقة تظل محفوظة في قاعدة البيانات لضمان نسبة الوثائق والقرارات السابقة لمسؤوليها الأصليين بصورة دائمة.
- السجل الجديد يربط المسؤول السابق `previous_officer_user_id` والمسؤول الجديد ومُصدر القرار ومصفوفة المهام.
- يمكن استعراض الخط الزمني لأي وحدة عبر `GET /api/v1/quality-officers/history/{unitId}`.

### 3.7 سلوك النظام عند الفشل
- **فشل التحقق الأولي:** يعاد `400 Bad Request` دون لمس قاعدة البيانات.
- **فشل قاعدة البيانات أو الشبكة:** ترمي الدالة استثناءً غير معالج يلتقطه الـ Middleware ليعيد `500 Internal Server Error`، مع تراجع كامل للعملية وبقاء الجداول كما هي.

---

## 4. مراجعة دخول المستخدم بعد التعيين (Post-Assignment Login & Scoping)

تمت مراجعة [`AuthService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuthService.cs) و [`AuditsController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs):

### 4.1 آلية DevLogin الحالية
- تعمل المصادقة حالياً عبر: `POST /api/v1/auth/dev-login`.
- **المدخلات:** اسم المستخدم `username` وترويسة السر السري للمطور `X-Dev-Secret` (أو الحقل `devSecret`).
- **شروط النجاح الصارمة في `AuthService`:**
  1. أن يكون التطبيق في بيئة التطوير `Development`.
  2. مطابقة السر السري للمطور مع الإعدادات المعتمدة.
  3. أن يكون المستخدم مسجلاً ونشطاً في قاعدة البيانات (`is_active = true`).
  4. **أن يمتلك المستخدم دوراً مؤسسياً واحداً على الأقل في `user_role_assignments`**.

### 4.2 محاكاة تسجيل دخول سامر خالد
- **قبل التعيين (الوضع الحالي):**
  - لا يمتلك سامر أي دور في `user_role_assignments` (`roles.Count == 0`).
  - إذا حاول تسجيل الدخول الآن عبر `dev-login`، يرفض النظام طلبه فوراً بـ `401 Unauthorized` مع رسالة: `User samer.khaled has no role assignments in database`.
- **بعد التعيين من مدير الجودة:**
  - عند قيام مدير الجودة باعتماد التعيين، تضيف الدالة `AppointOfficerAsync` سجلاً في `user_role_assignments` بالدور `ROLE_QUALITY_OFFICER` مربوطاً بوحدة المركز الصحي `66666666-6666-6666-6666-666666666666`.
  - عند قيام سامر بطلب `POST /api/v1/auth/dev-login` باسم `samer.khaled`:
    1. يتحقق النظام من نشاطه ويسترجع أدواره: `["ROLE_QUALITY_OFFICER"]`.
    2. تفحص الدالة السطر 87 في `AuthService`:
       ```csharp
       if (roles.Contains("ROLE_QUALITY_OFFICER"))
       {
           var activeAppt = await _db.QualityOfficerAppointments
               .Include(q => q.OrganizationalUnit)
               .AsNoTracking()
               .FirstOrDefaultAsync(q => q.NewOfficerUserId == user.Id && q.AppointmentStatus == "Active");

           if (activeAppt != null)
           {
               assignedUnitId = activeAppt.OrganizationalUnitId;
               assignedUnitNameAr = activeAppt.OrganizationalUnit.NameAr;
           }
       }
       ```
    3. يستخرج النظام وحدة التعيين: `66666666-6666-6666-6666-666666666666` واسمها `وحدة المركز الصحي`.
    4. يُصدر رمز JWT موقع رقمياً يتضمن الـ Claim: `unit_id = 66666666-6666-6666-6666-666666666666` ودور `ROLE_QUALITY_OFFICER`.
    5. يعيد الـ API بيانات المستخدم متضمنة `AssignedUnitId`.

### 4.3 العزل الصارم للصلاحيات بالمركز الصحي (Strict Unit Scoping)
- في متحكم التدقيقات [`AuditsController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuditsController.cs#L54-L68):
  - يتم فحص هوية مسؤول الجودة واسترجاع وحدته التنظيمية النشطة.
  - إذا حاول مسؤول الجودة استعلام قائمة التدقيقات: يُفرض قسراً فلتر الوحدة `filter.UnitId = assignedUnitId.Value;`، ويُمنع نهائياً من رؤية تدقيقات كليات أو مراكز أخرى.
  - إذا حاول فتح تفاصيل تدقيق لا يتبع المركز الصحي: يعيد الـ API فوراً `403 Forbidden` بموجب التحقق الصريح: `if (audit.OrganizationalUnitId != assignedUnitId.Value) return Forbid();`.
- **الخلاصة:** لا توجد مصادقة بكلمات مرور مفترضة، وسامر خالد سيكون محكوماً بعزل صارم بنطاق المركز الصحي فور تعيينه.

---

## 5. المراجعة النقدية لسكربت بذر المستخدمين (`scripts/seed_synthetic_test_users.sql`)

أُجري فحص نقدي لبنية السكربت الحالي [`scripts/seed_synthetic_test_users.sql`](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/seed_synthetic_test_users.sql):

### 5.1 مخاطر استخدام `ON CONFLICT (username) DO UPDATE SET`
1. **خطر الكتابة فوق بيانات الحسابات القائمة (Inadvertent Data Mutation):**
   - العبارة الحالية:
     ```sql
     ON CONFLICT (username) DO UPDATE SET
         full_name_ar = EXCLUDED.full_name_ar,
         full_name_en = EXCLUDED.full_name_en,
         email = EXCLUDED.email,
         is_active = EXCLUDED.is_active;
     ```
   - إذا تم تشغيل هذا السكربت مستقبلاً في بيئة تحتوي مسبقاً على مستخدم بنفس اسم المستخدم `samer.khaled` ولكن ببيانات أو بريد مختلف، فإن هذا السكربت سيقوم قسراً وبصمت بتعديل اسمه وبريده وحالة نشاطه دون أي تحذير، مما قد يتلف بيانات حقيقية أو إعدادات اختبارات مخصصة.
2. **عدم تغطية القيود الفريدة الأخرى (Constraint Conflict Risk):**
   - جدول `users` يحتوي على قيود فريدة متعددة: المفتاح الأساسي `id`، والعمود `username`، والعمود `email`.
   - استخدام `ON CONFLICT (username)` لا يعالج تعارض الـ `id` أو `email` في حال تطابقهما مع مستخدم آخر باسم مستخدم مختلف، مما قد يؤدي إلى فشل السكربت بخطأ `duplicate key value violates unique constraint`.
3. **مخالفة مبدأ الحياد غير التدميري للبيانات (Non-Destructive Seeding):**
   - بذور البيانات التجريبية يجب أن تكون إضافية فقط (Additive/Idempotent) ولا ينبغي أن تعدل السجلات الموجودة إطلاقاً في حال وجودها المسبق.

### 5.2 البديل الهندسي المقترح الأكثر أماناً (للتطبيق المستقبلي)
دون تعديل السكربت الحالي في هذه الجلسة، يُوصى باعتماد أحد البديلين التاليين مستقبلاً:

#### البديل المقترح (أ): نمط التجاوز الآمن عند التعارض (`DO NOTHING`)
```sql
INSERT INTO users (id, username, email, full_name_ar, full_name_en, is_active, created_at_utc)
VALUES 
    ('d1111111-1111-1111-1111-111111111111', 'samer.khaled', 'samer.khaled@zu.edu.jo', 'سامر خالد', 'Samer Khaled', TRUE, clock_timestamp()),
    ('d2222222-2222-2222-2222-222222222222', 'layan.ahmad', 'layan.ahmad@zu.edu.jo', 'ليان أحمد', 'Layan Ahmad', TRUE, clock_timestamp()),
    ('d3333333-3333-3333-3333-333333333333', 'omar.mahmoud', 'omar.mahmoud@zu.edu.jo', 'عمر محمود', 'Omar Mahmoud', TRUE, clock_timestamp())
ON CONFLICT (username) DO NOTHING;
```
*الميزة:* إذا وُجد الحساب مسبقاً، يتجاوزه المحرك بسلام تام دون تعديل أي من حقوله.

#### البديل المقترح (ب): نمط الفحص المانع الشامل (`WHERE NOT EXISTS`)
```sql
INSERT INTO users (id, username, email, full_name_ar, full_name_en, is_active, created_at_utc)
SELECT 'd1111111-1111-1111-1111-111111111111', 'samer.khaled', 'samer.khaled@zu.edu.jo', 'سامر خالد', 'Samer Khaled', TRUE, clock_timestamp()
WHERE NOT EXISTS (
    SELECT 1 FROM users WHERE id = 'd1111111-1111-1111-1111-111111111111' OR username = 'samer.khaled' OR email = 'samer.khaled@zu.edu.jo'
);
```
*الميزة:* يوفر حصانة شاملة ضد انتهاك أي من القيود الفريدة الثلاثة.

---

## 6. خلاصة التقييم والتصنيف النهائي (Final Readiness Classification)

| مجال الفحص | الملاحظات الفنية | التقييم |
|---|---|:---:|
| **قواعد البيانات والحسابات** | المستخدمون الاصطناعيون الثلاثة موجودون وجاهزون؛ المركز الصحي شاغر وغير مكلّف (0 تكليفات)؛ حساب `qm.dev` محمي وسليم؛ لا توجد أي أسرار مكشوفة. | **جاهز (READY)** |
| **واجهة مدير الجودة** | تبويب مسؤولي الجودة جاهز؛ بطاقة المركز الصحي تتيح فتح المعالج؛ سامر خالد يظهر في قائمة المرشحين؛ لا يوجد أي تعيين تلقائي قبل الإقرار الصريح. | **جاهز (READY)** |
| **API التعيين (`appoint`)** | الحقول مدققة بالكامل؛ الصلاحية محصورة بمدير الجودة؛ المعاملة ذرية في EF Core؛ منع التكليفات المكررة؛ الحفظ التاريخي الكامل للنسبة والمهام. | **جاهز (READY)** |
| **دخول المستخدم بعد التعيين** | آلية DevLogin جاهزة وتعتمد على الأدوار القاعدية؛ استخراج وحدة التعيين للمركز الصحي مؤكد؛ عزل الصلاحيات مطبق في كافة الـ Endpoints. | **جاهز (READY)** |
| **سكربت بذر المستخدمين** | السكربت أدى وظيفته بنجاح، وتوجد ملاحظة فنية على `DO UPDATE` يُفضل معالجتها مستقبلاً باعتماد `DO NOTHING` لمنع أي تعديل غير مقصود. | **ملاحظة فنية (OBSERVATION)** |

### التصنيف الإجمالي النهائي:
## **READY WITH OBSERVATIONS**

### القرار التشغيلي النهائي:
**لا توجد أي موانع برمجية أو إجرائية أو قاعدية تعيق البدء في الاختبار التشغيلي اليدوي الأول.**  
البيئة جاهزة تماماً للقيام بتسجيل الدخول كمدير جودة (`qm.dev`)، وفتح تبويب مسؤولي الجودة، واختيار وحدة المركز الصحي، وتعيين سامر خالد (`samer.khaled`) كمسؤول جودة معتمد لها عبر معالج التكليف والتسليم.

---
*تم إعداد هذا التقرير في وضع القراءة فقط (READ-ONLY) بالكامل دون إجراء أي تعديل على الكود أو قاعدة البيانات أو مستودع Git، وتوقفت بالكامل بانتظار توجيهاتكم وموافقتكم الكريمة.*

