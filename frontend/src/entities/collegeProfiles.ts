export type CollegeClusterId =
  | 'humanities_sharia'
  | 'economics_law_media_arts'
  | 'medical_health'
  | 'science_it_engineering'
  | 'graduate_studies'
  | 'technical_college';

export interface CollegeProfileMetadata {
  unitCode: string;
  officialNameAr: string;
  officialNameEn: string;
  cluster: CollegeClusterId;
  clusterLabelAr: string;
  clusterLabelEn: string;
  deanTitleAr: string;
  deanTitleEn: string;
  academicFocusAr: string;
  academicFocusEn: string;
  evidenceEmphasisAr: string;
  evidenceEmphasisEn: string;
  accentBg: string;
  accentBorder: string;
  accentText: string;
}

export const OFFICIAL_ZU_COLLEGES: CollegeProfileMetadata[] = [
  {
    unitCode: 'FAC_SHARIA',
    officialNameAr: 'كلية الشريعة',
    officialNameEn: 'Faculty of Sharia',
    cluster: 'humanities_sharia',
    clusterLabelAr: 'الكليات الإنسانية والشرعية',
    clusterLabelEn: 'Sharia & Humanities',
    deanTitleAr: 'عميد كلية الشريعة / منسق الجودة',
    deanTitleEn: 'Dean of Sharia / Quality Coordinator',
    academicFocusAr: 'ضبط توصيف مساقات الفقه وأصوله وأصول الدين وتوثيق الخطط الدراسية والإرشاد الأكاديمي.',
    academicFocusEn: 'Course specs for Fiqh & Usul al-Din, study-plan governance, and academic advising.',
    evidenceEmphasisAr: 'محاضر مجالس الكلية والأقسام، توصيف المساقات، وسجلات الإرشاد الأكاديمي.',
    evidenceEmphasisEn: 'Faculty/department council minutes, course specs, and advising logs.',
    accentBg: 'bg-emerald-50/50',
    accentBorder: 'border-emerald-200',
    accentText: 'text-emerald-900'
  },
  {
    unitCode: 'FAC_ARTS',
    officialNameAr: 'كلية الآداب',
    officialNameEn: 'Faculty of Arts',
    cluster: 'humanities_sharia',
    clusterLabelAr: 'الكليات الإنسانية والشرعية',
    clusterLabelEn: 'Sharia & Humanities',
    deanTitleAr: 'عميد كلية الآداب / منسق الجودة',
    deanTitleEn: 'Dean of Arts / Quality Coordinator',
    academicFocusAr: 'حوكمة برامج اللغات والترجمة والتاريخ، وتكامل مخرجات التعلم مع متطلبات ISO 21001:2025.',
    academicFocusEn: 'Languages, translation, and history program quality and learning-outcome alignment.',
    evidenceEmphasisAr: 'خطط البرامج الأكاديمية، ملفات المساقات، وتقارير قياس المخرجات.',
    evidenceEmphasisEn: 'Program plans, course portfolios, and outcome assessment reports.',
    accentBg: 'bg-emerald-50/50',
    accentBorder: 'border-emerald-200',
    accentText: 'text-emerald-900'
  },
  {
    unitCode: 'FAC_ECON_ADMIN',
    officialNameAr: 'كلية الاقتصاد والعلوم الإدارية',
    officialNameEn: 'Faculty of Economics and Administrative Sciences',
    cluster: 'economics_law_media_arts',
    clusterLabelAr: 'الأعمال والقانون والإعلام والفنون',
    clusterLabelEn: 'Business, Law, Media & Arts',
    deanTitleAr: 'عميد كلية الاقتصاد والعلوم الإدارية / منسق الجودة',
    deanTitleEn: 'Dean of Economics & Admin / Quality Coordinator',
    academicFocusAr: 'جودة البرامج الإدارية والمالية والمحاسبية وتوثيق التقييم المؤسسي ومراجعات الأداء.',
    academicFocusEn: 'Business, finance, and accounting program quality and institutional performance reviews.',
    evidenceEmphasisAr: 'تقارير التقييم الذاتي، توصيف البرامج، وسجلات متابعة الخريجين.',
    evidenceEmphasisEn: 'Self-evaluation reports, program specs, and alumni tracking records.',
    accentBg: 'bg-sky-50/50',
    accentBorder: 'border-sky-200',
    accentText: 'text-sky-900'
  },
  {
    unitCode: 'FAC_EDU',
    officialNameAr: 'كلية العلوم التربوية',
    officialNameEn: 'Faculty of Educational Sciences',
    cluster: 'humanities_sharia',
    clusterLabelAr: 'الكليات الإنسانية والشرعية',
    clusterLabelEn: 'Sharia & Humanities',
    deanTitleAr: 'عميد كلية العلوم التربوية / منسق الجودة',
    deanTitleEn: 'Dean of Educational Sciences / Quality Coordinator',
    academicFocusAr: 'ضمان جودة برامج إعداد المعلمين والتربية العملية ومواءمة الممارسات التربوية.',
    academicFocusEn: 'Teacher-preparation program quality, practicum governance, and pedagogical alignment.',
    evidenceEmphasisAr: 'سجلات التربية العملية، خطط التدريب الميداني، واستطلاعات الطلبة.',
    evidenceEmphasisEn: 'Practicum logs, field-training plans, and student feedback records.',
    accentBg: 'bg-emerald-50/50',
    accentBorder: 'border-emerald-200',
    accentText: 'text-emerald-900'
  },
  {
    unitCode: 'FAC_LAW',
    officialNameAr: 'كلية الحقوق',
    officialNameEn: 'Faculty of Law',
    cluster: 'economics_law_media_arts',
    clusterLabelAr: 'الأعمال والقانون والإعلام والفنون',
    clusterLabelEn: 'Business, Law, Media & Arts',
    deanTitleAr: 'عميد كلية الحقوق / منسق الجودة',
    deanTitleEn: 'Dean of Law / Quality Coordinator',
    academicFocusAr: 'انضباط الخطط الدراسية القانونية، التدريب العملي في المحكمة الصورية، وحوكمة القرارات الأكاديمية.',
    academicFocusEn: 'Legal curriculum governance, moot-court training documentation, and academic records.',
    evidenceEmphasisAr: 'محاضر لجان الجودة، ملفات المساقات القانونية، وسجلات الإرشاد.',
    evidenceEmphasisEn: 'Quality committee minutes, legal course files, and advising logs.',
    accentBg: 'bg-sky-50/50',
    accentBorder: 'border-sky-200',
    accentText: 'text-sky-900'
  },
  {
    unitCode: 'FAC_ARTS_DESIGN',
    officialNameAr: 'كلية الفنون والتصميم',
    officialNameEn: 'Faculty of Arts and Design',
    cluster: 'economics_law_media_arts',
    clusterLabelAr: 'الأعمال والقانون والإعلام والفنون',
    clusterLabelEn: 'Business, Law, Media & Arts',
    deanTitleAr: 'عميد كلية الفنون والتصميم / منسق الجودة',
    deanTitleEn: 'Dean of Arts & Design / Quality Coordinator',
    academicFocusAr: 'حوكمة المراسم والمشاغل التصميمية ومشاريع التخرج ومعايير التقييم الإبداعي.',
    academicFocusEn: 'Studio & design workshop governance, graduation project rubrics, and creative assessment.',
    evidenceEmphasisAr: 'نماذج تقييم المشاريع، جاهزية المشاغل، وتوصيف المساقات العملية.',
    evidenceEmphasisEn: 'Project rubrics, studio readiness records, and practical course specs.',
    accentBg: 'bg-sky-50/50',
    accentBorder: 'border-sky-200',
    accentText: 'text-sky-900'
  },
  {
    unitCode: 'FAC_MEDIA',
    officialNameAr: 'كلية الإعلام',
    officialNameEn: 'Faculty of Media',
    cluster: 'economics_law_media_arts',
    clusterLabelAr: 'الأعمال والقانون والإعلام والفنون',
    clusterLabelEn: 'Business, Law, Media & Arts',
    deanTitleAr: 'عميد كلية الإعلام / منسق الجودة',
    deanTitleEn: 'Dean of Media / Quality Coordinator',
    academicFocusAr: 'إدارة جودة التدريب الإعلامي والاستوديوهات التعليمية وتقارير المخرجات المهنية.',
    academicFocusEn: 'Media training quality, instructional studio governance, and professional outcome tracking.',
    evidenceEmphasisAr: 'سجلات التدريب العملي، خطط الاستوديوهات، وملفات توصيف البرامج.',
    evidenceEmphasisEn: 'Practical training logs, studio schedules, and program specification files.',
    accentBg: 'bg-sky-50/50',
    accentBorder: 'border-sky-200',
    accentText: 'text-sky-900'
  },
  {
    unitCode: 'FAC_DENTISTRY',
    officialNameAr: 'كلية طب الأسنان',
    officialNameEn: 'Faculty of Dentistry',
    cluster: 'medical_health',
    clusterLabelAr: 'الكليات الطبية والصحية',
    clusterLabelEn: 'Medical & Health Sciences',
    deanTitleAr: 'عميد كلية طب الأسنان / منسق الجودة',
    deanTitleEn: 'Dean of Dentistry / Quality Coordinator',
    academicFocusAr: 'حوكمة التدريب السريري والمخبري في طب الأسنان، وضبط وثائق البرامج الأكاديمية وفق الكليات المعتمدة.',
    academicFocusEn: 'Dental academic & clinical-training governance aligned with the approved COLLEGES audit catalogue.',
    evidenceEmphasisAr: 'ملفات المساقات السريرية والأكاديمية، محاضر المجالس، وسجلات الإرشاد.',
    evidenceEmphasisEn: 'Academic & clinical course portfolios, council minutes, and advising logs.',
    accentBg: 'bg-rose-50/50',
    accentBorder: 'border-rose-200',
    accentText: 'text-rose-900'
  },
  {
    unitCode: 'FAC_PHARMACY',
    officialNameAr: 'كلية الصيدلة',
    officialNameEn: 'Faculty of Pharmacy',
    cluster: 'medical_health',
    clusterLabelAr: 'الكليات الطبية والصحية',
    clusterLabelEn: 'Medical & Health Sciences',
    deanTitleAr: 'عميد كلية الصيدلة / منسق الجودة',
    deanTitleEn: 'Dean of Pharmacy / Quality Coordinator',
    academicFocusAr: 'جودة التعليم الصيدلاني والمختبرات التعليمية وتدريب الصيدلة السريرية ومخرجات التعلم.',
    academicFocusEn: 'Pharmaceutical education quality, instructional labs, and learning-outcome governance.',
    evidenceEmphasisAr: 'توصيف البرامج والمساقات، سجلات المختبرات التعليمية، وتقارير التدريب.',
    evidenceEmphasisEn: 'Program/course specs, instructional lab records, and training reports.',
    accentBg: 'bg-rose-50/50',
    accentBorder: 'border-rose-200',
    accentText: 'text-rose-900'
  },
  {
    unitCode: 'FAC_NURSING',
    officialNameAr: 'كلية التمريض',
    officialNameEn: 'Faculty of Nursing',
    cluster: 'medical_health',
    clusterLabelAr: 'الكليات الطبية والصحية',
    clusterLabelEn: 'Medical & Health Sciences',
    deanTitleAr: 'عميد كلية التمريض / منسق الجودة',
    deanTitleEn: 'Dean of Nursing / Quality Coordinator',
    academicFocusAr: 'حوكمة التعليم التمريضي ومختبرات المحاكاة والتدريب الميداني ضمن نطاق الكليات المعتمد.',
    academicFocusEn: 'Nursing education quality, simulation-lab governance, and field-training documentation.',
    evidenceEmphasisAr: 'ملفات التدريب الميداني، توصيف المساقات، وسجلات الإرشاد الأكاديمي.',
    evidenceEmphasisEn: 'Field-training files, course specifications, and academic advising logs.',
    accentBg: 'bg-rose-50/50',
    accentBorder: 'border-rose-200',
    accentText: 'text-rose-900'
  },
  {
    unitCode: 'FAC_ALLIED_MEDICAL',
    officialNameAr: 'كلية العلوم الطبية المساندة',
    officialNameEn: 'Faculty of Allied Medical Sciences',
    cluster: 'medical_health',
    clusterLabelAr: 'الكليات الطبية والصحية',
    clusterLabelEn: 'Medical & Health Sciences',
    deanTitleAr: 'عميد العلوم الطبية المساندة / منسق الجودة',
    deanTitleEn: 'Dean of Allied Medical Sciences / Quality Coordinator',
    academicFocusAr: 'حوكمة برامج التحاليل الطبية والتغذية والأشعة والعلاج الطبيعي والسمع والنطق على مستوى الكلية.',
    academicFocusEn: 'College-level quality governance across allied health programs and instructional labs.',
    evidenceEmphasisAr: 'توصيف البرامج، محاضر مجالس الكلية، وتقارير التدريب العملي.',
    evidenceEmphasisEn: 'Program specifications, college council minutes, and practical training logs.',
    accentBg: 'bg-rose-50/50',
    accentBorder: 'border-rose-200',
    accentText: 'text-rose-900'
  },
  {
    unitCode: 'FAC_SCIENCE',
    officialNameAr: 'كلية العلوم',
    officialNameEn: 'Faculty of Science',
    cluster: 'science_it_engineering',
    clusterLabelAr: 'الكليات العلمية والتكنولوجية',
    clusterLabelEn: 'Science, IT & Engineering',
    deanTitleAr: 'عميد كلية العلوم / منسق الجودة',
    deanTitleEn: 'Dean of Science / Quality Coordinator',
    academicFocusAr: 'ضبط جودة برامج الرياضيات والفيزياء ومتطلبات الجامعة وتوثيق المختبرات العلمية.',
    academicFocusEn: 'Mathematics, physics, university-requirements governance, and science lab documentation.',
    evidenceEmphasisAr: 'ملفات المساقات الأساسية، سجلات المختبرات، وتقارير قياس المخرجات.',
    evidenceEmphasisEn: 'Core course files, lab records, and learning-outcome reports.',
    accentBg: 'bg-indigo-50/50',
    accentBorder: 'border-indigo-200',
    accentText: 'text-indigo-900'
  },
  {
    unitCode: 'FAC_IT',
    officialNameAr: 'كلية تكنولوجيا المعلومات',
    officialNameEn: 'Faculty of Information Technology',
    cluster: 'science_it_engineering',
    clusterLabelAr: 'الكليات العلمية والتكنولوجية',
    clusterLabelEn: 'Science, IT & Engineering',
    deanTitleAr: 'عميد كلية تكنولوجيا المعلومات / منسق الجودة',
    deanTitleEn: 'Dean of IT / Quality Coordinator',
    academicFocusAr: 'حوكمة برامج الحوسبة والذكاء الاصطناعي والأمن السيبراني وهندسة البرمجيات على مستوى الكلية.',
    academicFocusEn: 'College-level governance for computing, AI, cybersecurity, and software engineering programs.',
    evidenceEmphasisAr: 'توصيف المساقات التقنية، خطط المختبرات الحاسوبية، ومشاريع التخرج.',
    evidenceEmphasisEn: 'Technical course specs, computing lab plans, and capstone project records.',
    accentBg: 'bg-indigo-50/50',
    accentBorder: 'border-indigo-200',
    accentText: 'text-indigo-900'
  },
  {
    unitCode: 'FAC_TECH_ENG',
    officialNameAr: 'كلية الهندسة التكنولوجية',
    officialNameEn: 'Faculty of Technological Engineering',
    cluster: 'science_it_engineering',
    clusterLabelAr: 'الكليات العلمية والتكنولوجية',
    clusterLabelEn: 'Science, IT & Engineering',
    deanTitleAr: 'عميد كلية الهندسة التكنولوجية / منسق الجودة',
    deanTitleEn: 'Dean of Technological Engineering / Quality Coordinator',
    academicFocusAr: 'جودة البرامج الهندسية والمشاغل والمختبرات الهندسية ومواءمة مخرجات التعلم.',
    academicFocusEn: 'Engineering program quality, workshop/lab governance, and outcome assessment.',
    evidenceEmphasisAr: 'توصيف البرامج الهندسية، سجلات المختبرات، وتقارير التدريب الهندسي.',
    evidenceEmphasisEn: 'Engineering program specs, lab records, and engineering training logs.',
    accentBg: 'bg-indigo-50/50',
    accentBorder: 'border-indigo-200',
    accentText: 'text-indigo-900'
  },
  {
    unitCode: 'FAC_GRADUATE_STUDIES',
    officialNameAr: 'كلية الدراسات العليا',
    officialNameEn: 'Faculty of Graduate Studies',
    cluster: 'graduate_studies',
    clusterLabelAr: 'الدراسات العليا',
    clusterLabelEn: 'Graduate Studies',
    deanTitleAr: 'عميد الدراسات العليا / منسق الجودة',
    deanTitleEn: 'Dean of Graduate Studies / Quality Coordinator',
    academicFocusAr: 'حوكمة برامج الماجستير والدبلوم العالي، لجان المناقشة، وتعليمات الإشراف الأكاديمي.',
    academicFocusEn: 'Master & higher-diploma governance, thesis defense committees, and supervision policies.',
    evidenceEmphasisAr: 'محاضر مجالس الدراسات العليا، خطط الرسائل، وسجلات الإرشاد والاعتماد.',
    evidenceEmphasisEn: 'Graduate council minutes, thesis tracking, and supervision compliance logs.',
    accentBg: 'bg-purple-50/50',
    accentBorder: 'border-purple-200',
    accentText: 'text-purple-900'
  },
  {
    unitCode: 'FAC_TECHNICAL_COLLEGE',
    officialNameAr: 'الكلية التقنية',
    officialNameEn: 'Zarqa Technical College',
    cluster: 'technical_college',
    clusterLabelAr: 'التعليم التقني والتطبيقي',
    clusterLabelEn: 'Technical & Applied Education',
    deanTitleAr: 'عميد الكلية التقنية / منسق الجودة',
    deanTitleEn: 'Dean of Technical College / Quality Coordinator',
    academicFocusAr: 'حوكمة برامج الدبلوم المتوسط والتعليم التطبيقي والتدريب العملي الموجه لسوق العمل.',
    academicFocusEn: 'Intermediate-diploma governance, applied technical training, and industry readiness.',
    evidenceEmphasisAr: 'خطط التدريب التطبيقي، توصيف مساقات الدبلوم، وتقارير الجاهزية المخبرية.',
    evidenceEmphasisEn: 'Applied training plans, diploma course specs, and lab readiness reports.',
    accentBg: 'bg-amber-50/50',
    accentBorder: 'border-amber-200',
    accentText: 'text-amber-900'
  }
];

export const COLLEGE_PROFILE_BY_CODE: Record<string, CollegeProfileMetadata> =
  Object.fromEntries(OFFICIAL_ZU_COLLEGES.map((c) => [c.unitCode, c]));
