using System;
using System.Collections.Generic;

namespace ZU.IsoSystem.Api.Services.Compliance
{
    public sealed record V2EntityProfileDescriptor(
        string UnitCode,
        string NameAr,
        string NameEn,
        string CategoryAr,
        string CategoryEn,
        string WorkflowFocusAr,
        string WorkflowFocusEn,
        int SharedDomainsCount,
        int UnitSpecificDomainsCount,
        int ExpectedTotalDomains,
        int ExpectedTotalQuestions,
        int ExpectedTotalEvidenceItems,
        string UxActivationStatus,
        int SourcePagePdf);

    /// <summary>
    /// Authoritative V2 registry of the 8 approved university entity profiles sourced from
    /// docs/v2/V2_CATALOGUE_SOURCE_REGISTER.md and supervisor direction.
    /// </summary>
    public static class V2EntityExperienceRegistry
    {
        public static IReadOnlyList<V2EntityProfileDescriptor> All { get; } = new List<V2EntityProfileDescriptor>
        {
            new(
                UnitCode: "HEALTH_CENTER",
                NameAr: "المركز الصحي",
                NameEn: "Health Center",
                CategoryAr: "الرعاية الصحية الجامعية",
                CategoryEn: "Clinical & Campus Care",
                WorkflowFocusAr: "سلامة الملفات الطبية، مكافحة العدوى، جاهزية العيادات وسلاسل الإمداد الدوائي.",
                WorkflowFocusEn: "Medical record governance, infection control, clinical readiness, and pharmacy supply.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 4,
                ExpectedTotalDomains: 13,
                ExpectedTotalQuestions: 31,
                ExpectedTotalEvidenceItems: 36,
                UxActivationStatus: "ACTIVE_V1_AND_V2",
                SourcePagePdf: 5),
            new(
                UnitCode: "COLLEGES",
                NameAr: "الكليات",
                NameEn: "Colleges & Academic Faculties",
                CategoryAr: "الكليات الأكاديمية",
                CategoryEn: "Academic Faculties",
                WorkflowFocusAr: "التعليم والتعلم، توصيف البرامج والمساقات، الإرشاد الأكاديمي وتقييم المخرجات.",
                WorkflowFocusEn: "Teaching & learning, program/course specifications, academic advising, and outcome assessment.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 4,
                ExpectedTotalDomains: 13,
                ExpectedTotalQuestions: 32,
                ExpectedTotalEvidenceItems: 36,
                UxActivationStatus: "REQUIRED_PER_SUPERVISOR_DIRECTION",
                SourcePagePdf: 4),
            new(
                UnitCode: "LIBRARY",
                NameAr: "المكتبة المركزية",
                NameEn: "Central Library",
                CategoryAr: "مصادر التعلم والمعلومات",
                CategoryEn: "Academic Information Support",
                WorkflowFocusAr: "المصادر الإلكترونية، الإعارة والفهرسة، البيئة الدراسية وقياس رضا المستفيدين.",
                WorkflowFocusEn: "Electronic resources, circulation & cataloging, study environment, and beneficiary satisfaction.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 4,
                ExpectedTotalDomains: 13,
                ExpectedTotalQuestions: 31,
                ExpectedTotalEvidenceItems: 35,
                UxActivationStatus: "ACTIVE_V2",
                SourcePagePdf: 4),
            new(
                UnitCode: "COMPUTER_CENTER",
                NameAr: "مركز الحاسوب",
                NameEn: "Computer Center",
                CategoryAr: "البنية التحتية الرقمية",
                CategoryEn: "Digital Infrastructure & IT",
                WorkflowFocusAr: "استمرارية الأنظمة، أمن المعلومات، النسخ الاحتياطي والدعم الفني الجامعي.",
                WorkflowFocusEn: "System continuity, information security, backup governance, and campus IT support.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 3,
                ExpectedTotalDomains: 12,
                ExpectedTotalQuestions: 30,
                ExpectedTotalEvidenceItems: 34,
                UxActivationStatus: "ACTIVE_V2",
                SourcePagePdf: 4),
            new(
                UnitCode: "ADMISSIONS_REGISTRATION",
                NameAr: "القبول والتسجيل",
                NameEn: "Admissions & Registration",
                CategoryAr: "شؤون الطلبة والسجل الأكاديمي",
                CategoryEn: "Student Lifecycle & Records",
                WorkflowFocusAr: "دقة بيانات القبول، الجداول والانسحاب والإضافة، حفظ السجلات والتخرج.",
                WorkflowFocusEn: "Admission integrity, registration & add/drop accuracy, academic records, and graduation audits.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 4,
                ExpectedTotalDomains: 13,
                ExpectedTotalQuestions: 30,
                ExpectedTotalEvidenceItems: 36,
                UxActivationStatus: "ACTIVE_V2",
                SourcePagePdf: 5),
            new(
                UnitCode: "PROCUREMENT",
                NameAr: "المشتريات واللوازم",
                NameEn: "Procurement & Supplies",
                CategoryAr: "سلاسل التوريد والعطاءات",
                CategoryEn: "Tendering & Supply Governance",
                WorkflowFocusAr: "طرح العطاءات، تقييم الموردين، لجان الاستلام ومطابقة المواصفات.",
                WorkflowFocusEn: "Tendering governance, vendor evaluation, receiving committees, and specification compliance.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 4,
                ExpectedTotalDomains: 13,
                ExpectedTotalQuestions: 30,
                ExpectedTotalEvidenceItems: 36,
                UxActivationStatus: "ACTIVE_V2",
                SourcePagePdf: 5),
            new(
                UnitCode: "SCIENTIFIC_RESEARCH",
                NameAr: "البحث العلمي",
                NameEn: "Scientific Research Deanship",
                CategoryAr: "البحث العلمي والدراسات",
                CategoryEn: "Research & Grants Governance",
                WorkflowFocusAr: "تمويل الأبحاث، أخلاقيات البحث العلمي، النشر المفهرس وبراءات الاختراع.",
                WorkflowFocusEn: "Research funding, research ethics approval, indexed publications, and intellectual property.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 4,
                ExpectedTotalDomains: 13,
                ExpectedTotalQuestions: 29,
                ExpectedTotalEvidenceItems: 34,
                UxActivationStatus: "ACTIVE_V2",
                SourcePagePdf: 6),
            new(
                UnitCode: "PRESIDENCY_DIWAN",
                NameAr: "ديوان الرئاسة",
                NameEn: "Presidency Diwan",
                CategoryAr: "الحوكمة التنفيذية والمراسلات",
                CategoryEn: "Executive Governance & Archival",
                WorkflowFocusAr: "إدارة القرارات الرسمية، الصادر والوارد، الأرشفة المركزية ومتابعة التكليفات.",
                WorkflowFocusEn: "Official decrees, incoming/outgoing correspondence, central archiving, and directive tracking.",
                SharedDomainsCount: 9,
                UnitSpecificDomainsCount: 3,
                ExpectedTotalDomains: 12,
                ExpectedTotalQuestions: 27,
                ExpectedTotalEvidenceItems: 32,
                UxActivationStatus: "ACTIVE_V2",
                SourcePagePdf: 6)
        };

        private static readonly HashSet<string> KnownCodes = new(StringComparer.OrdinalIgnoreCase)
        {
            "HEALTH_CENTER",
            "COLLEGES",
            "LIBRARY",
            "COMPUTER_CENTER",
            "ADMISSIONS_REGISTRATION",
            "PROCUREMENT",
            "SCIENTIFIC_RESEARCH",
            "PRESIDENCY_DIWAN"
        };

        public static bool IsSupportedEntityCode(string? unitCode)
            => !string.IsNullOrWhiteSpace(unitCode) && KnownCodes.Contains(unitCode.Trim());
    }
}
