# TASK V2-10 — Catalogue Source Manifest & PDF-to-JSON Traceability Report

**Date:** 2026-11-26  
**Branch:** `v2/planning`  
**Baseline:** `2c291056f21abdc46d2350e4d7e0e6a9fac93176` (pre-TASK V2-10)  

---

## 1. Reconciled Source Manifest

| Source ID | Exact Filename / Path on Disk | Type & Purpose | SHA-256 | Size (Bytes) | Pages | Relationship to Catalogue |
|---|---|---|---|---:|---:|---|
| `SRC-PDF-01` | `docs/reference/كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` (identical copy at repo root; historically cited as `...(1)(5).pdf`) | Institutional internal-audit guide (`نسخة رسمية للاعتماد` cover wording) | `b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3` | 396,258 | 10 | Authoritative Arabic source for all 39 domains, 72 questions, 83 evidence items, and 8 profiles |
| `SRC-JSON-V1` | `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json` (historical pre-V2-10 Arabic-only snapshot) | Structured JSON transcription (Arabic-only, `translation_en: null`) | `92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a` | 49,813 | — | Historical Arabic-only transcription imported prior to TASK V2-10 |
| `SRC-JSON-V2` | `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json` (current TASK V2-10 bilingual snapshot) | Structured JSON transcription + `PROJECT_PRODUCED_UNRATIFIED` English translations | `c36746f99ef8174d24873c1eb408a8a0a81a27a500b7bf9fff222ba5b775c23c` | — | — | Active verified JSON source consumed by `V2CatalogueImportService` |
| `SRC-ISO-2025` | `secrete/اتفاقية الايزو/ISO21001/ISO 21001 2025.pdf` | Reference ISO 21001:2025 standard document | `4047df0c087a4fe4d280fde3d99d895d194d0e710436a0c3a235e7bc88d6af79` | — | — | Reference standard only; no normative clause crosswalk is inferred into `IsoClauseHint` |

---

## 2. Source Approval, Provenance & Translation Status

1. **Source Identity & Integrity:** Verified 10-page PDF (`b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`) matching `SRC-JSON-V2` across all 39 domains, 72 questions, and 83 evidence items.
2. **Project-Owner Source Selection:** Selected by project owner on `2026-11-22` (`PROJECT_OWNER_SELECTED`).
3. **Cover Wording vs. Formal Ratification:** Cover page reads `نسخة رسمية للاعتماد`; no separate ratification decree, signature, or effective date is present (`institutional_ratification_reference: null`).
4. **Translation Provenance:** All `72/72` questions and `83/83` evidence items now have consistent English translations marked `PROJECT_PRODUCED_UNRATIFIED`. They are not claimed as officially ratified university translations.
5. **Question-to-Evidence Relationship Semantics:** The source PDF groups evidence items at the **domain level** (`InstitutionalRequiredEvidenceItem.DomainId`), not per question. `V2CatalogueImportService` preserves `InferredQuestionEvidenceLinksCount = 0` and does **not** fabricate the 165 derived `InstitutionalQuestionRequiredEvidence` rows.
6. **`LIB-03` & `LIB-04` Library Anomaly Resolution:** Verified on PDF Page 4 (printed page 3): both `المصادر الإلكترونية` (`LIB-03`) and `رضا المستفيدين` (`LIB-04`) literally list `اشتراكات` and `تقارير التحديث` in the source PDF. Preserved verbatim with distinct identifiers (`LIB-03-E01/E02` and `LIB-04-E01/E02`) and flagged in `reported_anomalies` for catalogue-owner review.

---

## 3. Complete PDF-to-JSON Traceability Matrix (39 Domains / 72 Questions / 83 Evidence Items)

| Source Page (PDF) | Profile / Scope | JSON Identifier | Arabic Source Text | English Translation (`PROJECT_PRODUCED_UNRATIFIED`) | Verification Result |
|---:|---|---|---|---|---|
| 3 | COMMON | `COM-01` (Domain) | الهيكل التنظيمي | — | MATCH |
| 3 | COMMON | `COM-01-Q01` (Question) | هل يوجد هيكل تنظيمي معتمد ومحدث؟ | Is there an approved and up-to-date organizational structure? | MATCH |
| 3 | COMMON | `COM-01-Q02` (Question) | هل يوضح خطوط السلطة والمسؤوليات؟ | Does it clearly define lines of authority and responsibilities? | MATCH |
| 3 | COMMON | `COM-01-Q03` (Question) | هل يتم مراجعته وتعميمه دورياً؟ | Is it periodically reviewed and circulated? | MATCH |
| 3 | COMMON | `COM-01-E01` (Evidence) | نسخة الهيكل المعتمد | Copy of approved organizational structure | MATCH |
| 3 | COMMON | `COM-01-E02` (Evidence) | قرار الاعتماد | Approval decision | MATCH |
| 3 | COMMON | `COM-01-E03` (Evidence) | سجل التحديثات | Update log | MATCH |
| 3 | COMMON | `COM-01-E04` (Evidence) | تعميم داخلي | Internal circular | MATCH |
| 3 | COMMON | `COM-02` (Domain) | الوصف الوظيفي | — | MATCH |
| 3 | COMMON | `COM-02-Q01` (Question) | هل يوجد وصف وظيفي لكل موظف؟ | Is there a job description for every employee? | MATCH |
| 3 | COMMON | `COM-02-Q02` (Question) | هل يتوافق مع المهام الفعلية؟ | Does it align with actual assigned duties? | MATCH |
| 3 | COMMON | `COM-02-Q03` (Question) | هل يتم تحديثه بشكل دوري؟ | Is it periodically updated? | MATCH |
| 3 | COMMON | `COM-02-E01` (Evidence) | بطاقات الوصف الوظيفي | Job description cards | MATCH |
| 3 | COMMON | `COM-02-E02` (Evidence) | تواقيع الموظفين | Employee signatures | MATCH |
| 3 | COMMON | `COM-02-E03` (Evidence) | سجل التحديث | Update log | MATCH |
| 3 | COMMON | `COM-03` (Domain) | ضبط الوثائق والسجلات | — | MATCH |
| 3 | COMMON | `COM-03-Q01` (Question) | هل يتم تطبيق إجراء ضبط الوثائق؟ | Is a document control procedure applied? | MATCH |
| 3 | COMMON | `COM-03-Q02` (Question) | هل يتم التحكم بالإصدارات؟ | Are document versions controlled? | MATCH |
| 3 | COMMON | `COM-03-Q03` (Question) | هل يتم أرشفة الوثائق وإتاحتها؟ | Are documents archived and made accessible? | MATCH |
| 3 | COMMON | `COM-03-E01` (Evidence) | سجل الوثائق | Document register | MATCH |
| 3 | COMMON | `COM-03-E02` (Evidence) | سجل الإصدارات | Version control log | MATCH |
| 3 | COMMON | `COM-03-E03` (Evidence) | طلبات تعديل الوثائق | Document change requests | MATCH |
| 3 | COMMON | `COM-03-E04` (Evidence) | نظام الأرشفة | Archiving system | MATCH |
| 3 | COMMON | `COM-04` (Domain) | الخطة الاستراتيجية | — | MATCH |
| 3 | COMMON | `COM-04-Q01` (Question) | هل توجد خطة استراتيجية معتمدة؟ | Is there an approved strategic plan? | MATCH |
| 3 | COMMON | `COM-04-Q02` (Question) | هل تتماشى مع رؤية الجامعة؟ | Does it align with the University's vision? | MATCH |
| 3 | COMMON | `COM-04-Q03` (Question) | هل يتم تتبع تنفيذها؟ | Is its implementation tracked? | MATCH |
| 3 | COMMON | `COM-04-E01` (Evidence) | وثيقة الخطة | Strategic plan document | MATCH |
| 3 | COMMON | `COM-04-E02` (Evidence) | تقارير متابعة | Follow-up reports | MATCH |
| 3 | COMMON | `COM-04-E03` (Evidence) | مؤشرات الأداء | Key performance indicators (KPIs) | MATCH |
| 3 | COMMON | `COM-05` (Domain) | مؤشرات الأداء | — | MATCH |
| 3 | COMMON | `COM-05-Q01` (Question) | هل توجد مؤشرات أداء واضحة؟ | Are there clear key performance indicators (KPIs)? | MATCH |
| 3 | COMMON | `COM-05-Q02` (Question) | هل يتم قياسها وتحليلها دورياً؟ | Are they measured and analyzed periodically? | MATCH |
| 3 | COMMON | `COM-05-Q03` (Question) | هل تُتخذ إجراءات بناءً على النتائج؟ | Are actions taken based on the results? | MATCH |
| 3 | COMMON | `COM-05-E01` (Evidence) | تقارير KPI | KPI reports | MATCH |
| 3 | COMMON | `COM-05-E02` (Evidence) | تحليل الأداء | Performance analysis | MATCH |
| 3 | COMMON | `COM-05-E03` (Evidence) | خطط التحسين | Improvement plans | MATCH |
| 3 | COMMON | `COM-06` (Domain) | تحليل SWOT | — | MATCH |
| 3 | COMMON | `COM-06-Q01` (Question) | هل تم إعداد تحليل SWOT؟ | Has a SWOT analysis been prepared? | MATCH |
| 3 | COMMON | `COM-06-Q02` (Question) | هل يتم تحديثه واستخدامه في التخطيط؟ | Is it updated and used in planning? | MATCH |
| 3 | COMMON | `COM-06-E01` (Evidence) | تقرير SWOT | SWOT report | MATCH |
| 3 | COMMON | `COM-06-E02` (Evidence) | محاضر الاجتماعات | Meeting minutes | MATCH |
| 3 | COMMON | `COM-07` (Domain) | إدارة المخاطر | — | MATCH |
| 3 | COMMON | `COM-07-Q01` (Question) | هل تم تحديد وتقييم المخاطر؟ | Have risks been identified and assessed? | MATCH |
| 3 | COMMON | `COM-07-Q02` (Question) | هل توجد خطط معالجة ومراجعة دورية؟ | Are there treatment plans and periodic reviews? | MATCH |
| 3 | COMMON | `COM-07-E01` (Evidence) | سجل المخاطر | Risk register | MATCH |
| 3 | COMMON | `COM-07-E02` (Evidence) | خطة المعالجة | Risk treatment plan | MATCH |
| 3 | COMMON | `COM-07-E03` (Evidence) | تقارير المراجعة | Review reports | MATCH |
| 3 | COMMON | `COM-08` (Domain) | التدريب والكفاءة | — | MATCH |
| 3 | COMMON | `COM-08-Q01` (Question) | هل توجد خطة تدريب سنوية؟ | Is there an annual training plan? | MATCH |
| 3 | COMMON | `COM-08-Q02` (Question) | هل يتم تنفيذها وتقييم أثرها؟ | Is it implemented and its impact evaluated? | MATCH |
| 3 | COMMON | `COM-08-E01` (Evidence) | خطة تدريب | Training plan | MATCH |
| 3 | COMMON | `COM-08-E02` (Evidence) | سجلات حضور | Attendance records | MATCH |
| 3 | COMMON | `COM-08-E03` (Evidence) | تقارير التقييم | Evaluation reports | MATCH |
| 3 | COMMON | `COM-09` (Domain) | الشكاوى ورضا المستفيدين | — | MATCH |
| 3 | COMMON | `COM-09-Q01` (Question) | هل توجد آلية فعّالة للشكاوى؟ | Is there an effective complaints mechanism? | MATCH |
| 3 | COMMON | `COM-09-Q02` (Question) | هل يتم تحليل الشكاوى وقياس رضا المستفيدين؟ | Are complaints analyzed and beneficiary satisfaction measured? | MATCH |
| 3 | COMMON | `COM-09-Q03` (Question) | هل تُنفذ تحسينات؟ | Are improvements implemented? | MATCH |
| 3 | COMMON | `COM-09-E01` (Evidence) | نماذج الشكاوى | Complaint forms | MATCH |
| 3 | COMMON | `COM-09-E02` (Evidence) | تقارير التحليل | Analysis reports | MATCH |
| 3 | COMMON | `COM-09-E03` (Evidence) | استبانات الرضا | Satisfaction surveys | MATCH |
| 4 | COLLEGES | `COL-01` (Domain) | تصميم البرامج الدراسية | — | MATCH |
| 4 | COLLEGES | `COL-01-Q01` (Question) | هل توجد آلية لتصميم البرامج؟ | Is there a mechanism for designing academic programs? | MATCH |
| 4 | COLLEGES | `COL-01-Q02` (Question) | هل يتم اعتماد وتحديث الخطط الدراسية؟ | Are study plans approved and updated? | MATCH |
| 4 | COLLEGES | `COL-01-E01` (Evidence) | ملفات البرامج | Program files | MATCH |
| 4 | COLLEGES | `COL-01-E02` (Evidence) | خطط دراسية معتمدة | Approved study plans | MATCH |
| 4 | COLLEGES | `COL-02` (Domain) | الامتحانات والتقييم | — | MATCH |
| 4 | COLLEGES | `COL-02-Q01` (Question) | هل تُعد الامتحانات وفق معايير؟ | Are examinations prepared according to defined standards? | MATCH |
| 4 | COLLEGES | `COL-02-Q02` (Question) | هل يتم تحليل النتائج؟ | Are examination results analyzed? | MATCH |
| 4 | COLLEGES | `COL-02-E01` (Evidence) | نماذج الامتحانات | Examination samples | MATCH |
| 4 | COLLEGES | `COL-02-E02` (Evidence) | تقارير تحليل النتائج | Results analysis reports | MATCH |
| 4 | COLLEGES | `COL-03` (Domain) | التعليم الإلكتروني | — | MATCH |
| 4 | COLLEGES | `COL-03-Q01` (Question) | هل يوجد نظام تعليم إلكتروني فعال؟ | Is there an effective e-learning system? | MATCH |
| 4 | COLLEGES | `COL-03-Q02` (Question) | هل يتم قياس استخدامه؟ | Is its usage measured? | MATCH |
| 4 | COLLEGES | `COL-03-E01` (Evidence) | تقارير LMS | LMS reports | MATCH |
| 4 | COLLEGES | `COL-03-E02` (Evidence) | سجلات الاستخدام | Usage logs | MATCH |
| 4 | COLLEGES | `COL-04` (Domain) | متابعة الخريجين | — | MATCH |
| 4 | COLLEGES | `COL-04-Q01` (Question) | هل يتم متابعة الخريجين؟ | Is alumni follow-up conducted? | MATCH |
| 4 | COLLEGES | `COL-04-Q02` (Question) | هل تُستخدم النتائج للتحسين؟ | Are the results used for improvement? | MATCH |
| 4 | COLLEGES | `COL-04-E01` (Evidence) | تقارير متابعة الخريجين | Alumni follow-up reports | MATCH |
| 4 | COLLEGES | `COL-04-E02` (Evidence) | استبانات | Surveys | MATCH |
| 4 | LIBRARY | `LIB-01` (Domain) | نظام إدارة المكتبة | — | MATCH |
| 4 | LIBRARY | `LIB-01-Q01` (Question) | هل يوجد نظام مكتبة فعال؟ | Is there an effective library management system? | MATCH |
| 4 | LIBRARY | `LIB-01-Q02` (Question) | هل يتم تحديثه وصيانته؟ | Is it updated and maintained? | MATCH |
| 4 | LIBRARY | `LIB-01-E01` (Evidence) | نظام المكتبة | Library system | MATCH |
| 4 | LIBRARY | `LIB-01-E02` (Evidence) | تقارير الاستخدام | Usage reports | MATCH |
| 4 | LIBRARY | `LIB-02` (Domain) | الإعارة | — | MATCH |
| 4 | LIBRARY | `LIB-02-Q01` (Question) | هل توجد إجراءات إعارة واضحة؟ | Are there clear circulation (borrowing) procedures? | MATCH |
| 4 | LIBRARY | `LIB-02-Q02` (Question) | هل يتم توثيق العمليات؟ | Are circulation operations documented? | MATCH |
| 4 | LIBRARY | `LIB-02-E01` (Evidence) | سجلات الإعارة | Circulation records | MATCH |
| 4 | LIBRARY | `LIB-03` (Domain) | المصادر الإلكترونية | — | MATCH |
| 4 | LIBRARY | `LIB-03-Q01` (Question) | هل يتم تحديث الاشتراكات وقواعد البيانات؟ | Are subscriptions and databases updated? | MATCH |
| 4 | LIBRARY | `LIB-03-E01` (Evidence) | اشتراكات | Subscriptions | MATCH |
| 4 | LIBRARY | `LIB-03-E02` (Evidence) | تقارير التحديث | Update reports | MATCH |
| 4 | LIBRARY | `LIB-04` (Domain) | رضا المستفيدين | — | MATCH |
| 4 | LIBRARY | `LIB-04-Q01` (Question) | هل يتم قياس رضا المستفيدين؟ | Is beneficiary satisfaction measured? | MATCH |
| 4 | LIBRARY | `LIB-04-Q02` (Question) | هل تُحل الشكاوى؟ | Are complaints resolved? | MATCH |
| 4 | LIBRARY | `LIB-04-E01` (Evidence) | اشتراكات | Subscriptions | MATCH |
| 4 | LIBRARY | `LIB-04-E02` (Evidence) | تقارير التحديث | Update reports | MATCH |
| 4 | COMPUTER_CENTER | `IT-01` (Domain) | سياسات تقنية المعلومات | — | MATCH |
| 4 | COMPUTER_CENTER | `IT-01-Q01` (Question) | هل توجد سياسات IT معتمدة؟ | Are there approved IT policies? | MATCH |
| 4 | COMPUTER_CENTER | `IT-01-Q02` (Question) | هل يتم تطبيقها؟ | Are they enforced? | MATCH |
| 4 | COMPUTER_CENTER | `IT-01-E01` (Evidence) | سياسات IT | IT policies | MATCH |
| 4 | COMPUTER_CENTER | `IT-01-E02` (Evidence) | تقارير الامتثال | Compliance reports | MATCH |
| 4 | COMPUTER_CENTER | `IT-02` (Domain) | أمن المعلومات | — | MATCH |
| 4 | COMPUTER_CENTER | `IT-02-Q01` (Question) | هل تُطبق ضوابط أمن المعلومات؟ | Are information security controls applied? | MATCH |
| 4 | COMPUTER_CENTER | `IT-02-Q02` (Question) | هل تُراجع دورياً؟ | Are they reviewed periodically? | MATCH |
| 4 | COMPUTER_CENTER | `IT-02-E01` (Evidence) | تقارير الأمن | Security reports | MATCH |
| 4 | COMPUTER_CENTER | `IT-02-E02` (Evidence) | سجلات الدخول | Access logs | MATCH |
| 4 | COMPUTER_CENTER | `IT-03` (Domain) | الدعم الفني | — | MATCH |
| 4 | COMPUTER_CENTER | `IT-03-Q01` (Question) | هل يوجد نظام دعم فعال؟ | Is there an effective technical support system? | MATCH |
| 4 | COMPUTER_CENTER | `IT-03-Q02` (Question) | هل يتم قياس زمن الاستجابة؟ | Is response time measured? | MATCH |
| 4 | COMPUTER_CENTER | `IT-03-E01` (Evidence) | سجل الطلبات | Ticket/request log | MATCH |
| 4 | COMPUTER_CENTER | `IT-03-E02` (Evidence) | تقارير SLA (وثائق رسمية تقيس أداء مزود الخدمة مقابل معايير محددة مسبقاً مثل وقت التشغيل، سرعة الاستجابة، ووقت الحل مع العميل) | SLA reports (official documents measuring service-provider performance against predefined standards such as uptime, response speed, and resolution time with the client) | MATCH |
| 5 | HEALTH_CENTER | `HC-01` (Domain) | السلامة الصحية | — | MATCH |
| 5 | HEALTH_CENTER | `HC-01-Q01` (Question) | هل تُطبق سياسات السلامة؟ | Are health safety policies applied? | MATCH |
| 5 | HEALTH_CENTER | `HC-01-Q02` (Question) | هل تُراجع دورياً؟ | Are they reviewed periodically? | MATCH |
| 5 | HEALTH_CENTER | `HC-01-E01` (Evidence) | سياسات | Policies | MATCH |
| 5 | HEALTH_CENTER | `HC-01-E02` (Evidence) | تقارير التفتيش | Inspection reports | MATCH |
| 5 | HEALTH_CENTER | `HC-02` (Domain) | مكافحة العدوى | — | MATCH |
| 5 | HEALTH_CENTER | `HC-02-Q01` (Question) | هل تُطبق إجراءات مكافحة العدوى؟ | Are infection control procedures applied? | MATCH |
| 5 | HEALTH_CENTER | `HC-02-Q02` (Question) | هل يتم تدريب الكادر؟ | Is staff training conducted? | MATCH |
| 5 | HEALTH_CENTER | `HC-02-E01` (Evidence) | سجلات التعقيم | Sterilization records | MATCH |
| 5 | HEALTH_CENTER | `HC-02-E02` (Evidence) | سجلات التدريب | Training records | MATCH |
| 5 | HEALTH_CENTER | `HC-03` (Domain) | الطوارئ | — | MATCH |
| 5 | HEALTH_CENTER | `HC-03-Q01` (Question) | هل توجد خطة طوارئ؟ | Is there an emergency plan? | MATCH |
| 5 | HEALTH_CENTER | `HC-03-Q02` (Question) | هل تُنفذ تدريبات؟ | Are emergency drills conducted? | MATCH |
| 5 | HEALTH_CENTER | `HC-03-E01` (Evidence) | خطة الطوارئ | Emergency plan | MATCH |
| 5 | HEALTH_CENTER | `HC-03-E02` (Evidence) | سجلات التدريب | Training records | MATCH |
| 5 | HEALTH_CENTER | `HC-04` (Domain) | إدارة النفايات الطبية | — | MATCH |
| 5 | HEALTH_CENTER | `HC-04-Q01` (Question) | هل تُدار النفايات وفق المعايير؟ | Is medical waste managed according to standards? | MATCH |
| 5 | HEALTH_CENTER | `HC-04-E01` (Evidence) | سجلات التخلص | Disposal records | MATCH |
| 5 | HEALTH_CENTER | `HC-04-E02` (Evidence) | تقارير التفتيش | Inspection reports | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-01` (Domain) | إجراءات القبول | — | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-01-Q01` (Question) | هل تتم وفق نماذج معتمدة؟ | Are admissions processed using approved forms? | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-01-Q02` (Question) | هل يتم تدقيق الطلبات؟ | Are applications audited? | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-01-E01` (Evidence) | نماذج القبول | Admission forms | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-01-E02` (Evidence) | ملفات الطلبة | Student files | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-02` (Domain) | حفظ السجلات | — | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-02-Q01` (Question) | هل تُحفظ الملفات بشكل آمن؟ | Are files stored securely? | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-02-Q02` (Question) | هل توجد نسخ احتياطية؟ | Are backup copies maintained? | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-02-E01` (Evidence) | ملفات الطلبة | Student files | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-02-E02` (Evidence) | سجلات الأرشفة | Archiving records | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-03` (Domain) | حماية البيانات | — | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-03-Q01` (Question) | هل تُطبق سياسات حماية البيانات؟ | Are data protection policies applied? | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-03-E01` (Evidence) | سياسات | Policies | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-03-E02` (Evidence) | سجلات الصلاحيات | Access-permission logs | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-04` (Domain) | إصدار الوثائق | — | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-04-Q01` (Question) | هل يتم الإصدار وفق إجراءات معتمدة؟ | Are documents issued according to approved procedures? | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-04-E01` (Evidence) | نماذج الإصدار | Issuance forms | MATCH |
| 5 | ADMISSIONS_REGISTRATION | `AR-04-E02` (Evidence) | سجلات الطلبات | Request logs | MATCH |
| 5 | PROCUREMENT | `PR-01` (Domain) | سياسة المشتريات | — | MATCH |
| 5 | PROCUREMENT | `PR-01-Q01` (Question) | هل توجد سياسة مشتريات معتمدة؟ | Is there an approved procurement policy? | MATCH |
| 5 | PROCUREMENT | `PR-01-Q02` (Question) | هل يتم الالتزام بها؟ | Is it complied with? | MATCH |
| 5 | PROCUREMENT | `PR-01-E01` (Evidence) | وثيقة السياسة | Policy document | MATCH |
| 5 | PROCUREMENT | `PR-01-E02` (Evidence) | تقارير الامتثال | Compliance reports | MATCH |
| 5 | PROCUREMENT | `PR-02` (Domain) | العطاءات | — | MATCH |
| 5 | PROCUREMENT | `PR-02-Q01` (Question) | هل تتم بشفافية؟ | Are tenders conducted transparently? | MATCH |
| 5 | PROCUREMENT | `PR-02-Q02` (Question) | هل يتم التوثيق الكامل؟ | Is complete documentation maintained? | MATCH |
| 5 | PROCUREMENT | `PR-02-E01` (Evidence) | ملفات العطاءات | Tender files | MATCH |
| 5 | PROCUREMENT | `PR-02-E02` (Evidence) | إعلانات | Announcements | MATCH |
| 5 | PROCUREMENT | `PR-03` (Domain) | تقييم الموردين | — | MATCH |
| 5 | PROCUREMENT | `PR-03-Q01` (Question) | هل يتم تقييم الموردين دورياً؟ | Are suppliers evaluated periodically? | MATCH |
| 5 | PROCUREMENT | `PR-03-E01` (Evidence) | نماذج التقييم | Evaluation forms | MATCH |
| 5 | PROCUREMENT | `PR-03-E02` (Evidence) | تقارير | Reports | MATCH |
| 5 | PROCUREMENT | `PR-04` (Domain) | الاستلام والفحص | — | MATCH |
| 5 | PROCUREMENT | `PR-04-Q01` (Question) | هل يتم فحص المواد المستلمة؟ | Are received materials inspected? | MATCH |
| 5 | PROCUREMENT | `PR-04-E01` (Evidence) | سجلات الاستلام | Receiving records | MATCH |
| 5 | PROCUREMENT | `PR-04-E02` (Evidence) | تقارير الفحص | Inspection reports | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-01` (Domain) | سياسات البحث | — | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-01-Q01` (Question) | هل توجد سياسات بحث علمي؟ | Are there scientific research policies? | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-01-E01` (Evidence) | وثائق السياسات | Policy documents | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-02` (Domain) | دعم الباحثين | — | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-02-Q01` (Question) | هل يتم تقديم دعم وتمويل؟ | Are support and funding provided to researchers? | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-02-E01` (Evidence) | سجلات التمويل | Funding records | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-02-E02` (Evidence) | خطط الدعم | Support plans | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-03` (Domain) | أخلاقيات البحث | — | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-03-Q01` (Question) | هل توجد لجنة أخلاقيات؟ | Is there a research ethics committee? | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-03-Q02` (Question) | هل يتم اعتماد الدراسات؟ | Are studies formally approved? | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-03-E01` (Evidence) | موافقات أخلاقية | Ethics approvals | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-04` (Domain) | النشر العلمي | — | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-04-Q01` (Question) | هل تتم متابعة النشر؟ | Is scientific publishing tracked? | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-04-E01` (Evidence) | تقارير النشر | Publishing reports | MATCH |
| 6 | SCIENTIFIC_RESEARCH | `SR-04-E02` (Evidence) | قواعد بيانات | Databases | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-01` (Domain) | المراسلات | — | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-01-Q01` (Question) | هل يتم ضبط الصادر والوارد؟ | Are incoming and outgoing correspondence controlled? | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-01-E01` (Evidence) | سجل المراسلات | Correspondence register | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-02` (Domain) | الأرشفة | — | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-02-Q01` (Question) | هل يوجد نظام أرشفة فعال؟ | Is there an effective archiving system? | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-02-E01` (Evidence) | نظام الأرشفة | Archiving system | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-03` (Domain) | أمن المعلومات | — | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-03-Q01` (Question) | هل يتم حماية المعلومات؟ | Is information protected? | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-03-E01` (Evidence) | سياسات | Policies | MATCH |
| 6 | PRESIDENCY_DIWAN | `PD-03-E02` (Evidence) | تقارير الأمن | Security reports | MATCH |
