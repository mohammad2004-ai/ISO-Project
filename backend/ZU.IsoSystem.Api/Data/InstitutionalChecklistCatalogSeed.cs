using System;
using System.Collections.Generic;
using System.Linq;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Data
{
    /// <summary>
    /// Deterministic official Zarqa University Internal Audit Book catalog seed
    /// mirroring DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql verbatim.
    /// Used for InMemory testing and verification; strictly separate from ISO normative tables.
    /// </summary>
    public static class InstitutionalChecklistCatalogSeed
    {
        public static readonly Guid OfficialBookChecklistId = Guid.Parse("d7000001-0000-0000-0000-000000000001");
        public const string OfficialSourceSha256 = "4ce12c9bbb681225e9c49c75cc97d51c0ac9e29f4c7238327afe5ad8ecbe4734";

        public static InstitutionalChecklist CreateOfficialChecklist() => new()
        {
            Id = OfficialBookChecklistId,
            ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK",
            Version = "1.0",
            TitleAr = "قائمة التدقيق الداخلي الرسمية لجامعة الزرقاء — المركز الصحي (13 مجالاً / 31 سؤالاً / 36 دليلاً)",
            TitleEn = "Zarqa University Official Internal Audit Checklist — Health Center (13 Domains / 31 Questions / 36 Evidence Items)",
            SourceDocumentName = "كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf / OFFICIAL_UNIVERSITY_CHECKLIST_MASTER_AR.csv",
            SourceFormCode = "ZU/QP02F003 (Official Instruction Book Alignment)",
            SourceSha256 = OfficialSourceSha256,
            Status = "Approved",
            IsActive = true
        };

        private static Guid DomainId(int idx) => Guid.Parse($"d7000002-0000-0000-0000-{idx:000000000000}");
        private static Guid QuestionId(int idx) => Guid.Parse($"d7000003-0000-0000-0000-{idx:000000000000}");
        private static Guid EvidenceItemId(int idx) => Guid.Parse($"d7000004-0000-0000-0000-{idx:000000000000}");
        private static Guid HistoricalId(int idx) => Guid.Parse($"d7000005-0000-0000-0000-{idx:000000000000}");

        public static List<InstitutionalAuditDomain> CreateDomains() => new()
        {
            new() { Id = DomainId(1), ChecklistId = OfficialBookChecklistId, DomainCode = "A01", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 1, TitleAr = "الهيكل التنظيمي", TitleEn = "Organizational Structure", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(2), ChecklistId = OfficialBookChecklistId, DomainCode = "A02", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 2, TitleAr = "الوصف الوظيفي", TitleEn = "Job Descriptions", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(3), ChecklistId = OfficialBookChecklistId, DomainCode = "A03", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 3, TitleAr = "ضبط الوثائق والسجلات", TitleEn = "Document and Record Control", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(4), ChecklistId = OfficialBookChecklistId, DomainCode = "A04", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 4, TitleAr = "الخطة الاستراتيجية", TitleEn = "Strategic Plan", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(5), ChecklistId = OfficialBookChecklistId, DomainCode = "A05", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 5, TitleAr = "مؤشرات الأداء", TitleEn = "Key Performance Indicators (KPIs)", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(6), ChecklistId = OfficialBookChecklistId, DomainCode = "A06", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 6, TitleAr = "تحليل SWOT", TitleEn = "SWOT Analysis", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(7), ChecklistId = OfficialBookChecklistId, DomainCode = "A07", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 7, TitleAr = "إدارة المخاطر", TitleEn = "Risk Management", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(8), ChecklistId = OfficialBookChecklistId, DomainCode = "A08", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 8, TitleAr = "التدريب والكفاءة", TitleEn = "Training and Competence", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(9), ChecklistId = OfficialBookChecklistId, DomainCode = "A09", DomainScope = "Shared", ApplicableUnitCode = null, SequenceOrder = 9, TitleAr = "الشكاوى ورضا المستفيدين", TitleEn = "Complaints and Beneficiary Satisfaction", OfficialSourceSection = "Part 1: Shared Audit Domains (All University Units) — pp. 2–3" },
            new() { Id = DomainId(10), ChecklistId = OfficialBookChecklistId, DomainCode = "H01", DomainScope = "UnitSpecific", ApplicableUnitCode = "HEALTH_CENTER", SequenceOrder = 10, TitleAr = "السلامة الصحية", TitleEn = "Health Safety", OfficialSourceSection = "Part 2: Unit-Specific Domain Annex — Health Center — p. 5" },
            new() { Id = DomainId(11), ChecklistId = OfficialBookChecklistId, DomainCode = "H02", DomainScope = "UnitSpecific", ApplicableUnitCode = "HEALTH_CENTER", SequenceOrder = 11, TitleAr = "مكافحة العدوى", TitleEn = "Infection Control", OfficialSourceSection = "Part 2: Unit-Specific Domain Annex — Health Center — p. 5" },
            new() { Id = DomainId(12), ChecklistId = OfficialBookChecklistId, DomainCode = "H03", DomainScope = "UnitSpecific", ApplicableUnitCode = "HEALTH_CENTER", SequenceOrder = 12, TitleAr = "الطوارئ", TitleEn = "Emergencies", OfficialSourceSection = "Part 2: Unit-Specific Domain Annex — Health Center — p. 5" },
            new() { Id = DomainId(13), ChecklistId = OfficialBookChecklistId, DomainCode = "H04", DomainScope = "UnitSpecific", ApplicableUnitCode = "HEALTH_CENTER", SequenceOrder = 13, TitleAr = "إدارة النفايات الطبية", TitleEn = "Medical Waste Management", OfficialSourceSection = "Part 2: Unit-Specific Domain Annex — Health Center — p. 5" }
        };

        public static List<InstitutionalChecklistQuestion> CreateQuestions() => new()
        {
            new() { Id = QuestionId(1), DomainId = DomainId(1), QuestionCode = "A01-Q01", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "هل يوجد هيكل تنظيمي معتمد ومحدث؟", QuestionTextEn = "Is there an approved and up-to-date organizational structure?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3" },
            new() { Id = QuestionId(2), DomainId = DomainId(1), QuestionCode = "A01-Q02", SequenceInDomain = 2, SequenceGlobal = 2, QuestionTextAr = "هل يوضح خطوط السلطة والمسؤوليات؟", QuestionTextEn = "Does it clarify lines of authority and responsibilities?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3" },
            new() { Id = QuestionId(3), DomainId = DomainId(1), QuestionCode = "A01-Q03", SequenceInDomain = 3, SequenceGlobal = 3, QuestionTextAr = "هل يتم مراجعته وتعميمه دورياً؟", QuestionTextEn = "Is it reviewed and circulated periodically?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3" },

            new() { Id = QuestionId(4), DomainId = DomainId(2), QuestionCode = "A02-Q01", SequenceInDomain = 1, SequenceGlobal = 4, QuestionTextAr = "هل يوجد وصف وظيفي لكل موظف؟", QuestionTextEn = "Does each employee have a job description?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2" },
            new() { Id = QuestionId(5), DomainId = DomainId(2), QuestionCode = "A02-Q02", SequenceInDomain = 2, SequenceGlobal = 5, QuestionTextAr = "هل يتوافق مع المهام الفعلية؟", QuestionTextEn = "Does it align with actual duties performed?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2" },
            new() { Id = QuestionId(6), DomainId = DomainId(2), QuestionCode = "A02-Q03", SequenceInDomain = 3, SequenceGlobal = 6, QuestionTextAr = "هل يتم تحديثه بشكل دوري؟", QuestionTextEn = "Is it updated periodically?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2" },

            new() { Id = QuestionId(7), DomainId = DomainId(3), QuestionCode = "A03-Q01", SequenceInDomain = 1, SequenceGlobal = 7, QuestionTextAr = "هل يتم تطبيق إجراء ضبط الوثائق؟", QuestionTextEn = "Is the document control procedure implemented?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.5" },
            new() { Id = QuestionId(8), DomainId = DomainId(3), QuestionCode = "A03-Q02", SequenceInDomain = 2, SequenceGlobal = 8, QuestionTextAr = "هل يتم التحكم بالإصدارات؟", QuestionTextEn = "Are document versions controlled?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.5" },
            new() { Id = QuestionId(9), DomainId = DomainId(3), QuestionCode = "A03-Q03", SequenceInDomain = 3, SequenceGlobal = 9, QuestionTextAr = "هل يتم أرشفة الوثائق وإتاحتها؟", QuestionTextEn = "Are documents archived and accessible?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.5" },

            new() { Id = QuestionId(10), DomainId = DomainId(4), QuestionCode = "A04-Q01", SequenceInDomain = 1, SequenceGlobal = 10, QuestionTextAr = "هل توجد خطة استراتيجية معتمدة؟", QuestionTextEn = "Is there an approved strategic plan?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3" },
            new() { Id = QuestionId(11), DomainId = DomainId(4), QuestionCode = "A04-Q02", SequenceInDomain = 2, SequenceGlobal = 11, QuestionTextAr = "هل تتماشى مع رؤية الجامعة؟", QuestionTextEn = "Does it align with the university vision?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3" },
            new() { Id = QuestionId(12), DomainId = DomainId(4), QuestionCode = "A04-Q03", SequenceInDomain = 3, SequenceGlobal = 12, QuestionTextAr = "هل يتم تتبع تنفيذها؟", QuestionTextEn = "Is its implementation tracked?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3" },

            new() { Id = QuestionId(13), DomainId = DomainId(5), QuestionCode = "A05-Q01", SequenceInDomain = 1, SequenceGlobal = 13, QuestionTextAr = "هل توجد مؤشرات أداء واضحة؟", QuestionTextEn = "Are clear key performance indicators defined?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.2 / 9.1" },
            new() { Id = QuestionId(14), DomainId = DomainId(5), QuestionCode = "A05-Q02", SequenceInDomain = 2, SequenceGlobal = 14, QuestionTextAr = "هل يتم قياسها وتحليلها دورياً؟", QuestionTextEn = "Are they measured and analyzed periodically?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.2 / 9.1" },
            new() { Id = QuestionId(15), DomainId = DomainId(5), QuestionCode = "A05-Q03", SequenceInDomain = 3, SequenceGlobal = 15, QuestionTextAr = "هل تُتخذ إجراءات بناءً على النتائج؟", QuestionTextEn = "Are actions taken based on the results?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.2 / 9.1" },

            new() { Id = QuestionId(16), DomainId = DomainId(6), QuestionCode = "A06-Q01", SequenceInDomain = 1, SequenceGlobal = 16, QuestionTextAr = "هل تم إعداد تحليل SWOT؟", QuestionTextEn = "Has a SWOT analysis been prepared?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1" },
            new() { Id = QuestionId(17), DomainId = DomainId(6), QuestionCode = "A06-Q02", SequenceInDomain = 2, SequenceGlobal = 17, QuestionTextAr = "هل يتم تحديثه واستخدامه في التخطيط؟", QuestionTextEn = "Is it updated and used in planning?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1" },

            new() { Id = QuestionId(18), DomainId = DomainId(7), QuestionCode = "A07-Q01", SequenceInDomain = 1, SequenceGlobal = 18, QuestionTextAr = "هل تم تحديد وتقييم المخاطر؟", QuestionTextEn = "Have risks been identified and evaluated?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1" },
            new() { Id = QuestionId(19), DomainId = DomainId(7), QuestionCode = "A07-Q02", SequenceInDomain = 2, SequenceGlobal = 19, QuestionTextAr = "هل توجد خطط معالجة ومراجعة دورية؟", QuestionTextEn = "Are there treatment plans and periodic reviews?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1" },

            new() { Id = QuestionId(20), DomainId = DomainId(8), QuestionCode = "A08-Q01", SequenceInDomain = 1, SequenceGlobal = 20, QuestionTextAr = "هل توجد خطة تدريب سنوية؟", QuestionTextEn = "Is there an annual training plan?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.2 / 7.3" },
            new() { Id = QuestionId(21), DomainId = DomainId(8), QuestionCode = "A08-Q02", SequenceInDomain = 2, SequenceGlobal = 21, QuestionTextAr = "هل يتم تنفيذها وتقييم أثرها؟", QuestionTextEn = "Is it implemented and its impact evaluated?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.2 / 7.3" },

            new() { Id = QuestionId(22), DomainId = DomainId(9), QuestionCode = "A09-Q01", SequenceInDomain = 1, SequenceGlobal = 22, QuestionTextAr = "هل توجد آلية فعّالة للشكاوى؟", QuestionTextEn = "Is there an effective complaints mechanism?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3" },
            new() { Id = QuestionId(23), DomainId = DomainId(9), QuestionCode = "A09-Q02", SequenceInDomain = 2, SequenceGlobal = 23, QuestionTextAr = "هل يتم تحليل الشكاوى وقياس رضا المستفيدين؟", QuestionTextEn = "Are complaints analyzed and beneficiary satisfaction measured?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3" },
            new() { Id = QuestionId(24), DomainId = DomainId(9), QuestionCode = "A09-Q03", SequenceInDomain = 3, SequenceGlobal = 24, QuestionTextAr = "هل تُنفذ تحسينات؟", QuestionTextEn = "Are improvements implemented?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3" },

            new() { Id = QuestionId(25), DomainId = DomainId(10), QuestionCode = "H01-Q01", SequenceInDomain = 1, SequenceGlobal = 25, QuestionTextAr = "هل تُطبق سياسات السلامة؟", QuestionTextEn = "Are health safety policies applied?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5" },
            new() { Id = QuestionId(26), DomainId = DomainId(10), QuestionCode = "H01-Q02", SequenceInDomain = 2, SequenceGlobal = 26, QuestionTextAr = "هل تُراجع دورياً؟", QuestionTextEn = "Are they reviewed periodically?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5" },

            new() { Id = QuestionId(27), DomainId = DomainId(11), QuestionCode = "H02-Q01", SequenceInDomain = 1, SequenceGlobal = 27, QuestionTextAr = "هل تُطبق إجراءات مكافحة العدوى؟", QuestionTextEn = "Are infection control procedures applied?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5" },
            new() { Id = QuestionId(28), DomainId = DomainId(11), QuestionCode = "H02-Q02", SequenceInDomain = 2, SequenceGlobal = 28, QuestionTextAr = "هل يتم تدريب الكادر؟", QuestionTextEn = "Is staff trained?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5" },

            new() { Id = QuestionId(29), DomainId = DomainId(12), QuestionCode = "H03-Q01", SequenceInDomain = 1, SequenceGlobal = 29, QuestionTextAr = "هل توجد خطة طوارئ؟", QuestionTextEn = "Is there an emergency plan?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5" },
            new() { Id = QuestionId(30), DomainId = DomainId(12), QuestionCode = "H03-Q02", SequenceInDomain = 2, SequenceGlobal = 30, QuestionTextAr = "هل تُنفذ تدريبات؟", QuestionTextEn = "Are emergency drills conducted?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5" },

            new() { Id = QuestionId(31), DomainId = DomainId(13), QuestionCode = "H04-Q01", SequenceInDomain = 1, SequenceGlobal = 31, QuestionTextAr = "هل تُدار النفايات وفق المعايير؟", QuestionTextEn = "Is medical waste managed according to standards?", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5" }
        };

        public static List<InstitutionalRequiredEvidenceItem> CreateRequiredEvidenceItems() => new()
        {
            new() { Id = EvidenceItemId(1), DomainId = DomainId(1), EvidenceCode = "A01-E01", SequenceInDomain = 1, EvidenceNameAr = "نسخة الهيكل المعتمد", EvidenceNameEn = "Approved organizational structure copy", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3" },
            new() { Id = EvidenceItemId(2), DomainId = DomainId(1), EvidenceCode = "A01-E02", SequenceInDomain = 2, EvidenceNameAr = "قرار الاعتماد", EvidenceNameEn = "Approval decision", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3" },
            new() { Id = EvidenceItemId(3), DomainId = DomainId(1), EvidenceCode = "A01-E03", SequenceInDomain = 3, EvidenceNameAr = "سجل التحديثات", EvidenceNameEn = "Revision/update register", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3" },
            new() { Id = EvidenceItemId(4), DomainId = DomainId(1), EvidenceCode = "A01-E04", SequenceInDomain = 4, EvidenceNameAr = "تعميم داخلي", EvidenceNameEn = "Internal circular", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3" },

            new() { Id = EvidenceItemId(5), DomainId = DomainId(2), EvidenceCode = "A02-E01", SequenceInDomain = 1, EvidenceNameAr = "بطاقات الوصف الوظيفي", EvidenceNameEn = "Job description cards", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2" },
            new() { Id = EvidenceItemId(6), DomainId = DomainId(2), EvidenceCode = "A02-E02", SequenceInDomain = 2, EvidenceNameAr = "تواقيع الموظفين", EvidenceNameEn = "Employee acknowledgment signatures", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2" },
            new() { Id = EvidenceItemId(7), DomainId = DomainId(2), EvidenceCode = "A02-E03", SequenceInDomain = 3, EvidenceNameAr = "سجل التحديث", EvidenceNameEn = "Update register", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2" },

            new() { Id = EvidenceItemId(8), DomainId = DomainId(3), EvidenceCode = "A03-E01", SequenceInDomain = 1, EvidenceNameAr = "سجل الوثائق", EvidenceNameEn = "Master document register", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.5" },
            new() { Id = EvidenceItemId(9), DomainId = DomainId(3), EvidenceCode = "A03-E02", SequenceInDomain = 2, EvidenceNameAr = "سجل الإصدارات", EvidenceNameEn = "Version control register", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.5" },
            new() { Id = EvidenceItemId(10), DomainId = DomainId(3), EvidenceCode = "A03-E03", SequenceInDomain = 3, EvidenceNameAr = "طلبات تعديل الوثائق", EvidenceNameEn = "Document change requests", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.5" },
            new() { Id = EvidenceItemId(11), DomainId = DomainId(3), EvidenceCode = "A03-E04", SequenceInDomain = 4, EvidenceNameAr = "نظام الأرشفة", EvidenceNameEn = "Archiving system", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.5" },

            new() { Id = EvidenceItemId(12), DomainId = DomainId(4), EvidenceCode = "A04-E01", SequenceInDomain = 1, EvidenceNameAr = "وثيقة الخطة", EvidenceNameEn = "Strategic plan document", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3" },
            new() { Id = EvidenceItemId(13), DomainId = DomainId(4), EvidenceCode = "A04-E02", SequenceInDomain = 2, EvidenceNameAr = "تقارير متابعة", EvidenceNameEn = "Follow-up reports", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3" },
            new() { Id = EvidenceItemId(14), DomainId = DomainId(4), EvidenceCode = "A04-E03", SequenceInDomain = 3, EvidenceNameAr = "مؤشرات الأداء", EvidenceNameEn = "Performance indicators", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3" },

            new() { Id = EvidenceItemId(15), DomainId = DomainId(5), EvidenceCode = "A05-E01", SequenceInDomain = 1, EvidenceNameAr = "تقارير KPI", EvidenceNameEn = "KPI reports", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.2 / 9.1" },
            new() { Id = EvidenceItemId(16), DomainId = DomainId(5), EvidenceCode = "A05-E02", SequenceInDomain = 2, EvidenceNameAr = "تحليل الأداء", EvidenceNameEn = "Performance analysis", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.2 / 9.1" },
            new() { Id = EvidenceItemId(17), DomainId = DomainId(5), EvidenceCode = "A05-E03", SequenceInDomain = 3, EvidenceNameAr = "خطط التحسين", EvidenceNameEn = "Improvement plans", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.2 / 9.1" },

            new() { Id = EvidenceItemId(18), DomainId = DomainId(6), EvidenceCode = "A06-E01", SequenceInDomain = 1, EvidenceNameAr = "تقرير SWOT", EvidenceNameEn = "SWOT report", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1" },
            new() { Id = EvidenceItemId(19), DomainId = DomainId(6), EvidenceCode = "A06-E02", SequenceInDomain = 2, EvidenceNameAr = "محاضر الاجتماعات", EvidenceNameEn = "Meeting minutes", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1" },

            new() { Id = EvidenceItemId(20), DomainId = DomainId(7), EvidenceCode = "A07-E01", SequenceInDomain = 1, EvidenceNameAr = "سجل المخاطر", EvidenceNameEn = "Risk register", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1" },
            new() { Id = EvidenceItemId(21), DomainId = DomainId(7), EvidenceCode = "A07-E02", SequenceInDomain = 2, EvidenceNameAr = "خطة المعالجة", EvidenceNameEn = "Risk treatment plan", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1" },
            new() { Id = EvidenceItemId(22), DomainId = DomainId(7), EvidenceCode = "A07-E03", SequenceInDomain = 3, EvidenceNameAr = "تقارير المراجعة", EvidenceNameEn = "Review reports", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1" },

            new() { Id = EvidenceItemId(23), DomainId = DomainId(8), EvidenceCode = "A08-E01", SequenceInDomain = 1, EvidenceNameAr = "خطة تدريب", EvidenceNameEn = "Training plan", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.2 / 7.3" },
            new() { Id = EvidenceItemId(24), DomainId = DomainId(8), EvidenceCode = "A08-E02", SequenceInDomain = 2, EvidenceNameAr = "سجلات حضور", EvidenceNameEn = "Attendance records", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.2 / 7.3" },
            new() { Id = EvidenceItemId(25), DomainId = DomainId(8), EvidenceCode = "A08-E03", SequenceInDomain = 3, EvidenceNameAr = "تقارير التقييم", EvidenceNameEn = "Evaluation reports", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.2 / 7.3" },

            new() { Id = EvidenceItemId(26), DomainId = DomainId(9), EvidenceCode = "A09-E01", SequenceInDomain = 1, EvidenceNameAr = "نماذج الشكاوى", EvidenceNameEn = "Complaint forms", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3" },
            new() { Id = EvidenceItemId(27), DomainId = DomainId(9), EvidenceCode = "A09-E02", SequenceInDomain = 2, EvidenceNameAr = "تقارير التحليل", EvidenceNameEn = "Analysis reports", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3" },
            new() { Id = EvidenceItemId(28), DomainId = DomainId(9), EvidenceCode = "A09-E03", SequenceInDomain = 3, EvidenceNameAr = "استبانات الرضا", EvidenceNameEn = "Satisfaction surveys", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3" },

            new() { Id = EvidenceItemId(29), DomainId = DomainId(10), EvidenceCode = "H01-E01", SequenceInDomain = 1, EvidenceNameAr = "سياسات", EvidenceNameEn = "Safety policies", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5" },
            new() { Id = EvidenceItemId(30), DomainId = DomainId(10), EvidenceCode = "H01-E02", SequenceInDomain = 2, EvidenceNameAr = "تقارير التفتيش", EvidenceNameEn = "Inspection reports", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5" },

            new() { Id = EvidenceItemId(31), DomainId = DomainId(11), EvidenceCode = "H02-E01", SequenceInDomain = 1, EvidenceNameAr = "سجلات التعقيم", EvidenceNameEn = "Sterilization logs", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5" },
            new() { Id = EvidenceItemId(32), DomainId = DomainId(11), EvidenceCode = "H02-E02", SequenceInDomain = 2, EvidenceNameAr = "سجلات التدريب", EvidenceNameEn = "Training records", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5" },

            new() { Id = EvidenceItemId(33), DomainId = DomainId(12), EvidenceCode = "H03-E01", SequenceInDomain = 1, EvidenceNameAr = "خطة الطوارئ", EvidenceNameEn = "Emergency plan", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5" },
            new() { Id = EvidenceItemId(34), DomainId = DomainId(12), EvidenceCode = "H03-E02", SequenceInDomain = 2, EvidenceNameAr = "سجلات التدريب", EvidenceNameEn = "Drill/training records", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5" },

            new() { Id = EvidenceItemId(35), DomainId = DomainId(13), EvidenceCode = "H04-E01", SequenceInDomain = 1, EvidenceNameAr = "سجلات التخلص", EvidenceNameEn = "Disposal manifests/records", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5" },
            new() { Id = EvidenceItemId(36), DomainId = DomainId(13), EvidenceCode = "H04-E02", SequenceInDomain = 2, EvidenceNameAr = "تقارير التفتيش", EvidenceNameEn = "Inspection reports", IsoClauseHint = "Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5" }
        };

        public static List<InstitutionalQuestionRequiredEvidence> CreateQuestionRequiredEvidenceLinks(
            IEnumerable<InstitutionalChecklistQuestion> questions,
            IEnumerable<InstitutionalRequiredEvidenceItem> evidenceItems)
        {
            var links = new List<InstitutionalQuestionRequiredEvidence>();
            var evByDomain = evidenceItems.GroupBy(e => e.DomainId).ToDictionary(g => g.Key, g => g.OrderBy(e => e.SequenceInDomain).ToList());
            foreach (var q in questions)
            {
                if (!evByDomain.TryGetValue(q.DomainId, out var domainEvs)) continue;
                foreach (var ev in domainEvs)
                {
                    links.Add(new InstitutionalQuestionRequiredEvidence
                    {
                        Id = Guid.NewGuid(),
                        QuestionId = q.Id,
                        RequiredEvidenceItemId = ev.Id,
                        DisplayOrder = ev.SequenceInDomain
                    });
                }
            }
            return links;
        }

        public static List<InstitutionalHistoricalRecord> CreateHistoricalRecords() => new()
        {
            new() { Id = HistoricalId(1), RecordCode = "TOP-0563", UnitCode = "HEALTH_CENTER", DocumentTitleAr = "ملف التدقيق الداخلي الممسوح للمركز الصحي (4 صفحات)", DocumentTitleEn = "Scanned Signed Health Center Internal Audit Packet (4 pages)", RecordDate = "2026-05-11", FormCode = "ZU/QP02F004 + ZU/QP02F003 + Improvement Plan", Classification = "HistoricalPhysicalScan", SignoffGapSummaryAr = "الصفحة 2 موقعة من المدقق وممثل الجهة بتاريخ 11/5/2026 مع بقاء خانة رئيس الفريق فارغة تماماً؛ الصفحة 3 موقعة وبها 5 ملاحظات بخط اليد رغم تسجيل لا يوجد في الصفحة 1.", SignoffGapSummaryEn = "Page 2 signed by Auditor and Entity Representative (2026-05-11) while Team Lead signature cell is BLANK; Page 3 contains 5 critical handwritten gap notes despite NC=0 on Page 1.", HandwrittenNotesSummaryAr = "صف 12 (A07): خطة قديمة 2022 | صف 13 (A08/H02): تدريب الكادر الطبي / أدلة | صف 15 (H03): اعتمادها من قبل المركز الصحي بكتاب رسمي | صف 18 (H04): بروتوكولات يجب ان تكون رسمية معتمدة ختم توقيع + نماذج التخلص من النفايات حديثة | صفوف 19-22 (A09/H01/H02): نظام جرد/سجل للأدوية صيدلية + أجهزة طبية + شكاوى/استبانات.", LinkedDomainCodes = "A07,A08,A09,H01,H02,H03,H04", EvidenceWeight = "HistoricalBaselineOnly", SourceArchivePath = @"secrete\تدقيق داخلي وخارجي2026\تقارير 2026\المركز الصحي\المركز الصحي.pdf" },
            new() { Id = HistoricalId(2), RecordCode = "TOP-0564", UnitCode = "HEALTH_CENTER", DocumentTitleAr = "تقرير المركز الصحي (نسخة الوورد التاريخية)", DocumentTitleEn = "Historical Health Center Audit Report (DOCX)", RecordDate = "2026-05-11", FormCode = "ZU/QP02F004 Rev 01", Classification = "HistoricalReportDraft", SignoffGapSummaryAr = "توقيع رئيس الفريق فارغ في النسخة الممسوحة TOP-0563؛ يسجل NC=0 (التزام تام) مع 3 توصيات دون تتبع فجوات الصفحة 3.", SignoffGapSummaryEn = "Team Lead signature blank in corresponding physical scan TOP-0563; reports NC=0 and Full Compliance with 3 recommendations omitting handwritten checklist gaps.", HandwrittenNotesSummaryAr = "3 توصيات فقط (الاستبيان الإلكتروني، الدليل الصحي الإلكتروني والتحويلات، حوافز الكادر والبحث الطبي).", LinkedDomainCodes = "A05,A09", EvidenceWeight = "HistoricalBaselineOnly", SourceArchivePath = @"secrete\تدقيق داخلي وخارجي2026\تقارير 2026\المركز الصحي\تقرير المركز الصحي.docx" },
            new() { Id = HistoricalId(3), RecordCode = "TOP-0585", UnitCode = "HEALTH_CENTER", DocumentTitleAr = "الخطة التحسينية للمركز الصحي", DocumentTitleEn = "Health Center Historical Improvement Plan", RecordDate = "2026-05-11", FormCode = "Improvement Plan Matrix", Classification = "HistoricalImprovementPlan", SignoffGapSummaryAr = "يغطي توصيتي TOP-0564 #1 و #2 فقط بدون سجلات إغلاق أو تحقق؛ الصفوف 3-6 فارغة والتوصية #3 غير مدرجة.", SignoffGapSummaryEn = "Captures only TOP-0564 recommendations #1-#2 with zero closure verification artifacts; rows 3-6 blank.", HandwrittenNotesSummaryAr = "خطة تحسين مقترحة من دورتين فقط دون إثبات تنفيذ فعلي.", LinkedDomainCodes = "A05,A09", EvidenceWeight = "HistoricalBaselineOnly", SourceArchivePath = @"secrete\تدقيق داخلي وخارجي2026\تقارير 2026\المركز الصحي\الخطة التحسينية للمركز الصحي.docx" },
            new() { Id = HistoricalId(4), RecordCode = "TOP-1556", UnitCode = "HEALTH_CENTER", DocumentTitleAr = "آلية الخدمات الصحية وذوي الاحتياجات (مسودة غير موقعة)", DocumentTitleEn = "Health Services & Special Needs SOP Draft (Unsigned)", RecordDate = "2026-03-15", FormCode = "ZU/QP 75 Rev 00", Classification = "UnsignedDraftSOP", SignoffGapSummaryAr = "البند 7 (الاعتماد) فارغ وغير موقع؛ لا يصلح كدليل معياري معتمد قبل التوقيع والاعتماد.", SignoffGapSummaryEn = "Clause 7 approval block is blank/unsigned; cannot serve as approved normative evidence until ratified.", HandwrittenNotesSummaryAr = "وثيقة مسودة تحدد نطاق العيادات ورعاية الطلبة ومؤشرات الأداء.", LinkedDomainCodes = "A03,H01", EvidenceWeight = "HistoricalBaselineOnly", SourceArchivePath = @"secrete\الية الخدمات الصحية وذوي الاحتياجات.docx" },
            new() { Id = HistoricalId(5), RecordCode = "TOP-0365", UnitCode = "HEALTH_CENTER", DocumentTitleAr = "الخطة السنوية للتدقيق الداخلي لعام 2025-2026", DocumentTitleEn = "Annual Internal Audit Programme 2025-2026", RecordDate = "2026-04-16", FormCode = "ZU/QP02F002", Classification = "HistoricalAnnualProgramme", SignoffGapSummaryAr = "مرجع تاريخي معتمد لدورة 2025/2026 فقط (ديوان الرئاسة #5006، ص 4 صف 9: 4–11/5/2026) — لا يغني عن التفويض الحالي لدورة 2026/2027 أو الدورات اللاحقة.", SignoffGapSummaryEn = "Approved HISTORICAL 2025/2026 annual audit schedule (Presidency Diwan #5006, p. 4 row 9: May 4-11, 2026) — historical reference only, not a current 2026/2027 cycle authorization.", HandwrittenNotesSummaryAr = "يُحفظ كمرجع برنامج التدقيق لعام 2025/2026 ويمنع إعادة استخدامه كقرار تفويض حالي.", LinkedDomainCodes = "A01,A03,A04,A05,A06,A07,A08,A09,H01,H02,H03,H04", EvidenceWeight = "HistoricalBaselineOnly", SourceArchivePath = @"secrete\تدقيق داخلي وخارجي2026\تقارير 2026\الخطة السنوية للتدقيق الداخلي لعام 2025-2026.pdf" },
            new() { Id = HistoricalId(6), RecordCode = "TOP-0367", UnitCode = "HEALTH_CENTER", DocumentTitleAr = "تقرير التدقيق الداخلي الشامل لجامعة الزرقاء 2025-2026", DocumentTitleEn = "University-Wide Comprehensive Internal Audit Report 2025-2026", RecordDate = "2026-05-17", FormCode = "Management Review Report", Classification = "UniversityHistoricalReport", SignoffGapSummaryAr = "تقرير مجمّع على مستوى الجامعة (5–17/5/2026، ص 8 موقعة)؛ يوثق ملاحظات مؤسسية عامة وفترات متابعة CAPA.", SignoffGapSummaryEn = "Signed university-wide summary report (2026-05-05 to 2026-05-17); establishes university-wide findings and CAPA cadence.", HandwrittenNotesSummaryAr = "يؤكد الحاجة لمعالجة ضبط الوثائق والمخاطر والتدريب والاستبانات مؤسسياً.", LinkedDomainCodes = "A03,A04,A07,A08,A09", EvidenceWeight = "HistoricalBaselineOnly", SourceArchivePath = @"secrete\تدقيق داخلي وخارجي2026\تقارير 2026\تقرير التدقيق الداخلي الشامل لجامعة الزرقاء 20252026.pdf" },
            new() { Id = HistoricalId(7), RecordCode = "TOP-0876", UnitCode = "HEALTH_CENTER", DocumentTitleAr = "قائمة فحص المركز الصحي القديمة (نسخة متقادمة)", DocumentTitleEn = "Obsolete Legacy Health Center Checklist (Corona Era)", RecordDate = "Historical", FormCode = "ZU/QP02F003 Rev 00", Classification = "ObsoleteTemplate", SignoffGapSummaryAr = "نموذج متقادم فارغ من حقبة كورونا يجب أرشفته ضمن ضبط الوثائق (A03-Q02).", SignoffGapSummaryEn = "Obsolete blank Corona-era form requiring retirement under document version control (A03-Q02).", HandwrittenNotesSummaryAr = "نموذج متقادم غير مطابق لكتاب التعليمات المعتمد.", LinkedDomainCodes = "A03,H01", EvidenceWeight = "HistoricalBaselineOnly", SourceArchivePath = @"secrete\المركز الصحي.xls" }
        };
    }
}

