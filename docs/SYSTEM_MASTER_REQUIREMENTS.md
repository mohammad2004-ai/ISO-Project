# وثيقة المتطلبات الشاملة للنظام (Master System Requirements Specification — ZU-ISO-System)

> **النظام:** منظومة إدارة التدقيق الداخلي وضمان الجودة — جامعة الزرقاء (`ZU-ISO-System`)  
> **المعايير المرجعية:** `ISO 9001:2015` و`ISO 21001:2025` وكتاب تعليمات التدقيق الداخلي المعتمد (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` v2.0)  
> **البنية التقنية:** `.NET 10 Web API` + `Native JSON Storage` + `React 19 / TypeScript / Tailwind` + `Python FastAPI / LangGraph / Local Ollama (qwen3:4b-instruct)`  

---

## 1. الرؤية والنطاق والهيكل التنظيمي (Scope & Organizational Hierarchy)

1. **الوحدات التنظيمية (25 وحدة):**
   - وحدتان قياديتان/إشرافيتان: `PRESIDENCY` (رئاسة الجامعة) و`DEAN_QUALITY` (عمادة التطوير الأكاديمي وضمان الجودة).
   - **23 جهة تشغيلية مستقلة:**
     - **المركز الصحي (1):** `HEALTH_CENTER`.
     - **الكليات الأكاديمية (16 كلية):** `FAC_SHARIA`, `FAC_ARTS`, `FAC_ECON_ADMIN`, `FAC_EDU`, `FAC_LAW`, `FAC_ARTS_DESIGN`, `FAC_MEDIA`, `FAC_DENTISTRY`, `FAC_PHARMACY`, `FAC_NURSING`, `FAC_ALLIED_MEDICAL`, `FAC_SCIENCE`, `FAC_IT`, `FAC_TECH_ENG`, `FAC_GRADUATE_STUDIES`, `FAC_TECHNICAL_COLLEGE`.
     - **الدوائر والمراكز الإدارية والخدمية (6):** `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`.
2. **فصل مساحات العمل:** لكل جهة من الـ 23 مساحة عمل مخصصة (`V2EntityWorkspace` / مجلد `frontend/src/entities/`) تعرض أسئلتها وأدلتها وتدقيقاتها بشكل معزول، مع منع استنساخ شاشة المركز الصحي للجهات الأخرى.
3. **كتالوج المتطلبات:** التمييز الصارم بين بنود المعيار القياسية (`IsoStandard`, `IsoClause`, `IsoRequirement`) وبين كتالوج التدقيق المؤسسي الخاص بكل جهة (`InstitutionalChecklist`, `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` v2.0)، مع حفظ بصمة المصدر `SHA-256` وبيانات الاعتماد.

---

## 2. الأدوار والصلاحيات ومصفوفة الحوكمة (RBAC & Governance)

1. **الأدوار المعتمدة:**
   - `ROLE_QUALITY_MANAGER` (مدير الجودة): السلطة التنفيذية والحوكمية الحصرية لإدارة الدورات، جدولة التدقيقات، نقل الحالات، تكليف/استبدال/عزل ضباط الجودة وممثلي الوحدات، مراجعة وقبول التسليمات، ترحيل الأدلة، واعتماد التقرير النهائي وإغلاق التدقيق.
   - `ROLE_UNIT_REPRESENTATIVE` / `ROLE_HEALTH_CENTER_REP` (ممثل الجهة): محصور بواجهة تسليمات جهته فقط (`UnitSubmissionsWorkspace` / `HealthCenterSubmissionsWorkspace`)؛ يُحظر عليه (`403 Forbidden`) الوصول إلى لوحة مدير الجودة أو بيانات أي جهة أخرى.
   - `ROLE_LEAD_AUDITOR` و`ROLE_QUALITY_OFFICER`: واجهة مقيدة/غير تشغيلية في مسارات الحوكمة الحصرية لمدير الجودة.
2. **قواعد الأمان الصارمة (Fail-Closed):**
   - أي طلب بدون توكن JWT صالح يُرفض فوراً بـ `401 Unauthorized`.
   - التحقق من حالة المستخدم وتكليفه الفعّال في قاعدة البيانات في كل طلب (`IsUserActiveAsync` و`RevokedAtUtc == null`) بحيث يُرفض التوكن القديم (`Stale JWT`) فوراً بـ `403 Forbidden` أو `401 Unauthorized` عند سحب الصلاحية أو إيقاف الحساب.
   - رفض تسجيل الدخول التطويري (`POST /api/v1/auth/dev-login`) ورفض بذر البيانات الاختبارية (`DevelopmentBaselineFixtureSeeder`, `SyntheticV2TestUsers`) نهائياً في بيئة `Production`.

---

## 3. دورة حياة التدقيق وآلة الحالات (Audit Lifecycle & State Machine)

1. **الحالات المعتمدة ومسار الانتقال:**
   - `Draft` -> `Ready` -> `EvidenceCollection` -> `Assessment` -> `QualityReview` -> `Closed`.
   - تُنشأ عملية التدقيق في حالة `Ready` عند تعيين المدقق الرئيسي، أو `Draft` عند عدم تعيينه.
   - **الإنشاء التلقائي لطلب التسليم:** فور انتقال تدقيق أي جهة تشغيلية إلى `EvidenceCollection` دون وجود طلب تسليم سابق، يُنشأ تلقائياً سجل `UnitSubmissionRequest` بحالة `Requested` وسجل حدث `RequestCreated` ضمن نفس المعاملة ليصل الطلب فوراً لممثل الجهة.
   - **تجميد النطاق:** عند الانتقال إلى `QualityReview` يتم إنشاء/ضمان لقطة نطاق مجمدة (`ScopeSnapshot`).
   - **ثبات الإغلاق (`Closed`):** بمجرد وصول التدقيق إلى `Closed`، تُمنع جميع الانتقالات والتعديلات وإضافة طلبات تسليم جديدة أو تعديل التقارير المعتمدة.
2. **عدم التكرار (`Idempotency`):** دعم رأس `Idempotency-Key` في انتقالات الحالة وإنشاء طلبات التسليم لمنع التكرار عند إعادة الإرسال.
3. **تحديد النطاق والملاحظات و`CAP`:**
   - تصنيف بنود النطاق (`AuditScopeModal`) مع دعم الإعفاء المبرر (`AuthorizeScopeExemption`) والتصديق (`RatifyAuditScope`).
   - تسجيل الملاحظات وحالات عدم المطابقة (`AuditFindingsCapModal`) وسجل أحداث الإجراءات التصحيحية غير القابل للتعديل (`CapController`: إضافة حدث، إعادة بناء الإسقاط، قراءة الإسقاط والأحداث).

---

## 4. بوابة تسليمات الجهات وإدارة المرفقات (Submissions & Evidence Lifecycle)

1. **حالات طلب التسليم السبعة:**
   `Requested` -> `DraftInProgress` -> `Submitted` -> `UnderReview` -> (`ReturnedForCorrection` أو `AcceptedForAuditReview`) -> ثم ترحيل المرفقات المفحوصة إلى `PromotedToEvidence`.
2. **التزامن الفوري:**
   - تحديث صامت تلقائي كل `5000ms` وعند عودة التركيز للنافذة (`window focus`) في كل من بوابة ممثل الجهة (`UnitSubmissionsWorkspace`) وشاشة التسليمات الواردة لمدير الجودة (`QmIncomingSubmissionsView`)، وكل `8000ms` في لوحة مدير الجودة (`App.tsx`).
3. **إدارة الملفات والفحص الأمني:**
   - التحقق قبل الحفظ على القرص من الامتداد، نوع `MIME`، البصمة السحرية (`Magic Bytes`)، الحد الأقصى للحجم، ومنع الملفات الفارغة (`0 bytes`) أو التنفيذية المموّهة.
   - حساب بصمة `SHA-256` لكل ملف وحفظ المرفق بحالة فحص أولية `PendingScan`.
   - حظر ترحيل أي مرفق إلى سجل الأدلة الرسمية إلا إذا كان الطلب بحالة `AcceptedForAuditReview` وحالة فحص الملف `Passed` من ماسح معتمد (`RecordAuthoritativeAttachmentScanAsync`).
   - تمكين مدير الجودة وممثل الجهة المعتمدة من تنزيل المرفقات عبر جميع الكليات والجهات الـ 23 (`AuthorizeUnitSubmissionAsync`) مع منع أي جهة من تنزيل مرفقات جهة أخرى.

---

## 5. قوائم التحقق والتقارير الرسمية (Checklists & 10-Section Official Report)

1. **قائمة التحقق التفاعلية (`AuditChecklistModal`):**
   - تقييم كل سؤال وفق قائمة الجهة (`QuestionCard`) مع ربط فتحات الأدلة المطلوبة (`ChecklistEvidenceSlotCard`)، تسجيل الملاحظات، وربط أو إنشاء نتائج تدقيق مباشرة.
2. **التقرير الرسمي المكون من 10 أقسام (`AuditReportModal`):**
   - القسم 1: المعلومات العامة وبيانات الاعتماد والتفويض.
   - الأقسام 2–9: الملخص، النطاق، النتائج، التوصيات المستقلة (`Add/Delete Recommendation`)، التحليل، وخطة التحسين.
   - القسم 10: الاعتمادات النهائية وبصمة المحتوى الكنسي (`ContentSha256`).
   - دعم المعاينة (`Preview`)، الاعتماد النهائي (`Finalize` — غير قابل للتعديل بعده)، والتصدير بصيغتي `PDF` و`DOCX`.

---

## 6. خدمة الذكاء الاصطناعي المحلية المعزولة (Air-Gapped AI Multi-Agent Service)

1. **العزل السيادي:** تعمل خدمة Python FastAPI محلياً حصراً على `127.0.0.1:8001` وتتصل بنموذج `qwen3:4b-instruct` عبر `Ollama` على `127.0.0.1:11434` (`ZU_ENABLE_CLOUD_API=false`)، محمية برمز `X-ZU-AI-Service-Token`.
2. **الوكلاء المتعددون (`LangGraph Orchestrator`):**
   - `ApplicabilityAgent` (تحديد انطباق البنود).
   - `EvidenceAgent` (استرجاع وتقييم تغطية الأدلة الفعلية).
   - `ComplianceAgent` (صياغة التقييم الاستشاري).
   - `CriticAgent` (مراجعة الاتساق ومنع الهلوسة أو الاستشهاد بملفات ممسوحة ضوئياً `OCR-only` أو بيانات وصفية فقط كأدلة موثقة).
3. **السلطة البشرية الحصرية (`advisory_only`):** الذكاء الاصطناعي لا يُغيّر حالة تدقيق ولا يغلق ملاحظة؛ يتطلب كل مقترح (`ai-drafts`) قراراً بشرياً صريحاً من مدير الجودة (`Accept`, `EditAndAccept`, `Reject`) مع تسجيل السبب في `AiReviewPanelModal`.

---

## 7. متطلبات الواجهة الأمامية بالتفصيل الدقيق (كل شاشة وكل زر وتحكم)

### 7.1 شاشة تسجيل الدخول (`LoginPage`)
- حقل **الرقم الوظيفي** (`#employeeNumber`)، حقل **كلمة المرور** (`password`)، زر **تسجيل الدخول** (`submit`)، وزر **تبديل اللغة** (عربي `RTL` / إنجليزي `LTR`)؛ تظهر رسائل خطأ واضحة وآمنة عند فشل المصادقة.

### 7.2 الشريط العلوي والتنقل الرئيسي (`App.tsx`)
- **مدير الجودة يرى التبويبات السبعة:**
  1. `nav-dashboard-tab` (لوحة القيادة ومركز القيادة المؤسسي).
  2. `nav-directory-tab` (الهيكل التنظيمي ومساحات عمل الجهات الـ 23 — التبديل بين عرض الشجرة/الجدول وعرض مساحات العمل).
  3. `nav-audits-tab` (عمليات التدقيق وإدارتها).
  4. `nav-submissions-tab` (التسليمات الواردة والأدلة العابرة للجهات).
  5. `nav-policies-tab` (السياسات والإجراءات وكتالوج المعايير).
  6. `nav-governance-tab` (صفحة «التكليفات والحوكمة» الموحدة).
  7. `nav-system-config-tab` (إعدادات النظام واستيراد الكتالوج).
- **أزرار الهيدر:** زر تبديل اللغة (`AR`/`EN` يبدّل `dir="rtl"` / `dir="ltr"`)، زر تحديث البيانات، مؤشر حالة الخادم وقاعدة البيانات، وزر **تسجيل الخروج**.

### 7.3 لوحة القيادة ومركز القيادة (`QmCommandCenter`)
- بطاقات KPI للملخص التنفيذي والتسليمات؛ النقر على أي حالة ينقل إلى قائمة التدقيقات مصفّاةً بتلك الحالة.
- حقل **البحث العالمي** عبر الوحدات والنتائج والتقارير، أزرار **تصفية الفئات** (الكل، الكليات الـ 16، المركز الصحي، الدوائر الإدارية)، وبطاقات الدخول السريع إلى مساحة عمل أي جهة (`V2EntityWorkspace`).

### 7.4 شاشة التدقيقات ونوافذها المنبثقة
- **قائمة التدقيقات (`QualityManagerAuditList`):** مرشّحات الخادم حسب (الوحدة، الحالة، المعيار) + زر **إعادة ضبط المرشحات** + زر **جدولة تدقيق جديد** (`ScheduleAuditModal`: اختيار الدورة، الجهة، المعيار، المدقق، تواريخ البدء والانتهاء، وزر الحفظ).
- **تفاصيل التدقيق (`QualityManagerAuditDetails` & `QualityManagerAuditTimeline`):**
  - زر **بدء جمع الأدلة** (`StartEvidenceCollectionModal`).
  - زر **ترقية / نقل الحالة** (`PromoteAuditModal` / `AuditTransitionModal`: الخطوة 1 إدخال السبب، الخطوة 2 تأكيد الانتقال بمفتاح `Idempotency`).
  - زر **إدارة النطاق** (`AuditScopeModal`: تصنيف البنود، زر إعفاء، زر تصديق النطاق).
  - زر **قائمة التحقق** (`AuditChecklistModal`: تقييم كل سؤال، رفع/ربط دليل، تسجيل ملاحظة).
  - زر **الأدلة** (`EvidenceWorkspaceModal`: رفع نسخة جديدة `UploadEvidenceModal`، إنشاء وثيقة `CreateEvidenceDocumentModal`، تقييم الكفاية `EvaluateSufficiencyModal`، تنزيل نسخة، استبدال/سحب نسخة).
  - زر **الملاحظات وCAP** (`AuditFindingsCapModal`: تسجيل ملاحظة جديدة، عرض/إضافة أحداث CAP).
  - زر **التحليل الذكي الاستشاري** (`AiReviewPanelModal`: زر تشغيل التحليل، عرض الجولات، أزرار `قبول` / `تعديل وقبول` / `رفض مع سبب` لكل مقترح).
  - زر **التقرير الرسمي** (`AuditReportModal`: معاينة، إضافة/حذف توصيات، زر **اعتماد نهائي**، وأزرار تنزيل **PDF** و**DOCX**).

### 7.5 شاشة التسليمات الواردة لمدير الجودة (`QmIncomingSubmissionsView`)
- **5 بطاقات تصفية:** الكل، واردة للمراجعة (`INCOMING`)، قيد المراجعة (`UnderReview`)، معادة للتصحيح (`ReturnedForCorrection`)، معتمدة (`AcceptedForAuditReview`).
- زر **تحديث**، وزر **إنشاء طلب تسليم جديد** (`qm-open-create-submission-btn` -> `CreateSubmissionRequestModal`: اختيار التدقيق المؤهل، العنوان، الوصف، الحقول المطلوبة، تاريخ الاستحقاق).
- زر **مراجعة / عرض** لكل صف (`SubmissionReviewModal`): أزرار **بدء المراجعة**، **إعادة للتصحيح** (مع إلزامية السبب)، **اعتماد لمراجعة التدقيق**، **تنزيل المرفق**، و**ترحيل للأدلة الرسمية** (مُعطّل ما لم يكن فحص الملف `Passed` والطلب `AcceptedForAuditReview`).

### 7.6 بوابة تسليمات ممثل الجهة (`UnitSubmissionsWorkspace` / `HealthCenterSubmissionsWorkspace`)
- **4 بطاقات ملخص:** إجمالي الطلبات، تتطلب إجراء/تصحيح، بانتظار مراجعة الجودة، معتمدة للتدقيق.
- زر **دليل المتطلبات والأدلة** (`HealthCenterRequirementsGuide`: بحث وتصفية حسب النطاق وطيّ/فتح المجالات).
- زر **تحديث القائمة** (`unit-submissions-refresh-btn`) وزر إعادة المحاولة عند الخطأ.
- زر فتح حزمة التسليم (`SubmissionPackageModal`): حقول الملخص التنفيذي والأنشطة المنفذة، أداة **رفع ملف مرفق** مع رسالة توجيه واضحة لإرسال الحزمة، زر **حذف مرفق** من المسودة، زر **حفظ كمسودة**، وزر **إرسال الحزمة لمدير الجودة** (مع منع النقر المزدوج والتحقق من عدم إرسال حزمة فارغة).

### 7.7 صفحة التكليفات والحوكمة الموحدة (`nav-governance-tab`)
- تجمع في صفحة واحدة قسم **ممثل المركز الصحي** (`HealthCenterRepSection`)، وقسم **ممثلي الوحدات الـ 23** (`UnitRepresentativesSection`)، وقسم **ضباط الجودة** (`QualityOfficerSection`).
- أزرار لكل وحدة: **تكليف** (`qo-appoint-btn-*` / `hc-rep-assign-btn`)، **استبدال**، **إنهاء التكليف/العزل** (نافذة من خطوتين `RemoveOfficerModal` تتحقق من سبب بطول 5 أحرف فأكثر)، وزر **عرض السجل التاريخي** (`qo-history-modal` / `hc-rep-history-panel`).

### 7.8 السياسات والمعايير وإعدادات النظام
- `PolicyManagerView`: تصفية حسب الوحدة، إنشاء سياسة جديدة، تعديل، رفع ملف نسخة، تنزيل، ربط بمتطلبات/تدقيقات، وزر أرشفة غير تدميرية.
- `StandardsCatalogView`: عرض المعايير والبنود وزر التصديق (`Ratify`).
- `SystemConfigurationView`: أزرار `Dry-Run` و`Execute` لاستيراد كتالوج `V2` ومعالجة الترحيل الخلفي (`Backfill`).

---

## 8. جرد نقاط النهاية الخلفية الكامل (Complete Backend API Inventory)

| وحدة التحكم (Controller) | المسار الأساسي (`/api/v1/...`) | نقاط النهاية المعتمدة |
| :--- | :--- | :--- |
| `AuthController` | `auth` | `POST login`, `POST dev-login` (Dev فقط), `GET me` |
| `HealthController` | `health` | `GET live`, `GET` / `GET ready`, `GET details` |
| `OrganizationController` | `organization` | `GET units`, `GET units/{id}`, `GET units/{id}/sub-units` |
| `AuditCyclesController` | `audit-cycles` | `GET` |
| `StandardsController` | `standards` | `GET`, `GET {id}`, `GET {id}/catalog`, `POST {id}/ratify` |
| `AuditsController` | `audits` | `GET`, `GET {id}`, `POST`, `POST {id}/transitions`, `PATCH {id}/lead-auditor`, `GET {id}/transitions`, `GET {id}/scope`, `PUT {id}/scope/classifications`, `POST {id}/scope/exemption`, `POST {id}/scope/ratify`, `GET {id}/findings`, `POST {id}/findings` |
| `InstitutionalChecklistController` | `checklist` & `audits/{auditId}/checklist` | `GET catalog`, `GET health-center-guide`, `GET entity-profiles`, `GET entities/{unitCode}/guide`, `POST v2-import/dry-run`, `POST v2-import/execute`, `POST backfill/dry-run`, `POST backfill/execute`, `GET checklist`, `PUT questions/{qId}/assessment`, `PUT evidence-items/{itemId}/observation`, `POST evidence-items/{itemId}/link-evidence`, `DELETE evidence-links/{linkId}`, `POST questions/{qId}/findings`, `POST questions/{qId}/link-finding`, `PUT authorization`, `GET authorization/history`, `GET/POST/DELETE report/recommendations` |
| `SubmissionsController` | `submissions` | `GET eligible-audits`, `GET summary`, `GET`, `GET {requestId}`, `POST`, `PUT {requestId}/draft`, `POST {requestId}/attachments`, `DELETE {requestId}/attachments/{attId}`, `POST {requestId}/submit`, `POST {requestId}/start-review`, `POST {requestId}/return`, `POST {requestId}/accept`, `POST attachments/{attId}/security-scan`, `POST {requestId}/attachments/{attId}/promote-evidence`, `GET {requestId}/attachments/{attId}/download` |
| `EvidenceController` | `evidence` | `POST/GET documents`, `GET documents/{id}`, `POST upload`, `GET audits/{auditId}`, `GET audits/{auditId}/versions`, `GET documents/{docId}/versions`, `GET versions/{verId}/download`, `POST mappings`, `PUT mappings/{mapId}/evaluation`, `POST versions/supersede`, `POST versions/revoke`, `POST versions/{verId}/security-scan` |
| `CapController` | `cap` | `POST events`, `POST findings/{findingId}/rebuild-projection`, `GET findings/{findingId}/projection`, `GET findings/{findingId}/events` |
| `AuditReportsController` | `audits/{auditId}/report` | `GET`, `GET/POST preview`, `POST finalize`, `GET export` |
| `AiAdvisoryController` | `audits/{auditId}` | `GET ai-status`, `GET ai-runs`, `GET ai-runs/{runId}`, `GET ai-drafts`, `GET ai-drafts/{draftId}/decisions`, `POST ai-analyze`, `POST ai-drafts/{draftId}/decision` |
| `PoliciesController` | `policies` | `GET`, `GET {id}`, `GET {id}/versions`, `POST`, `PUT {id}`, `POST {id}/versions`, `POST {id}/upload`, `GET {id}/versions/{verId}/download`, `POST {id}/links/requirements`, `POST {id}/links/audits`, `POST {id}/archive`, `DELETE {id}` |
| `QualityOfficersController` | `quality-officers` | `GET`, `GET history/{unitId}`, `GET candidates`, `POST appoint`, `POST remove` |
| `HealthCenterRepController` | `health-center-rep` | `GET`, `GET candidates`, `GET history`, `POST assign`, `POST revoke`, `POST replace` |
| `UnitRepresentativesController` | `unit-representatives` | `GET`, `GET history`, `POST assign`, `POST replace`, `POST revoke` |
| `DashboardController` | `dashboard` | `GET metrics`, `GET v2/overview`, `GET v2/search`, `GET v2/findings`, `GET v2/evidence`, `GET v2/reports` |

---

## 9. التخزين، الأداء، والتشغيل الإنتاجي (Storage, Performance & Production Readiness)

1. **محرك التخزين (`Native JSON Storage`):** يعمل عبر `FileSystemJsonStore` مع سجل معاملات `WAL` (`journal/` و`transactions/`) واستعادة تلقائية عند الإقلاع، دون أي اعتماد وقت تشغيل على PostgreSQL.
2. **التهيئة الإنتاجية الصريحة:** عبر `--init-production-db` ([ProductionInstitutionalBootstrapper.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Security/ProductionInstitutionalBootstrapper.cs)) وسكربت [init-production-db.ps1](file:///C:/Users/moham/Desktop/ISO%20Frontend/scripts/init-production-db.ps1) لبذر الـ 25 وحدة و31 موظفاً وكتالوج `V2` في `production-json-storage`.
3. **تشغيل المنظومة الموحّد:** عبر [start-enterprise.ps1](file:///C:/Users/moham/Desktop/ISO%20Frontend/scripts/start-enterprise.ps1) (وضع `Production` افتراضياً) وإيقافها عبر `stop-enterprise.ps1`.
4. **معايير الأداء والاستقرار:** استجابة نقاط النهاية الأساسية دون `1000ms` (المُقاس حياً: `8ms` – `168.4ms`)، واستقرار الواجهة دون أخطاء `console.error` أو `5xx`.
