# ZU-ISO-System — Synthetic Test Users Preparation Report
## First Operational Test: Quality Manager Assignment
### تقرير تجهيز الحسابات الاصطناعية للاختبار التشغيلي الأول

**تاريخ التوثيق:** 30 أكتوبر 2026  
**المستخدم المستهدف:** مدير الجودة (`Quality Manager` — `qm.dev`)  
**الهدف:** تجهيز البيئة لاختبار قدرة مدير الجودة على تعيين مسؤول جودة (`Quality Officer`) للمركز الصحي (`Health Center Unit`)  
**الحالة العامة:** مكتمل ومتحقق منه بنجاح 100% (COMPLETED & VERIFIED)  

---

## 1. الفحص الشامل لما قبل التنفيذ (Pre-Execution Audit)

أُجري فحص هندسي وقاعدي دقيق للحالة القائمة قبل إجراء أي تعديل:

### 1.1 بنية جدول المستخدمين (`users` Schema)
- **الأعمدة الإلزامية:**
  - `id`: `uuid` (Primary Key).
  - `username`: `character varying` (Unique Key).
  - `email`: `character varying` (Unique Key).
  - `full_name_ar`: `character varying` (NOT NULL).
  - `full_name_en`: `character varying` (NOT NULL).
  - `is_active`: `boolean` (NOT NULL, Default: `true`).
  - `created_at_utc`: `timestamp with time zone` (NOT NULL, Default: `clock_timestamp()`).
- **الأعمدة الاختيارية:**
  - `password_hash`: `character varying` (Nullable).
  - `phone_number`: `character varying` (Nullable).

---

### 1.2 آلية المصادقة الحالية وتخزين كلمات المرور
- **الواقع البرمجي الصريح:** لا توجد حالياً في نظام الـ API أي نقاط نهاية لمصادقة كلمات المرور التقليدية (Password Authentication)، ولا توجد أي خوارزمية تشفير كلمات مرور (مثل BCrypt أو Argon2 أو PBKDF2) في الكود الخلفي.
- **حقل `password_hash`:** قيمته `NULL` لكافة المستخدمين المؤسسيين والتجريبيين الحاليين.
- **آلية المصادقة المعتمدة والمطبقة:**
  - المصادقة التطويرية الآمنة عبر نقطة النهاية: `POST /api/v1/auth/dev-login`.
  - التحقق يعتمد على مطابقة `username` مع مستخدم نشط في قاعدة البيانات (`is_active = true`)، وامتلاكه لدور مؤسسي واحد على الأقل في جدول `user_role_assignments`، ومطابقة السر السري للمطور الممرر عبر ترويسة `X-Dev-Secret` مع السر المخزن في User Secrets (`DevAuth:Secret`).
  - عند النجاح، يتم إصدار رمز JWT مشفر وموقع رقمياً (HMAC-SHA256).

---

### 1.3 حالة حساب مدير الجودة (`qm.dev`)
- **المعرف (GUID):** `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa`
- **اسم المستخدم:** `qm.dev`
- **البريد الإلكتروني:** `qm.dev@zu.edu.jo`
- **الاسم العربي:** `د. أحمد الزعبي [حساب تجريبي للتطوير]`
- **الاسم الإنجليزي:** `Dr. Ahmad Al-Zoubi [Dev Test Account]`
- **الحالة:** نشط (`is_active = true`).
- **الدور المسند:** `ROLE_QUALITY_MANAGER` في `user_role_assignments`.
- **التحقق:** الحساب سليم ومحافظ عليه بالكامل دون أي تعديل.

---

### 1.4 التحقق من وحدة المركز الصحي (`Health Center`) والتكليفات القائمة
- **المعرف (GUID):** `66666666-6666-6666-6666-666666666666`
- **الرمز المؤسسي:** `HEALTH_CENTER`
- **الاسم العربي:** `وحدة المركز الصحي`
- **الاسم الإنجليزي:** `Health Center Unit`
- **التصنيف:** `Center`
- **الحالة:** نشطة (`is_active = true`).
- **فحص تكليفات مسؤولي الجودة:**
  - الاستعلام في `quality_officer_appointments` للمركز الصحي أعاد: **0 سجلات**.
  - **التحقق الصارم:** لا يوجد أي مسؤول جودة معيّن للمركز الصحي حالياً، وبقيت الوحدة غير مكلّفة كما تنص التعليمات.

---

## 2. الحسابات الاصطناعية التي أُضيفت (Synthetic Accounts Added)

تمت إضافة ثلاثة مستخدمين تجريبيين اصطناعيين باستخدام نص برمجي قابل لإعادة التشغيل والتكرار بأمان تام (`scripts/seed_synthetic_test_users.sql`):

| # | الاسم العربي | الاسم الإنجليزي | اسم المستخدم | البريد الإلكتروني التجريبي | المعرف الفريد (GUID) | الدور / المسمى الوظيفي المستهدف |
|---|---|---|---|---|---|---|
| 1 | **سامر خالد** | Samer Khaled | `samer.khaled` | `samer.khaled@zu.edu.jo` | `d1111111-1111-1111-1111-111111111111` | **مرشح مسؤول جودة (المستهدف لتعيين المركز الصحي)** |
| 2 | **ليان أحمد** | Layan Ahmad | `layan.ahmad` | `layan.ahmad@zu.edu.jo` | `d2222222-2222-2222-2222-222222222222` | موظفة إدارية (كادر إداري) |
| 3 | **عمر محمود** | Omar Mahmoud | `omar.mahmoud` | `omar.mahmoud@zu.edu.jo` | `d3333333-3333-3333-3333-333333333333` | مدقق داخلي تجريبي (مرشح تدقيق) |

---

## 3. التكامل الوظيفي وآلية الدخول (Functional Integration & Auth)

### 3.1 ظهور المرشحين في واجهة تكليف مسؤولي الجودة
- دالة استرجاع المرشحين في الباك إند [`QualityOfficerService.GetCandidatesAsync()`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/QualityOfficerService.cs#L124-L138) تستعلم عن:
  `_db.Users.Where(u => u.IsActive).OrderBy(u => u.FullNameAr)`
- بمجرد إدراج هؤلاء المستخدمين، يظهرون تلقائياً وبشكل فوري في القائمة المنسدلة لمعالج التكليف والتسليم (`Quality Officer Handover Wizard`) لدى مدير الجودة:
  - `سامر خالد (samer.khaled@zu.edu.jo)`
  - `ليان أحمد (layan.ahmad@zu.edu.jo)`
  - `عمر محمود (omar.mahmoud@zu.edu.jo)`

### 3.2 دورة حياة الصلاحيات عند التعيين (Role Lifecycle)
- **الحالة الراهنة للمرشح سامر خالد:** لا يمتلك أي دور مسند في `user_role_assignments` لضمان عدم منحه أي صلاحية مسبقة دون قرار رسمي من مدير الجودة.
- **السلوك التلقائي المعتمد عند التكليف:** عند قيام مدير الجودة بتعيين سامر خالد للمركز الصحي عبر معالج الواجهة، تستدعي الواجهة `POST /api/v1/quality-officers/appoint`، وتقوم الدالة `AppointOfficerAsync` تلقائياً بما يلي:
  1. إنشاء سجل تكليف رسمي نشط في جدول `quality_officer_appointments` للمركز الصحي.
  2. إسناد الدور المؤسسي `ROLE_QUALITY_OFFICER` مقيداً بوحدة المركز الصحي (`HEALTH_CENTER`) في جدول `user_role_assignments`.
  3. تفعيل قدرة المستخدم `samer.khaled` على تسجيل الدخول لاحقاً عبر `dev-login` كمسؤول جودة مقيد بنطاق المركز الصحي.

---

## 4. نص التغذية القابل لإعادة التشغيل (Idempotent Seed Script)

تم إنشاء وتوثيق الملف البرمجي:  
[`scripts/seed_synthetic_test_users.sql`](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/seed_synthetic_test_users.sql)

```sql
-- ==============================================================================
-- ZU-ISO-System — Synthetic Test Users Seed Script
-- Idempotent insertion of synthetic test users for Quality Manager operational testing
-- Target: users table
-- ==============================================================================

INSERT INTO users (id, username, email, full_name_ar, full_name_en, is_active, created_at_utc)
VALUES 
    (
        'd1111111-1111-1111-1111-111111111111',
        'samer.khaled',
        'samer.khaled@zu.edu.jo',
        'سامر خالد',
        'Samer Khaled',
        TRUE,
        clock_timestamp()
    ),
    (
        'd2222222-2222-2222-2222-222222222222',
        'layan.ahmad',
        'layan.ahmad@zu.edu.jo',
        'ليان أحمد',
        'Layan Ahmad',
        TRUE,
        clock_timestamp()
    ),
    (
        'd3333333-3333-3333-3333-333333333333',
        'omar.mahmoud',
        'omar.mahmoud@zu.edu.jo',
        'عمر محمود',
        'Omar Mahmoud',
        TRUE,
        clock_timestamp()
    )
ON CONFLICT (username) DO UPDATE SET
    full_name_ar = EXCLUDED.full_name_ar,
    full_name_en = EXCLUDED.full_name_en,
    email = EXCLUDED.email,
    is_active = EXCLUDED.is_active;
```

---

## 5. نتائج الاختبارات السبعة الإلزامية (Verification & Testing)

| # | الاختبار المطلوب | نتيجة الفحص الفعلي | الحالة |
|---|---|---|:---:|
| 1 | **وجود المستخدمين الثلاثة** | تم الاستعلام في `users`: وجود `samer.khaled` و `layan.ahmad` و `omar.mahmoud` بنجاح وباللغتين. | **ناجح 100%** |
| 2 | **عدم تكرارهم عند إعادة التشغيل** | أُعيد تشغيل النص مرتين متتاليتين، وبقي عدد المستخدمين ثابتاً (6 مستخدمين: 3 سابقين + 3 جدد) مع ناتج `INSERT 0 3` دون تكرار. | **ناجح 100%** |
| 3 | **عدم وجود تكليفات Quality Officer جديدة** | تم فحص `quality_officer_appointments`: التكليفات بقيت مقتصرة حصراً على كلية تكنولوجيا المعلومات، و 0 تكليفات للمستخدمين الجدد. | **ناجح 100%** |
| 4 | **بقاء المركز الصحي دون مسؤول جودة** | عدد السجلات في `quality_officer_appointments` للمركز الصحي = **0**. المركز الصحي لا يزال بدون مسؤول جودة. | **ناجح 100%** |
| 5 | **بقاء حساب `qm.dev` دون تغيير** | فحص حساب `qm.dev`: المعرف، الاسم، الدور `ROLE_QUALITY_MANAGER` سليم تماماً وبدون أي مساس. | **ناجح 100%** |
| 6 | **عزل الاختبارات عن قاعدة البيانات التشغيلية** | تشغيل `dotnet test`: اجتياز كافة الاختبارات الـ 45 بنجاح في 4 ثوانٍ ضد `zu_iso_test_db` حصراً، مع بقاء `zu_iso_db` بـ 0 تدقيقات و 0 حركات. | **ناجح 100%** |
| 7 | **عدم وجود بيانات تشغيلية وهمية** | لم يتم إدخال أي تدقيقات أو حركات أو وثائق وهمية في قاعدة التشغيل؛ فقط الحسابات الاصطناعية الثلاثة بجدول المستخدمين. | **ناجح 100%** |

---

## 6. القيود الممتثل لها والتوقف الصارم (Constraints & Halt)

تم الالتزام الحرفي بكافة القيود المفروضة:
- لم يتم تعيين أي مستخدم كمسؤول جودة للمركز الصحي.
- لم يتم إنشاء حساب مستقل باسم المركز الصحي.
- لم تُعدل واجهة المركز الصحي.
- لم يُعدل حساب `qm.dev` أو أي صلاحيات مؤسسية.
- لم يتم إدخال أي بيانات لموظفين حقيقيين.
- لم يتم تنفيذ أي عملية من عمليات Git (`add`, `commit`, `push`, `reset`, `checkout`).
- **شرط التوقف الصارم:** توقفت بالكامل فور تسليم هذا التقرير، ولم أبدأ في اختبار تعيين مسؤول المركز الصحي أو بناء واجهته، بانتظار مراجعتكم واعتمادكم الكريم.

