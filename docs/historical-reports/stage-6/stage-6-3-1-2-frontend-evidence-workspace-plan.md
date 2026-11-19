# ZU-ISO-System — خطة المعمارية والتنفيذ للمرحلة 6.3.1.2
# Stage 6.3.1.2 — Frontend Evidence Workspace Architecture & Implementation Plan

**المشروع:** نظام إدارة الجودة المؤسسي — جامعة الزرقاء (`ZU-ISO-System`)  
**المرحلة:** Stage 6.3.1.2 — Frontend Evidence Workspace  
**نوع الوثيقة:** READ-ONLY ARCHITECTURE REVIEW & IMPLEMENTATION PLAN  
**الحالة:** بانتظار المراجعة والاعتماد الصريح (Awaiting User Review & Approval)  
**المرحلة السابقة:** Stage 6.3.1.1 — Backend Evidence Storage & Service Layer (معتمدة ومغلقة)  
**تاريخ الإعداد:** 31 أكتوبر 2026  

---

## 1. الأهداف ونطاق العمل (Scope & Objectives)

تهدف هذه المرحلة إلى بناء واجهة وتجربة المستخدم التفاعلية لمنظومة **إدارة وتتبع الأدلة التدقيقية (Frontend Evidence Workspace)**، من خلال استهلاك واجهات برمجة التطبيقات (APIs) المكتملة والمحققة في Stage 6.3.1.1، مع الالتزام الصارم بحدود الصلاحيات المؤسسية للأدوار الثلاثة:

1. **مدير الجودة (`ROLE_QUALITY_MANAGER`):** رؤية ومراقبة مؤسسية شاملة لكافة الأدلة والوثائق عبر جميع الوحدات التنظيمية، مع **الحظر التام لتعديل التقييمات الفنية** لكفاية الأدلة التي يقررها المدقق الرئيس.
2. **المدقق الرئيس (`ROLE_LEAD_AUDITOR`):** الوصول الحصري للأدلة الخاصة بعمليات التدقيق المكلف بها رسمياً، والامتلاك **الحصري لسلطة التقييم الفني لكفاية الأدلة** (`Sufficient`, `PartiallySufficient`, `Insufficient`).
3. **ضابط الجودة (`ROLE_QUALITY_OFFICER`):** إدارة ورفع الأدلة **فقط داخل وحدته التنظيمية النشطة**، وفقط عندما تكون عملية التدقيق في مرحلة **`EvidenceCollection`**.

> [!IMPORTANT]
> **قفل الحوكمة التام للمسارات والانتقالات:**
> - الانتقال **T-02 (`Ready -> EvidenceCollection`)** يظل **معطلاً ومقفولاً تماماً** في هذه المرحلة، ولن يتم تفعيله أو تقديم عناصر تحكم لتشغيله في الواجهة.
> - الانتقالات من **T-03 حتى T-10** تظل معطلة.
> - عدم تعديل أو إعادة تصميم أي كود في الـ Backend أو قاعدة البيانات.
> - عدم استخدام بيانات تشغيلية وهمية أو مصطنعة.
> - الالتزام الصارم بـ 0 أوامر Git وبقاء قاعدة البيانات التشغيلية `zu_iso_db` معزولة 100%.

---

## 2. مصفوفة الصلاحيات وحدود الأدوار (Authorization & Governance Matrix)

| الوظيفة / الإجراء | مدير الجودة (`ROLE_QUALITY_MANAGER`) | المدقق الرئيس (`ROLE_LEAD_AUDITOR`) | ضابط الجودة (`ROLE_QUALITY_OFFICER`) | سلوك واجهة المستخدم (UI Behavior) |
| :--- | :---: | :---: | :---: | :--- |
| **استعراض وثائق الأدلة (`GET /documents`)** | متاح (شامل لكافة الوحدات) | متاح (مقيد بالتدقيقات المكلف بها) | متاح (مقيد بوحدته التنظيمية فقط) | تصفية تلقائية وقوائم منسدلة حسب الصلاحية المؤسسية |
| **استعراض ملخص أدلة التدقيق (`GET /audits/{id}`)** | متاح (لكل التدقيقات) | متاح (فقط للتدقيقات المكلف بها) | متاح (فقط لتدقيقات وحدته) | بطاقة الملخص الإحصائي، الحجم الإجمالي، شريط الموازنة (250 MB) |
| **تنزيل ملفات الأدلة (`GET /versions/{id}/download`)** | متاح | متاح (للتدقيقات المكلف بها) | متاح (لوحدته) | زر تحميل مباشر يدفق الملف كـ Blob مع إخفاء المسار الفيزيائي |
| **إنشاء حاوية وثيقة دليل (`POST /documents`)** | متاح | غير مصرح (HTTP 403) | متاح (لوحدته فقط) | نموذج منبثق لتسجيل رمز الوثيقة، العنوان، والتصنيف |
| **رفع نسخة ملف جديدة (`POST /upload`)** | متاح إشرافياً | غير مصرح (HTTP 403) | متاح **بشرط** `EvidenceCollection` | إذا كانت حالة التدقيق `Ready` أو `Draft`، يُعطل الزر مع إشعار توضيحي |
| **تقييم كفاية الدليل (`PUT /mappings/{id}/evaluation`)** | **محظور حوكمياً** (HTTP 403) | **متاح حصرياً** (للمكلف بالتدقيق) | **محظور حوكمياً** (HTTP 403) | يظهر زر "تقييم الكفاية" **فقط للمدقق الرئيس**، ويُستبدل ببادج إشرافي لمدير الجودة |

---

## 3. التوثيق الإلزامي للقيود الأمنية (Security Limitation Documentation)

> [!WARNING]
> **إشعار أمني إلزامي موثق في الواجهة والمعمارية:**
> **غياب الفحص المدمج للبرمجيات الخبيثة (Known Absence of Integrated Malware Scanning):**
> تخضع كافة الملفات المرفوعة في النظام لـ:
> 1. فحص البصمة التشفيرية `SHA-256`.
> 2. فحص البايتات السحرية (`Magic Bytes`) ومطابقة نوع المحتوى الحقيقي.
> 3. التحقق الهيكلي العميق لحزم OpenXML ومنع الماكرو والسكريبتات والملفات التنفيذية المضمنة والتصدي لهجمات القنابل المضغوطة (`Zip Bombs`).
> 4. فحص أوامر التشغيل التنفيذية في ملفات PDF (`/Launch`).
> 
> **ومع ذلك، فإن هذا التحقق الهيكلي لا يمثل حماية كاملة ضد البرمجيات الخبيثة (Malware Protection)، حيث لا يتضمن النظام حالياً محرك فحص فيروسات سحابي أو محلي متكامل (Antivirus Engine). ويقع عبء حماية بيئة التشغيل على برمجيات الحماية الخاصة بالشبكة وأجهزة المستخدمين المؤسسية.**
> سيتم عرض هذا الإشعار بشفافية كشريط تنبيهي أمني في ساحة الأدلة للتعريف بهذه الحدود الفنية.

---

## 4. المعمارية الفنية ومكونات واجهة المستخدم (Component Architecture)

```mermaid
flowchart TD
    App[App.tsx / QualityManagerAuditList.tsx] -->|فتح ساحة الأدلة| Workspace[EvidenceWorkspaceModal.tsx]
    
    subgraph Evidence Workspace Structure
        Header[Audit Context Header & Governance Badge]
        SecurityBanner[Security Banner: Structural Check vs Malware Notice]
        SummaryCards[Summary KPI Cards: File Count, Cumulative Size Budget, Sufficiency Progress]
        
        Tabs{Workspace Sections}
        Tabs -->|سجل الوثائق| DocRegistry[Document Registry & Version History]
        Tabs -->|مصفوفة المتطلبات| ReqMatrix[Requirement Mapping & Sufficiency Matrix]
        
        DocRegistry -->|رفع نسخة جديدة| UploadModal[UploadEvidenceModal.tsx]
        DocRegistry -->|إنشاء وثيقة| CreateDocModal[CreateEvidenceDocumentModal.tsx]
        DocRegistry -->|تنزيل الملف| DownloadStream[API Blob Streamer]
        
        ReqMatrix -->|تقييم الكفاية - مدقق رئيس فقط| EvalModal[EvaluateSufficiencyModal.tsx]
    end
```

### 4.1 تفصيل الملفات والمكونات المقترحة:

1. **[`frontend/src/types/api.ts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/types/api.ts):**
   - إضافة واجهات DTOs المطابقة للـ Backend:
     - `EvidenceDocumentDto`
     - `EvidenceVersionDto`
     - `EvidenceRequirementMappingDto`
     - `AuditEvidenceSummaryDto`
     - `CreateEvidenceDocumentRequest`
     - `UploadEvidenceVersionRequest`
     - `EvaluateEvidenceSufficiencyRequest`
     - `EvidenceSufficiencyStatus = 'NotEvaluated' | 'Sufficient' | 'PartiallySufficient' | 'Insufficient'`

2. **[`frontend/src/services/api.ts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts):**
   - دوال استهلاك الـ Endpoints عبر `authFetch`:
     - `fetchAuditEvidenceSummary(auditId: string): Promise<AuditEvidenceSummaryDto>`
     - `fetchEvidenceDocuments(unitId?: string): Promise<EvidenceDocumentDto[]>`
     - `fetchEvidenceDocumentById(id: string): Promise<EvidenceDocumentDto>`
     - `createEvidenceDocument(request: CreateEvidenceDocumentRequest): Promise<EvidenceDocumentDto>`
     - `uploadEvidenceVersion(formData: FormData): Promise<EvidenceVersionDto>`
     - `downloadEvidenceVersion(versionId: string, filename: string): Promise<void>` (استقبال Blob وإنشاء رابط تنزيل فوري وإتلافه)
     - `evaluateEvidenceSufficiency(mappingId: string, request: EvaluateEvidenceSufficiencyRequest): Promise<EvidenceRequirementMappingDto>`

3. **[`frontend/src/components/evidence/EvidenceWorkspaceModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvidenceWorkspaceModal.tsx) (جديد):**
   - المكون الرئيس لساحة الأدلة:
     - شريط علوي يوضح: كود التدقيق، الوحدة التنظيمية، المعيار، الحالة الحالية، وهوية المستخدم ودوره.
     - تنبيه شفاف بالقيود الأمنية (عدم وجود Antivirus مدمج والاعتماد على الفحص الهيكلي).
     - بطاقات إحصائية: إجمالي الملفات، الحجم التراكمي المستهلك مع مؤشر بياني للحد الأقصى (250 MB)، ونسب استيفاء الكفاية.
     - قفل الرفع المؤسسي: إذا كان التدقيق في `Draft` أو `Ready`، يُعرض تنبيه بأن رفع الأدلة يبدأ فقط عند مرحلة `EvidenceCollection`.
     - جدول سجل الوثائق مع استعراض الإصدارات والمرفوعات وتنزيل الملفات.
     - جدول مصفوفة المتطلبات وحالة الكفاية مع أزرار التقييم للمدقق الرئيس.

4. **[`frontend/src/components/evidence/UploadEvidenceModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/UploadEvidenceModal.tsx) (جديد):**
   - نافذة رفع الأدلة المخصصة لضباط الجودة أثناء `EvidenceCollection`:
     - اختيار وثيقة الدليل أو إنشاؤها.
     - حقل مبرر التعديل / الرفع (`revisionReason`) بحد أدنى 3 أحرف.
     - التحقق المسبق في المتصفح: الامتداد المسموح (`.pdf`, `.docx`, `.xlsx`, `.png`, `.jpg`, `.jpeg`)، حجم الملف <= 15 MB، منع الامتدادات المزدوجة.
     - مؤشر تقدم الرفع ومعالجة أكواد أخطاء الـ Backend بدقة.

5. **[`frontend/src/components/evidence/EvaluateSufficiencyModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvaluateSufficiencyModal.tsx) (جديد):**
   - نافذة التقييم الفني الحصرية للمدقق الرئيس:
     - خيارات الحالة: `Sufficient` (مستوفٍ)، `PartiallySufficient` (مستوفٍ جزئياً)، `Insufficient` (غير مستوفٍ).
     - حقل ملاحظات المدقق وتبرير الحكم المهني.

6. **[`frontend/src/components/evidence/CreateEvidenceDocumentModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/CreateEvidenceDocumentModal.tsx) (جديد):**
   - نافذة تعريف وثيقة جديدة (رمز الوثيقة، العنوان، التصنيف).

7. **[`frontend/src/components/audits/QualityManagerAuditList.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditList.tsx):**
   - إضافة زر "ساحة الأدلة" (`الأدلة التدقيقية`) في عمود الإجراءات لكل عملية تدقيق لفتح `EvidenceWorkspaceModal`.

8. **[`frontend/src/App.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx):**
   - ربط حالة التدقيق النشط المعروض في ساحة الأدلة (`activeAuditForEvidence`).

---

## 5. المعايير الهندسية والطباعة وثنائية الاتجاه (Arabic RTL & English LTR)

اتباع دليل المهارة المعتمد `arabic-rtl-engineering`:
1. **الخصائص المنطقية حصراً (CSS Logical Properties):**
   - استخدام `margin-inline-start`, `padding-inline`, `border-inline-start`, `text-align: start / end`.
   - منع استخدام `left` أو `right` الفيزيائية.
2. **الخطوط والطباعة:**
   - خطوط Cairo / Tajawal / sans-serif مع ارتفاع سطر `line-height: 1.6 - 1.8` لتفادي قص الحركات والتشكيل.
3. **عزل النصوص والبيانات التقنية:**
   - استخدام `<bdi>` و `dir="ltr"` لبصمات التجزئة التشفيرية (`SHA-256`)، وأحجام الملفات (`MB/KB`)، والمعرفات (`UUID`)، وأسماء الملفات باللغة الإنجليزية لضمان عدم ارتداد علامات الترقيم أو اختلال الترتيب البصري.
4. **اتجاه الأيقونات:**
   - عكس أسهم التنقل في RTL (`scale-x-[-1]`)، مع بقاء أيقونات الملفات والتحميل والتنزيل والدرع في اتجاهها الطبيعي.

---

## 6. خطة الاختبار والتحقق (Frontend Verification & Testing Plan)

إنشاء ملف اختبار متكامل: [`frontend/src/components/evidence/EvidenceWorkspaceModal.test.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/evidence/EvidenceWorkspaceModal.test.tsx) للتحقق عبر Vitest:

1. **اختبار حدود دور مدير الجودة (`ROLE_QUALITY_MANAGER`):**
   - التأكد من قدرته على عرض الأدلة والوثائق والإحصائيات.
   - التأكد من **إخفاء/تعطيل** أزرار تقييم الكفاية، وظهور رسالة توضح حصر التقييم بالمدقق الرئيس.
2. **اختبار حدود دور المدقق الرئيس (`ROLE_LEAD_AUDITOR`):**
   - التأكد من ظهور عناصر تقييم الكفاية عند تسجيل الدخول كمدقق رئيس معين على التدقيق.
   - التأكد من صحة إرسال طلب `PUT /api/v1/evidence/mappings/{id}/evaluation`.
3. **اختبار حدود دور ضابط الجودة (`ROLE_QUALITY_OFFICER`):**
   - التأكد من تقييد العرض بوحدته التنظيمية النشطة.
   - التأكد من **تعطيل زر الرفع** عندما تكون حالة التدقيق `Ready` أو `Draft` مع ظهور رسالة التنبيه الإرشادية.
   - التأكد من **تفعيل زر الرفع** فقط عندما تكون الحالة `EvidenceCollection`.
4. **اختبار التنبيه الأمني الإلزامي:**
   - التأكد من تصيير التنبيه الخاص بغياب الفحص المدمج للبرمجيات الخبيثة والاعتماد على الفحص الهيكلي والتشفيري.
5. **اختبار تدفق التنزيل المباشر:**
   - التأكد من استدعاء خدمة التنزيل مع معرف الإصدار الصحيح.
6. **تشغيل كامل جناح اختبارات الواجهة:**
   - ضمان استمرار اجتياز كافة الاختبارات السابقة (26 اختباراً) بالإضافة إلى اختبارات ساحة الأدلة الجديدة بنسبة 100%.

---

## 7. القيود الصارمة والمرحلة القادمة

- **لا يتم تفعيل T-02 في هذا العمل.**
- **لا يتم تعديل Backend أو قاعدة البيانات.**
- **لا يتم تنفيذ أي أمر Git.**
- **التوقف التام بانتظار اعتماد المستخدم الصريح قبل كتابة أي كود.**

