export type V2EntityCode =
  | 'HEALTH_CENTER'
  | 'COLLEGES'
  | 'LIBRARY'
  | 'COMPUTER_CENTER'
  | 'ADMISSIONS_REGISTRATION'
  | 'PROCUREMENT'
  | 'SCIENTIFIC_RESEARCH'
  | 'PRESIDENCY_DIWAN';

export interface EntityWorkflowStep {
  code: string;
  titleAr: string;
  titleEn: string;
  ownerAr: string;
  ownerEn: string;
}

export interface EntityExperienceConfig {
  unitCode: V2EntityCode;
  accentClass: string;
  badgeClass: string;
  defaultNameAr: string;
  defaultNameEn: string;
  workspaceSubtitleAr: string;
  workspaceSubtitleEn: string;
  governanceOwnerAr: string;
  governanceOwnerEn: string;
  evidenceFocusAr: string;
  evidenceFocusEn: string;
  reportSectionEmphasisAr: string;
  reportSectionEmphasisEn: string;
  specialNoticeAr?: string;
  specialNoticeEn?: string;
  workflowSteps: EntityWorkflowStep[];
}

export const V2_ENTITY_EXPERIENCES: Record<V2EntityCode, EntityExperienceConfig> = {
  HEALTH_CENTER: {
    unitCode: 'HEALTH_CENTER',
    accentClass: 'border-emerald-200 bg-emerald-50/40',
    badgeClass: 'bg-emerald-100 text-emerald-800 border-emerald-200',
    defaultNameAr: 'المركز الصحي',
    defaultNameEn: 'Health Center',
    workspaceSubtitleAr: 'بيئة التدقيق الطبي وسلامة العيادات والملفات الصحية',
    workspaceSubtitleEn: 'Clinical readiness, infection control & medical record governance',
    governanceOwnerAr: 'مدير المركز الصحي / ممثل المركز الصحي',
    governanceOwnerEn: 'Health Center Director / HC Representative',
    evidenceFocusAr: 'سجلات التعقيم ومكافحة العدوى، ملفات المرضى، صلاحية المستلزمات الدوائية وخطط الطوارئ.',
    evidenceFocusEn: 'Sterilization & infection-control logs, patient records, pharmaceutical expiry tracking, and emergency plans.',
    reportSectionEmphasisAr: 'سلامة البيئة السريرية والامتثال لمعايير الرعاية الصحية الجامعية.',
    reportSectionEmphasisEn: 'Clinical environment safety and university healthcare compliance.',
    workflowSteps: [
      { code: 'HC-1', titleAr: 'جرد الأدلة الطبية والسريرية', titleEn: 'Clinical Evidence Inventory', ownerAr: 'ممثل المركز الصحي', ownerEn: 'HC Representative' },
      { code: 'HC-2', titleAr: 'التحقق الأمني وفحص الصلاحية', titleEn: 'Security Scan & Validity Check', ownerAr: 'بوابة الفحص الموثوقة', ownerEn: 'Authoritative Scan Gateway' },
      { code: 'HC-3', titleAr: 'تقييم مجالات المركز (13 مجالاً)', titleEn: 'Evaluate 13 HC Domains', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'HC-4', titleAr: 'اعتماد التقرير الرسمي والإغلاق', titleEn: 'Finalize Official Report & Close', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  },
  COLLEGES: {
    unitCode: 'COLLEGES',
    accentClass: 'border-indigo-200 bg-indigo-50/40',
    badgeClass: 'bg-indigo-100 text-indigo-800 border-indigo-200',
    defaultNameAr: 'الكليات',
    defaultNameEn: 'Colleges & Academic Faculties',
    workspaceSubtitleAr: 'بيئة التدقيق الأكاديمي للبرامج الدراسية والإرشاد ومخرجات التعلم',
    workspaceSubtitleEn: 'Academic program delivery, advising & learning-outcome governance',
    governanceOwnerAr: 'عميد الكلية / منسق الجودة الأكاديمية',
    governanceOwnerEn: 'College Dean / Academic Quality Coordinator',
    evidenceFocusAr: 'توصيف البرامج والمساقات، محاضر مجالس الكلية والأقسام، خطط الإرشاد الأكاديمي وتقارير المخرجات.',
    evidenceFocusEn: 'Program & course specs, faculty/department council minutes, academic advising logs, and outcome reports.',
    reportSectionEmphasisAr: 'جودة التعليم والتعلم وتطابق خطط البرامج مع معايير ISO 21001:2025.',
    reportSectionEmphasisEn: 'Teaching & learning quality and program alignment with ISO 21001:2025.',
    specialNoticeAr: 'مفعّلة ضمن التطبيق المشترك بتجربة مستقلة لكل كلية وفق توجيه المشرف (13 مجالاً، 32 سؤالاً، 36 دليلاً).',
    specialNoticeEn: 'Activated inside shared React application with dedicated per-college workspace per supervisor direction (13 domains, 32 questions, 36 evidence items).',
    workflowSteps: [
      { code: 'COL-1', titleAr: 'تجميع توصيف البرامج والمساقات', titleEn: 'Program & Course Specs Collection', ownerAr: 'منسق الكلية', ownerEn: 'College Coordinator' },
      { code: 'COL-2', titleAr: 'مراجعة الإرشاد الأكاديمي ومخرجات التعلم', titleEn: 'Advising & Outcome Review', ownerAr: 'مجلس الكلية', ownerEn: 'College Council' },
      { code: 'COL-3', titleAr: 'تقييم مجالات الكليات (13 مجالاً / 32 سؤالاً)', titleEn: 'Evaluate 13 College Domains (32 Qs)', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'COL-4', titleAr: 'إصدار التقرير الأكاديمي المعتمد', titleEn: 'Issue Finalized Academic Report', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  },
  LIBRARY: {
    unitCode: 'LIBRARY',
    accentClass: 'border-amber-200 bg-amber-50/40',
    badgeClass: 'bg-amber-100 text-amber-800 border-amber-200',
    defaultNameAr: 'المكتبة المركزية',
    defaultNameEn: 'Central Library',
    workspaceSubtitleAr: 'بيئة تدقيق المصادر الإلكترونية والفهرسة وخدمات المستفيدين',
    workspaceSubtitleEn: 'Electronic resources, cataloging, circulation & beneficiary services',
    governanceOwnerAr: 'مدير المكتبة المركزية / منسق الجودة',
    governanceOwnerEn: 'Central Library Director / Quality Coordinator',
    evidenceFocusAr: 'اتفاقيات قواعد البيانات والاشتراكات، سجلات الإعارة والفهرسة، تقارير التحديث واستطلاعات المستفيدين.',
    evidenceFocusEn: 'Database subscriptions, circulation & cataloging logs, update reports, and beneficiary satisfaction surveys.',
    reportSectionEmphasisAr: 'إتاحة مصادر التعلم الرقمية والورقية وفاعلية خدمات الباحثين.',
    reportSectionEmphasisEn: 'Availability of digital/print learning resources and researcher support.',
    specialNoticeAr: 'ملاحظة أمانة المصدر: يتم الحفاظ حرفياً على تسميات الأدلة المكررة في LIB-03 و LIB-04 ("اشتراكات"، "تقارير التحديث") كما وردت في الدليل المعتمد.',
    specialNoticeEn: 'Source Fidelity Notice: Repeated evidence labels in LIB-03 and LIB-04 are preserved verbatim from the approved source PDF without silent alteration.',
    workflowSteps: [
      { code: 'LIB-1', titleAr: 'توثيق الاشتراكات وقواعد البيانات', titleEn: 'Subscriptions & Databases Evidence', ownerAr: 'فريق المكتبة', ownerEn: 'Library Team' },
      { code: 'LIB-2', titleAr: 'مراجعة الفهرسة والإعارة والبيئة الدراسية', titleEn: 'Cataloging & Study Space Check', ownerAr: 'أمين المكتبة', ownerEn: 'Chief Librarian' },
      { code: 'LIB-3', titleAr: 'تقييم مجالات المكتبة (13 مجالاً / 31 سؤالاً)', titleEn: 'Evaluate 13 Library Domains', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'LIB-4', titleAr: 'اعتماد التقرير وخطط التحسين', titleEn: 'Finalize Report & CAP', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  },
  COMPUTER_CENTER: {
    unitCode: 'COMPUTER_CENTER',
    accentClass: 'border-cyan-200 bg-cyan-50/40',
    badgeClass: 'bg-cyan-100 text-cyan-800 border-cyan-200',
    defaultNameAr: 'مركز الحاسوب',
    defaultNameEn: 'Computer Center',
    workspaceSubtitleAr: 'بيئة تدقيق البنية التحتية الرقمية والأمن السيبراني والنسخ الاحتياطي',
    workspaceSubtitleEn: 'Campus IT infrastructure, cybersecurity & backup continuity',
    governanceOwnerAr: 'مدير مركز الحاسوب / مسؤول أمن المعلومات',
    governanceOwnerEn: 'Computer Center Director / InfoSec Lead',
    evidenceFocusAr: 'سجلات النسخ الاحتياطي واختبارات الاستعادة، سياسات أمن المعلومات، تقارير الأعطال وزمن الاستجابة.',
    evidenceFocusEn: 'Backup & restore test logs, information security policies, incident logs, and SLA response metrics.',
    reportSectionEmphasisAr: 'استمرارية الأعمال الرقمية وحماية الأصول المعلوماتية للجامعة.',
    reportSectionEmphasisEn: 'Digital business continuity and protection of university information assets.',
    workflowSteps: [
      { code: 'CC-1', titleAr: 'توثيق خطط الاستمرارية والنسخ الاحتياطي', titleEn: 'Backup & Continuity Evidence', ownerAr: 'مهندس النظم', ownerEn: 'Systems Engineer' },
      { code: 'CC-2', titleAr: 'التحقق من ضوابط أمن المعلومات والدعم الفني', titleEn: 'InfoSec & Helpdesk Verification', ownerAr: 'أمن المعلومات', ownerEn: 'InfoSec Officer' },
      { code: 'CC-3', titleAr: 'تقييم مجالات المركز (12 مجالاً / 30 سؤالاً)', titleEn: 'Evaluate 12 IT Domains', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'CC-4', titleAr: 'إغلاق التدقيق وتوصيات البنية التحتية', titleEn: 'Close Audit & Infrastructure CAP', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  },
  ADMISSIONS_REGISTRATION: {
    unitCode: 'ADMISSIONS_REGISTRATION',
    accentClass: 'border-blue-200 bg-blue-50/40',
    badgeClass: 'bg-blue-100 text-blue-800 border-blue-200',
    defaultNameAr: 'القبول والتسجيل',
    defaultNameEn: 'Admissions & Registration',
    workspaceSubtitleAr: 'بيئة تدقيق سياسات القبول ودقة السجل الأكاديمي والتخرج',
    workspaceSubtitleEn: 'Admissions integrity, student registration & graduation record audits',
    governanceOwnerAr: 'مدير القبول والتسجيل / مسجل الكليات',
    governanceOwnerEn: 'Admissions & Registration Director',
    evidenceFocusAr: 'تعليمات القبول والمعادلات، سجلات السحب والإضافة، محاضر تدقيق الخريجين وأمن السجلات الأكاديمية.',
    evidenceFocusEn: 'Admission & equivalency rules, add/drop audit trails, graduation verification minutes, and transcript security.',
    reportSectionEmphasisAr: 'نزاهة القبول ودقة الوثائق الأكاديمية وسرعة إنجاز معاملات الطلبة.',
    reportSectionEmphasisEn: 'Admissions integrity, academic credential accuracy, and student service SLAs.',
    workflowSteps: [
      { code: 'ADM-1', titleAr: 'تجميع تعليمات القبول والمعادلات', titleEn: 'Admissions & Equivalency Rules', ownerAr: 'وحدة القبول', ownerEn: 'Admissions Unit' },
      { code: 'ADM-2', titleAr: 'تدقيق السجل الأكاديمي وملفات التخرج', titleEn: 'Academic Records & Graduation Audit', ownerAr: 'وحدة التسجيل', ownerEn: 'Registration Unit' },
      { code: 'ADM-3', titleAr: 'تقييم المجالات (13 مجالاً / 30 سؤالاً)', titleEn: 'Evaluate 13 Domains (30 Qs)', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'ADM-4', titleAr: 'اعتماد التقرير الرسمي', titleEn: 'Finalize Official Report', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  },
  PROCUREMENT: {
    unitCode: 'PROCUREMENT',
    accentClass: 'border-orange-200 bg-orange-50/40',
    badgeClass: 'bg-orange-100 text-orange-800 border-orange-200',
    defaultNameAr: 'المشتريات واللوازم',
    defaultNameEn: 'Procurement & Supplies',
    workspaceSubtitleAr: 'بيئة تدقيق العطاءات وتقييم الموردين ولجان الاستلام والمستودعات',
    workspaceSubtitleEn: 'Tendering governance, vendor evaluation & receiving committee compliance',
    governanceOwnerAr: 'مدير دائرة اللوازم والمشتريات',
    governanceOwnerEn: 'Procurement & Supplies Director',
    evidenceFocusAr: 'وثائق طرح العطاءات، نماذج تقييم الموردين، محاضر لجان الاستلام والفحص وجرد المستودعات.',
    evidenceFocusEn: 'Tender documentation, vendor evaluation forms, receiving/inspection committee minutes, and warehouse inventories.',
    reportSectionEmphasisAr: 'الشفافية في التوريد ومطابقة المواصفات وحوكمة الموردين.',
    reportSectionEmphasisEn: 'Procurement transparency, specification compliance, and vendor governance.',
    workflowSteps: [
      { code: 'PRC-1', titleAr: 'توثيق ملفات العطاءات وتقييم الموردين', titleEn: 'Tenders & Vendor Evaluation Files', ownerAr: 'قسم المشتريات', ownerEn: 'Procurement Section' },
      { code: 'PRC-2', titleAr: 'مراجعة محاضر الاستلام والمستودعات', titleEn: 'Receiving & Warehouse Review', ownerAr: 'لجنة الاستلام', ownerEn: 'Receiving Committee' },
      { code: 'PRC-3', titleAr: 'تقييم المجالات (13 مجالاً / 30 سؤالاً)', titleEn: 'Evaluate 13 Domains (30 Qs)', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'PRC-4', titleAr: 'إغلاق التدقيق ومتابعة التوريد', titleEn: 'Close Audit & Supply CAP', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  },
  SCIENTIFIC_RESEARCH: {
    unitCode: 'SCIENTIFIC_RESEARCH',
    accentClass: 'border-purple-200 bg-purple-50/40',
    badgeClass: 'bg-purple-100 text-purple-800 border-purple-200',
    defaultNameAr: 'البحث العلمي',
    defaultNameEn: 'Scientific Research Deanship',
    workspaceSubtitleAr: 'بيئة تدقيق تمويل الأبحاث وأخلاقيات البحث والنشر العلمي',
    workspaceSubtitleEn: 'Research grants, ethics review & indexed scholarly output governance',
    governanceOwnerAr: 'عميد البحث العلمي / منسق الأبحاث',
    governanceOwnerEn: 'Dean of Scientific Research',
    evidenceFocusAr: 'قرارات دعم المشاريع البحثية، موافقات لجان الأخلاقيات، قوائم النشر المفهرس والمجلات العلمية.',
    evidenceFocusEn: 'Research grant approvals, ethics committee clearances, indexed publication rosters, and journal governance.',
    reportSectionEmphasisAr: 'حوكمة التمويل البحثي والالتزام بأخلاقيات البحث وجودة المخرجات.',
    reportSectionEmphasisEn: 'Research funding governance, ethics compliance, and output quality.',
    workflowSteps: [
      { code: 'RES-1', titleAr: 'حصر المشاريع البحثية وموافقات الأخلاقيات', titleEn: 'Research Grants & Ethics Clearances', ownerAr: 'عمادة البحث العلمي', ownerEn: 'Research Deanship' },
      { code: 'RES-2', titleAr: 'توثيق النشر المفهرس والدعم المالي', titleEn: 'Indexed Publications & Grant Tracking', ownerAr: 'وحدة النشر', ownerEn: 'Publication Unit' },
      { code: 'RES-3', titleAr: 'تقييم المجالات (13 مجالاً / 29 سؤالاً)', titleEn: 'Evaluate 13 Domains (29 Qs)', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'RES-4', titleAr: 'اعتماد التقرير الرسمي', titleEn: 'Finalize Official Report', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  },
  PRESIDENCY_DIWAN: {
    unitCode: 'PRESIDENCY_DIWAN',
    accentClass: 'border-slate-300 bg-slate-50/60',
    badgeClass: 'bg-slate-200 text-slate-800 border-slate-300',
    defaultNameAr: 'ديوان الرئاسة',
    defaultNameEn: 'Presidency Diwan',
    workspaceSubtitleAr: 'بيئة تدقيق القرارات التنفيذية والصادر والوارد والأرشفة المركزية',
    workspaceSubtitleEn: 'Executive decisions, official correspondence & central archival governance',
    governanceOwnerAr: 'مدير ديوان الرئاسة',
    governanceOwnerEn: 'Presidency Diwan Director',
    evidenceFocusAr: 'سجلات الصادر والوارد، متابعة تنفيذ القرارات الرسمية، سياسات التصنيف والأرشفة الإلكترونية.',
    evidenceFocusEn: 'Incoming/outgoing registers, official directive follow-up logs, classification rules, and central digital archives.',
    reportSectionEmphasisAr: 'انضباط التوثيق التنفيذي وسرعة تداول القرارات وحفظ السجلات الرسمية.',
    reportSectionEmphasisEn: 'Executive documentation discipline, directive tracking, and archival integrity.',
    workflowSteps: [
      { code: 'DIW-1', titleAr: 'تدقيق سجلات الصادر والوارد والأرشفة', titleEn: 'Correspondence & Archive Registers', ownerAr: 'وحدة الأرشيف', ownerEn: 'Central Archive' },
      { code: 'DIW-2', titleAr: 'متابعة تنفيذ التكليفات والقرارات', titleEn: 'Directive Follow-Up Verification', ownerAr: 'مدير الديوان', ownerEn: 'Diwan Director' },
      { code: 'DIW-3', titleAr: 'تقييم المجالات (12 مجالاً / 27 سؤالاً)', titleEn: 'Evaluate 12 Domains (27 Qs)', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' },
      { code: 'DIW-4', titleAr: 'اعتماد التقرير النهائي', titleEn: 'Finalize Official Report', ownerAr: 'مدير الجودة', ownerEn: 'Quality Manager' }
    ]
  }
};

export function resolveEntityExperienceCode(
  unitCode?: string | null,
  unitType?: string | null
): V2EntityCode | null {
  if (unitCode) {
    const normalized = unitCode.trim().toUpperCase();
    if (normalized in V2_ENTITY_EXPERIENCES) {
      return normalized as V2EntityCode;
    }
    if (normalized.startsWith('FAC_')) {
      return 'COLLEGES';
    }
  }
  if (unitType) {
    const t = unitType.trim().toLowerCase();
    if (t === 'faculty' || t === 'college') {
      return 'COLLEGES';
    }
  }
  return null;
}

export function isOperationalEntityUnit(
  unitCode?: string | null,
  unitType?: string | null
): boolean {
  return resolveEntityExperienceCode(unitCode, unitType) !== null;
}
