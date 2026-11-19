# ZU-ISO-System — Phase 1.7.2.A — Stage 2.1.1 Concurrency Guard Report
## Loading Concurrency Guard (تحصين قفل التزامن غير المتزامن)

**تاريخ التوثيق:** 30 أكتوبر 2026  
**المستخدم المستهدف:** مدير الجودة (`Quality Manager` — `qm.dev`)  
**الحالة:** مكتمل ومتحقق منه هندسياً بنجاح (COMPLETED & VERIFIED)  

---

## 1. نموذج التفاعل المعتمد ومبررات الاختيار (Chosen Interaction Model)

تم اعتماد **الخيار (أ) — الطلب النشط الأحادي (Option A — Single Active Request)** بناءً على التحليل المعماري الدقيق لطبيعة النظام:

### أسباب اختيار الخيار (أ) وتفضيله على الخيار (ب):
1. **طبيعة معمارية النافذة المنبثقة (Single Modal Architecture):**  
   واجهة النظام تعرض نافذة تفاصيل منبثقة واحدة فقط في كل مرة (`activeDetailsAudit`). السماح بطلبات متزامنة مستقلة (Option B) سيؤدي إلى تنافس غير مرغوب فيه (Race Condition) حيث تقوم الاستجابة الأبطأ ب덮 نافذة التدقيق التي طلبها المستخدم مؤخراً، أو فتح نوافذ متعارضة.
2. **سد ثغرة التزامن اللحظي في React State:**  
   تحديثات حالة React (`useState`) غير متزامنة ويتم تجميعها في دفعات (Batched Updates). إذا قام المستخدم بالنقر السريع المزدوج (Rapid Double-Click) على زر التفاصيل أو نقر زرين متجاورين في نفس إطار العرض (Browser Tick)، فإن فحص `if (loadingAuditId) return;` يفشل لأن الحالة لا تتغير فوراً قبل دورة التصيير التالية.
3. **القفل اللحظي عبر `useRef`:**  
   يوفر استخدام `isDetailsLoadingRef.current` قفلاً تزامناً فورياً (Synchronous Mutual Exclusion Lock) في نفس اللحظة التي يتم فيها استدعاء الدالة وقبل أي عملية غير متزامنة، مما يمنع نهائياً أي طلب متكرر أو متزامن.
4. **تجربة مستخدم متماسكة وواضحة (Consistent UX):**  
   - أثناء تحميل أي تدقيق، يتم تعطيل كافة أزرار "التفاصيل" في القائمة ولوحة التحكم (`disabled={Boolean(loadingAuditId)}`).
   - يظهر مؤشر التحميل الدوار (`RefreshCw animate-spin`) والنص `جاري التحميل... / Loading...` حصراً على الصف الجاري جلبه.
   - يعاد تمكين كافة الأزرار فوراً في كتلة `finally`، سواء نجح الطلب أو فشل (Network Error / 401 / 404).

---

## 2. تفصيل الملفات والتعديلات المنفذة (Code Modifications)

### أ. ملف واجهة التطبيق الرئيسية (`frontend/src/App.tsx`):
1. **استيراد `useRef`:**
   ```typescript
   import { useEffect, useState, useRef } from 'react';
   ```
2. **إنشاء القفل التزامني:**
   ```typescript
   // Quality Manager Comprehensive Audit Details Modal State
   const [activeDetailsAudit, setActiveDetailsAudit] = useState<AuditDetail | null>(null);
   const [loadingAuditId, setLoadingAuditId] = useState<string | null>(null);
   const isDetailsLoadingRef = useRef<boolean>(false);
   ```
3. **تحصين دالة `openAuditFullDetails`:**
   ```typescript
   const openAuditFullDetails = async (auditId: string) => {
     // Synchronous concurrency guard: reject duplicate or concurrent requests immediately
     if (isDetailsLoadingRef.current) return;
     isDetailsLoadingRef.current = true;
     setLoadingAuditId(auditId);

     try {
       const detail = await fetchAuditById(auditId);
       setActiveDetailsAudit(detail);
     } catch (err: unknown) {
       console.error(err);
       alert(isRtl ? 'تعذر تحميل تفاصيل عملية التدقيق' : 'Failed to load audit details');
     } finally {
       isDetailsLoadingRef.current = false;
       setLoadingAuditId(null);
     }
   };
   ```
4. **تعطيل أزرار التفاصيل في جدول التدقيقات الحديثة (Dashboard):**
   ```tsx
   <button
     onClick={() => openAuditFullDetails(a.id)}
     disabled={Boolean(loadingAuditId)}
     className="px-2 py-1 rounded border border-zu-border bg-white hover:bg-zu-subtle text-zu-text text-[11px] font-medium disabled:opacity-50 disabled:cursor-not-allowed"
   >
     {loadingAuditId === a.id ? (isRtl ? 'جاري التحميل...' : 'Loading...') : (isRtl ? 'عرض التفاصيل' : 'Details')}
   </button>
   ```

---

### ب. ملف قائمة تدقيقات مدير الجودة (`frontend/src/components/audits/QualityManagerAuditList.tsx`):
1. **تعطيل كافة أزرار التفاصيل أثناء وجود طلب نشط مع إظهار الدوران للصف المعني فقط:**
   ```tsx
   {onOpenDetails && (
     <button
       onClick={() => onOpenDetails(a.id)}
       disabled={Boolean(loadingAuditId)}
       className="px-2.5 py-1.5 rounded-lg border border-zu-primary/30 bg-blue-50 hover:bg-blue-100 text-zu-primary text-xs font-semibold shadow-xs transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-1.5"
     >
       {loadingAuditId === a.id ? (
         <>
           <RefreshCw className="w-3.5 h-3.5 animate-spin" />
           <span>{isRtl ? 'جاري التحميل...' : 'Loading...'}</span>
         </>
       ) : (
         <span>{isRtl ? 'التفاصيل' : 'Details'}</span>
       )}
     </button>
   )}
   ```

---

## 3. مصفوفة التحقق من حالات التزامن والسباق (Concurrency Verification Matrix)

| السيناريو | السلوك المحقق برمجياً | النتيجة |
|---|---|:---:|
| نقر مزدوج سريع على نفس الصف (Rapid Double Click) | يمنعه `isDetailsLoadingRef.current` في اللحظة الأولى تزامناً | **محمي 100%** |
| نقر متزامن على صفين مختلفين | يمنع الطلب الثاني فوراً دون استدعاء الشبكة | **محمي 100%** |
| مظهر الأزرار أثناء التحميل | الصف المحمّل يعرض الدوران، وبقية الصفوف معطلة بوضوح (`disabled:opacity-50`) | **محقق بالكامل** |
| إعادة التمكين عند النجاح | ينفذ في `finally` فور فتح النافذة | **محقق بالكامل** |
| إعادة التمكين عند الفشل (401/404/Network) | ينفذ في `finally` ويطلق القفل فوراً حتى مع وجود الخطأ | **محقق بالكامل** |
| استقلالية نافذة الحركات (`Transitions`) | لم تمس وتعمل بصورة منفصلة | **محقق بالكامل** |

---

## 4. إقرار أداة أتمتة المتصفح (Browser Automation Declaration)

> [!IMPORTANT]
> نؤكد صراحة وشفافية: **لا تتوفر أداة أتمتة متصفح (Browser Automation MCP) نشطة في بيئة الجلسة**.  
> تم التحقق بالكامل من خلال الفحص البرمجي الثابت لشفرة المصدر (Static Code & AST Analysis)، والتحقق من دورة حياة المراجع التزامنية (`useRef`)، واجتياز اختبارات البناء والترجمة واختبارات الانحدار الخلفية، دون أي ادعاء لاختبارات متصفح تفاعلية غير متوفرة.

---

## 5. نتائج الاختبار والتحقق الهندسي (Verification & Test Results)

### أ. بناء الواجهة الأمامية (`npm run build`):
- **الأمر:** `powershell -Command "Set-Location 'frontend'; npm run build"`
- **النتيجة:**
  ```text
  vite v8.3.5 building client environment for production...
  transforming...
  ✓ 2034 modules transformed.
  rendering chunks...
  computing gzip size...
  dist/index.html                   0.97 kB │ gzip:  0.57 kB
  dist/assets/index-BkbMns8s.css   34.92 kB │ gzip:  7.32 kB
  dist/assets/index-A1oYIg-4.js   318.00 kB │ gzip: 90.47 kB
  ✓ built in 1.55s
  ```
- **الحالة:** خلو تام من أي أخطاء ترجمة (Zero TypeScript Errors).

### ب. اختبارات الانحدار الخلفية المؤتمتة (`dotnet test`):
- **الأمر:** `powershell -Command "dotnet test 'backend/ZU.IsoSystem.Api.Tests'"`
- **النتيجة:**
  ```text
  Passed!  - Failed: 0, Passed: 45, Skipped: 0, Total: 45, Duration: 15 s - ZU.IsoSystem.Api.Tests.dll (net10.0)
  ```
- **الحالة:** اجتياز جميع الاختبارات الـ 45 بنسبة 100%.

### ج. فحص عزل قاعدة البيانات التشغيلية (`zu_iso_db`):
- **الاستعلام المنفذ:**
  - عدد السجلات في `audits`: **0**.
  - عدد السجلات في `workflow_transitions`: **0**.
- **الحالة:** لم تمس قاعدة التشغيل، وتمت الاختبارات على قاعدة الاختبار المعزولة `zu_iso_test_db`.

### د. سلامة مستودع Git والقيود:
- لم يتم تنفيذ أي عملية Git (`add`, `commit`, `push`, `reset`, `checkout`).
- لم يتم تعديل أي ملف خارج الملفين المسموح بهما.

---

## 6. القيود المتبقية والتوقف (Remaining Limitations & Halt)

1. **القيود المتبقية:**
   - زر سجل الانتقالات (`Transitions`) لا يزال يعمل بآليته السابقة المستقلة (حيث أنه يفتح نافذة منفصلة)، ولم يتم تقييده بقفل التفاصيل لعدم وجود تداخل بينهما.
   - استدعاء الخطأ في حال فشل الـ API لا يزال يعتمد على تنبيه المتصفح `alert` (المقرر تحسينه مستقبلاً إلى Toast مركزي).
2. **التوقف:**
   - توقفت الآن بالكامل عن أي إجراءات إضافية، ولم أبدأ في المرحلة الثالثة (**Stage 3**)، بانتظار توجيهكم ومراجعتكم الكريمة.

