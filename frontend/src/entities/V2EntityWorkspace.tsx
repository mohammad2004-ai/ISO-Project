import { useEffect, useMemo, useState } from 'react';
import {
  Building2,
  CheckCircle2,
  AlertTriangle,
  FileCheck2,
  Layers,
  ShieldCheck,
  RefreshCw,
  Search,
  BookOpen,
  ClipboardCheck,
  FileText,
  Inbox,
  LayoutDashboard,
  ArrowLeft,
  BarChart3
} from 'lucide-react';
import {
  fetchV2EntityProfiles,
  fetchEntityRequirementsGuide,
  runV2CatalogueImportDryRun,
  runLegacyBackfillDryRun,
  fetchPolicies,
  listSubmissions,
  fetchV2Findings,
  fetchV2EvidenceOverview,
  fetchV2Reports
} from '../services/api';
import type {
  V2EntityProfileDescriptor,
  InstitutionalChecklistCatalogDto,
  V2CatalogueImportDryRunReport,
  AuditChecklistBackfillDryRunReport,
  OrganizationalUnit,
  AuditItem,
  PolicyDto,
  SubmissionRequestSummaryDto,
  V2CrossEntityFindingDto,
  V2CrossEntityEvidenceOverviewDto,
  V2CrossEntityReportItemDto
} from '../types/api';
import { V2_ENTITY_EXPERIENCES, resolveEntityExperienceCode, type V2EntityCode } from './entityExperiences';
import { OFFICIAL_ZU_COLLEGES, COLLEGE_PROFILE_BY_CODE, type CollegeClusterId } from './collegeProfiles';

interface V2EntityWorkspaceProps {
  lang: 'ar' | 'en';
  isQualityManager: boolean;
  units?: OrganizationalUnit[];
  audits?: AuditItem[];
  initialEntityCode?: V2EntityCode;
  initialUnitId?: string;
  onReturnToCommandCenter?: () => void;
  onScheduleForUnit?: (unitId: string) => void;
  onPromoteAudit?: (audit: AuditItem) => void;
  onStartEvidenceCollection?: (audit: AuditItem) => void;
  onOpenScope?: (audit: AuditItem) => void;
  onOpenChecklist?: (audit: AuditItem) => void;
  onOpenEvidenceWorkspace?: (audit: AuditItem) => void;
  onOpenFindings?: (audit: AuditItem) => void;
  onV1Transition?: (audit: AuditItem) => void;
  onOpenAiReview?: (audit: AuditItem) => void;
  onOpenReport?: (audit: AuditItem) => void;
}

const ORDERED_ENTITY_CODES: V2EntityCode[] = [
  'HEALTH_CENTER',
  'COLLEGES',
  'LIBRARY',
  'COMPUTER_CENTER',
  'ADMISSIONS_REGISTRATION',
  'PROCUREMENT',
  'SCIENTIFIC_RESEARCH',
  'PRESIDENCY_DIWAN'
];

type WorkspaceSubTab = 'overview' | 'audits' | 'checklist' | 'findings' | 'policies' | 'reports';

export function V2EntityWorkspace({
  lang,
  isQualityManager,
  units = [],
  audits = [],
  initialEntityCode,
  initialUnitId,
  onReturnToCommandCenter,
  onScheduleForUnit,
  onPromoteAudit,
  onStartEvidenceCollection,
  onOpenScope,
  onOpenChecklist,
  onOpenEvidenceWorkspace,
  onOpenFindings,
  onV1Transition,
  onOpenAiReview,
  onOpenReport
}: V2EntityWorkspaceProps) {
  const isAr = lang === 'ar';
  const [profiles, setProfiles] = useState<V2EntityProfileDescriptor[]>([]);
  const [profilesLoading, setProfilesLoading] = useState<boolean>(true);
  const [profilesError, setProfilesError] = useState<string | null>(null);

  const [selectedCode, setSelectedCode] = useState<V2EntityCode>(initialEntityCode ?? 'COLLEGES');
  const [selectedCollegeUnitId, setSelectedCollegeUnitId] = useState<string>(initialUnitId ?? '');
  const [collegeClusterFilter, setCollegeClusterFilter] = useState<'all' | CollegeClusterId>('all');
  const [collegeSearch, setCollegeSearch] = useState<string>('');
  const [subTab, setSubTab] = useState<WorkspaceSubTab>('overview');

  const [catalog, setCatalog] = useState<InstitutionalChecklistCatalogDto | null>(null);
  const [catalogLoading, setCatalogLoading] = useState<boolean>(false);
  const [catalogError, setCatalogError] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState<string>('');

  const [unitPolicies, setUnitPolicies] = useState<PolicyDto[]>([]);
  const [unitSubmissions, setUnitSubmissions] = useState<SubmissionRequestSummaryDto[]>([]);
  const [unitFindings, setUnitFindings] = useState<V2CrossEntityFindingDto[]>([]);
  const [unitEvidence, setUnitEvidence] = useState<V2CrossEntityEvidenceOverviewDto | null>(null);
  const [unitReports, setUnitReports] = useState<V2CrossEntityReportItemDto[]>([]);
  const [opsDataLoading, setOpsDataLoading] = useState<boolean>(false);

  useEffect(() => {
    if (initialEntityCode) {
      setSelectedCode(initialEntityCode);
    }
    if (initialUnitId) {
      setSelectedCollegeUnitId(initialUnitId);
    }
  }, [initialEntityCode, initialUnitId]);

  const [importDryRun, setImportDryRun] = useState<V2CatalogueImportDryRunReport | null>(null);
  const [backfillDryRun, setBackfillDryRun] = useState<AuditChecklistBackfillDryRunReport | null>(null);
  const [govLoading, setGovLoading] = useState<boolean>(false);
  const [govError, setGovError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    setProfilesLoading(true);
    setProfilesError(null);
    fetchV2EntityProfiles()
      .then((data) => {
        if (!active) return;
        setProfiles(data);
      })
      .catch((err) => {
        if (!active) return;
        setProfilesError(err instanceof Error ? err.message : 'Failed to load V2 entity profiles');
      })
      .finally(() => {
        if (active) setProfilesLoading(false);
      });
    return () => {
      active = false;
    };
  }, []);

  const collegeUnits = useMemo(() => {
    const backendColleges = units.filter(
      (u) => resolveEntityExperienceCode(u.code, u.unitType) === 'COLLEGES'
    );
    const byCode = new Map(backendColleges.map((u) => [u.code.toUpperCase(), u]));
    const ordered: OrganizationalUnit[] = [];
    for (const meta of OFFICIAL_ZU_COLLEGES) {
      const existing = byCode.get(meta.unitCode);
      if (existing) {
        ordered.push(existing);
        byCode.delete(meta.unitCode);
      }
    }
    for (const extra of byCode.values()) {
      ordered.push(extra);
    }
    return ordered;
  }, [units]);

  const filteredCollegeUnits = useMemo(() => {
    const q = collegeSearch.trim().toLowerCase();
    return collegeUnits.filter((col) => {
      const meta = COLLEGE_PROFILE_BY_CODE[col.code.toUpperCase()];
      if (collegeClusterFilter !== 'all' && meta?.cluster !== collegeClusterFilter) {
        return false;
      }
      if (!q) return true;
      return (
        col.code.toLowerCase().includes(q) ||
        col.nameAr.toLowerCase().includes(q) ||
        (col.nameEn ?? '').toLowerCase().includes(q)
      );
    });
  }, [collegeUnits, collegeClusterFilter, collegeSearch]);

  const activeCollegeUnit =
    selectedCode === 'COLLEGES'
      ? collegeUnits.find((u) => u.id === selectedCollegeUnitId) ||
        filteredCollegeUnits[0] ||
        collegeUnits[0] ||
        null
      : null;

  const activeUnit =
    selectedCode === 'COLLEGES'
      ? activeCollegeUnit
      : units.find((u) => u.code.toUpperCase() === selectedCode) || null;

  const activeCollegeMeta = activeCollegeUnit
    ? COLLEGE_PROFILE_BY_CODE[activeCollegeUnit.code.toUpperCase()] || null
    : null;

  useEffect(() => {
    let active = true;
    setCatalogLoading(true);
    setCatalogError(null);
    const guideCode = activeUnit?.code || selectedCode;
    fetchEntityRequirementsGuide(guideCode)
      .then((data) => {
        if (!active) return;
        setCatalog(data);
      })
      .catch((err) => {
        if (!active) return;
        setCatalog(null);
        setCatalogError(err instanceof Error ? err.message : `Failed to load guide for ${guideCode}`);
      })
      .finally(() => {
        if (active) setCatalogLoading(false);
      });
    return () => {
      active = false;
    };
  }, [selectedCode, activeUnit?.code]);

  useEffect(() => {
    let active = true;
    // Clear previous entity data immediately on switch to prevent cross-entity leakage
    setUnitPolicies([]);
    setUnitSubmissions([]);
    setUnitFindings([]);
    setUnitEvidence(null);
    setUnitReports([]);
    if (!activeUnit || !isQualityManager) {
      return;
    }
    setOpsDataLoading(true);
    Promise.all([
      fetchPolicies({ unitCode: activeUnit.code }).catch(() => [] as PolicyDto[]),
      listSubmissions().catch(() => [] as SubmissionRequestSummaryDto[]),
      fetchV2Findings({ unitId: activeUnit.id }).catch(() => [] as V2CrossEntityFindingDto[]),
      fetchV2EvidenceOverview({ unitId: activeUnit.id }).catch(() => null),
      fetchV2Reports({ unitId: activeUnit.id }).catch(() => [] as V2CrossEntityReportItemDto[])
    ])
      .then(([pols, subs, finds, ev, reps]) => {
        if (!active) return;
        setUnitPolicies(pols);
        setUnitSubmissions(subs.filter((s) => s.organizationalUnitId === activeUnit.id));
        setUnitFindings(finds);
        setUnitEvidence(ev);
        setUnitReports(reps);
      })
      .finally(() => {
        if (active) setOpsDataLoading(false);
      });
    return () => {
      active = false;
    };
  }, [activeUnit?.id, activeUnit?.code, isQualityManager]);

  const handleRunImportDryRun = async () => {
    setGovLoading(true);
    setGovError(null);
    try {
      const report = await runV2CatalogueImportDryRun();
      setImportDryRun(report);
    } catch (err) {
      setGovError(err instanceof Error ? err.message : 'V2 import dry-run failed');
    } finally {
      setGovLoading(false);
    }
  };

  const handleRunBackfillDryRun = async () => {
    setGovLoading(true);
    setGovError(null);
    try {
      const report = await runLegacyBackfillDryRun();
      setBackfillDryRun(report);
    } catch (err) {
      setGovError(err instanceof Error ? err.message : 'Legacy backfill dry-run failed');
    } finally {
      setGovLoading(false);
    }
  };

  const exp = V2_ENTITY_EXPERIENCES[selectedCode];
  const profile = profiles.find((p) => p.unitCode === selectedCode);

  const scopedAudits = activeUnit
    ? audits.filter((a) => a.organizationalUnitId === activeUnit.id)
    : [];

  const filteredDomains = (catalog?.domains || []).filter((d) => {
    if (!searchTerm.trim()) return true;
    const q = searchTerm.trim().toLowerCase();
    return (
      d.domainCode.toLowerCase().includes(q) ||
      d.titleAr.toLowerCase().includes(q) ||
      (d.titleEn || '').toLowerCase().includes(q) ||
      d.questions.some(
        (qu) =>
          qu.questionCode.toLowerCase().includes(q) ||
          qu.questionTextAr.toLowerCase().includes(q) ||
          (qu.questionTextEn || '').toLowerCase().includes(q)
      )
    );
  });

  const sharedDomainsCount = catalog
    ? catalog.domains.filter((d) => d.domainScope === 'Shared').length
    : profile?.sharedDomainsCount ?? 9;
  const specificDomainsCount = catalog
    ? catalog.domains.filter((d) => d.domainScope !== 'Shared').length
    : profile?.unitSpecificDomainsCount ?? 0;

  return (
    <div className="space-y-6" dir={isAr ? 'rtl' : 'ltr'} data-testid="v2-entity-workspace">
      {/* Header Banner */}
      <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-sm">
        <div className="flex flex-col md:flex-row md:items-center md:justify-between gap-4">
          <div>
            <div className="flex flex-wrap items-center gap-2 mb-2">
              {onReturnToCommandCenter && (
                <button
                  type="button"
                  data-testid="v2-return-to-command-center"
                  onClick={onReturnToCommandCenter}
                  className="inline-flex items-center gap-1.5 px-3 py-1 rounded-full bg-slate-100 hover:bg-slate-200 text-slate-800 text-xs font-bold transition-colors"
                >
                  <ArrowLeft className="w-3.5 h-3.5" />
                  <span>{isAr ? 'العودة لمركز القيادة الجامعي' : 'Back to Command Center'}</span>
                </button>
              )}
              <div className="inline-flex items-center gap-2 px-3 py-1 rounded-full bg-indigo-50 text-indigo-700 border border-indigo-200 text-xs font-semibold">
                <Layers className="w-3.5 h-3.5" />
                <span>
                  {isAr
                    ? 'بيئات الجهات الجامعية المعتمدة (16 كلية + 7 وحدات وخدمات مؤسسية)'
                    : 'University Institutional Workspaces (16 Colleges + 7 Service & Admin Entities)'}
                </span>
              </div>
            </div>
            <h2 className="text-xl font-bold text-slate-900">
              {isAr
                ? 'مساحات العمل التشغيلية المستقلة للجهات والكليات (ISO 21001:2025)'
                : 'Entity-Specific Operational Audit Workspaces (ISO 21001:2025)'}
            </h2>
            <p className="text-sm text-slate-600 mt-1">
              {isAr
                ? 'كل كلية وجهة إدارية تعمل ضمن نطاقها التنظيمي المعزول، ببيانات حقيقية من الخادم وقوائم تحقق وتقارير وسياسات مستقلة.'
                : 'Each college and administrative unit operates inside its own isolated scope with live backend audits, checklists, policies, and reports.'}
            </p>
          </div>
          {profilesLoading && (
            <div className="flex items-center gap-2 text-xs text-slate-500">
              <RefreshCw className="w-4 h-4 animate-spin" />
              <span>{isAr ? 'جاري تحميل ملفات الجهات...' : 'Loading entity profiles...'}</span>
            </div>
          )}
        </div>

        {profilesError && (
          <div className="mt-4 p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center gap-2">
            <AlertTriangle className="w-4 h-4 shrink-0" />
            <span>{profilesError}</span>
          </div>
        )}

        {/* 8-Entity Category Switcher */}
        <div className="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-8 gap-2.5 mt-5">
          {ORDERED_ENTITY_CODES.map((code) => {
            const item = V2_ENTITY_EXPERIENCES[code];
            const p = profiles.find((pr) => pr.unitCode === code);
            const isSelected = selectedCode === code;
            return (
              <button
                key={code}
                type="button"
                data-testid={`v2-entity-tab-${code}`}
                onClick={() => setSelectedCode(code)}
                className={`text-start p-3 rounded-lg border transition-all ${
                  isSelected
                    ? 'border-indigo-600 bg-indigo-50/70 ring-2 ring-indigo-600/20 shadow-sm'
                    : 'border-slate-200 bg-slate-50/50 hover:bg-slate-100/80'
                }`}
              >
                <div className="flex items-center justify-between gap-1 mb-1">
                  <Building2 className={`w-4 h-4 ${isSelected ? 'text-indigo-700' : 'text-slate-500'}`} />
                  <span className="text-[10px] font-mono px-1.5 py-0.5 rounded bg-white border border-slate-200 text-slate-600">
                    {code === 'COLLEGES'
                      ? `${collegeUnits.length || 16} ${isAr ? 'كلية' : 'Col'}`
                      : `p.${p?.sourcePagePdf ?? '-'}`}
                  </span>
                </div>
                <div className="font-bold text-xs text-slate-900 line-clamp-1">
                  {isAr ? item.defaultNameAr : item.defaultNameEn}
                </div>
                <div className="text-[11px] text-slate-500 mt-1">
                  {p
                    ? `${p.expectedTotalDomains}D · ${p.expectedTotalQuestions}Q · ${p.expectedTotalEvidenceItems}E`
                    : code}
                </div>
              </button>
            );
          })}
        </div>
      </div>

      {/* 16-College Independent Selector (when COLLEGES is selected) */}
      {selectedCode === 'COLLEGES' && (
        <div className="bg-white border border-indigo-200 rounded-xl p-5 shadow-sm space-y-4" data-testid="v2-colleges-directory">
          <div className="flex flex-col lg:flex-row lg:items-center lg:justify-between gap-3">
            <div>
              <h3 className="text-base font-bold text-indigo-950">
                {isAr
                  ? `دليل الكليات المستقلة في جامعة الزرقاء (${collegeUnits.length} كلية)`
                  : `Zarqa University Independent Colleges Directory (${collegeUnits.length} Colleges)`}
              </h3>
              <p className="text-xs text-slate-600 mt-0.5">
                {isAr
                  ? 'كل كلية تمثل كياناً مؤسسياً مستقلاً بذاته (وليست قسماً أو تخصصاً)، ولكل كلية مساحة عمل وبيانات معزولة.'
                  : 'Each college is modeled as an independent institutional entity (not departments/specializations) with isolated data and workflows.'}
              </p>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <div className="relative">
                <Search className="w-3.5 h-3.5 text-slate-400 absolute top-2.5 start-2.5" />
                <input
                  type="text"
                  value={collegeSearch}
                  onChange={(e) => setCollegeSearch(e.target.value)}
                  placeholder={isAr ? 'بحث باسم الكلية أو الرمز...' : 'Search college...'}
                  className="ps-8 pe-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-slate-50 focus:bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500/20"
                />
              </div>
              <select
                value={collegeClusterFilter}
                onChange={(e) => setCollegeClusterFilter(e.target.value as 'all' | CollegeClusterId)}
                className="px-2.5 py-1.5 text-xs border border-slate-200 rounded-lg bg-white text-slate-700"
              >
                <option value="all">{isAr ? 'جميع التجمعات الأكاديمية' : 'All Academic Clusters'}</option>
                <option value="humanities_sharia">{isAr ? 'الشريعة والآداب والتربية' : 'Sharia, Arts & Education'}</option>
                <option value="economics_law_media_arts">{isAr ? 'الأعمال والحقوق والإعلام والفنون' : 'Business, Law, Media & Arts'}</option>
                <option value="medical_health">{isAr ? 'الكليات الطبية والصحية' : 'Medical & Health Sciences'}</option>
                <option value="science_it_engineering">{isAr ? 'العلوم وتكنولوجيا المعلومات والهندسة' : 'Science, IT & Engineering'}</option>
                <option value="graduate_studies">{isAr ? 'الدراسات العليا' : 'Graduate Studies'}</option>
                <option value="technical_college">{isAr ? 'الكلية التقنية' : 'Zarqa Technical College'}</option>
              </select>
            </div>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-2.5">
            {filteredCollegeUnits.map((col) => {
              const isColActive = activeCollegeUnit?.id === col.id;
              const meta = COLLEGE_PROFILE_BY_CODE[col.code.toUpperCase()];
              const colAuditCount = audits.filter((a) => a.organizationalUnitId === col.id).length;
              return (
                <button
                  key={col.id}
                  type="button"
                  data-testid={`v2-college-selector-${col.code}`}
                  onClick={() => setSelectedCollegeUnitId(col.id)}
                  className={`text-start p-3 rounded-lg border transition-all ${
                    isColActive
                      ? 'bg-indigo-600 text-white border-indigo-600 shadow-sm'
                      : `${meta?.accentBg || 'bg-slate-50'} ${meta?.accentBorder || 'border-slate-200'} hover:border-indigo-400`
                  }`}
                >
                  <div className="flex items-center justify-between gap-1 text-[10px] mb-1">
                    <span className={`font-mono font-semibold ${isColActive ? 'text-indigo-100' : 'text-slate-500'}`}>
                      {col.code}
                    </span>
                    <span
                      className={`px-1.5 py-0.5 rounded font-semibold ${
                        isColActive ? 'bg-indigo-500 text-white' : 'bg-white/90 text-slate-700 border border-slate-200'
                      }`}
                    >
                      {colAuditCount} {isAr ? 'تدقيق' : 'audits'}
                    </span>
                  </div>
                  <div className={`font-bold text-xs ${isColActive ? 'text-white' : 'text-slate-900'}`}>
                    {isAr ? col.nameAr : col.nameEn || col.nameAr}
                  </div>
                  {meta && (
                    <div className={`text-[10px] mt-1 ${isColActive ? 'text-indigo-100' : 'text-slate-600'}`}>
                      {isAr ? meta.clusterLabelAr : meta.clusterLabelEn}
                    </div>
                  )}
                </button>
              );
            })}
          </div>
        </div>
      )}

      {/* Selected Entity / College Operational Workspace */}
      <div className={`border rounded-xl p-6 shadow-sm ${activeCollegeMeta?.accentBg || exp.accentClass} ${activeCollegeMeta?.accentBorder || ''}`}>
        <div className="flex flex-col lg:flex-row lg:items-start lg:justify-between gap-4">
          <div className="space-y-1.5">
            <div className="flex flex-wrap items-center gap-2">
              <span className={`text-xs font-bold px-2.5 py-0.5 rounded-full border ${exp.badgeClass}`}>
                {activeUnit ? activeUnit.code : selectedCode}
              </span>
              {activeCollegeMeta && (
                <span className="text-xs font-semibold px-2.5 py-0.5 rounded-full bg-white text-slate-700 border border-slate-200">
                  {isAr ? activeCollegeMeta.clusterLabelAr : activeCollegeMeta.clusterLabelEn}
                </span>
              )}
              {profile && (
                <span className="text-xs px-2.5 py-0.5 rounded-full bg-white text-slate-700 border border-slate-200 font-medium">
                  {profile.uxActivationStatus}
                </span>
              )}
              {selectedCode === 'COLLEGES' && (
                <span className="text-xs px-2.5 py-0.5 rounded-full bg-indigo-100 text-indigo-800 border border-indigo-200 font-semibold">
                  {isAr ? 'توجيه المشرف: تجربة كليات مخصصة' : 'Supervisor Direction: Distinct College UX'}
                </span>
              )}
            </div>
            <h3 className="text-xl font-bold text-slate-900">
              {activeUnit
                ? isAr
                  ? activeUnit.nameAr
                  : activeUnit.nameEn || activeUnit.nameAr
                : isAr
                  ? exp.defaultNameAr
                  : exp.defaultNameEn}
            </h3>
            <p className="text-sm text-slate-700">
              {activeCollegeMeta
                ? isAr
                  ? activeCollegeMeta.academicFocusAr
                  : activeCollegeMeta.academicFocusEn
                : isAr
                  ? exp.workspaceSubtitleAr
                  : exp.workspaceSubtitleEn}
            </p>
            <div className="text-xs text-slate-600 pt-1">
              <span className="font-semibold">{isAr ? 'المسؤول المؤسسي: ' : 'Governance Owner: '}</span>
              {activeCollegeMeta
                ? isAr
                  ? activeCollegeMeta.deanTitleAr
                  : activeCollegeMeta.deanTitleEn
                : isAr
                  ? exp.governanceOwnerAr
                  : exp.governanceOwnerEn}
            </div>
          </div>

          <div className="flex flex-col items-end gap-2">
            <div className="grid grid-cols-3 gap-2.5 shrink-0">
              <div className="bg-white rounded-lg border border-slate-200 px-3.5 py-2.5 text-center">
                <div className="text-lg font-bold text-slate-900">{catalog?.domains.length ?? profile?.expectedTotalDomains ?? 0}</div>
                <div className="text-[11px] text-slate-500">
                  {isAr ? `مجال (${sharedDomainsCount}+${specificDomainsCount})` : `Domains (${sharedDomainsCount}+${specificDomainsCount})`}
                </div>
              </div>
              <div className="bg-white rounded-lg border border-slate-200 px-3.5 py-2.5 text-center">
                <div className="text-lg font-bold text-indigo-700">{scopedAudits.length}</div>
                <div className="text-[11px] text-slate-500">{isAr ? 'عمليات التدقيق' : 'Audits'}</div>
              </div>
              <div className="bg-white rounded-lg border border-slate-200 px-3.5 py-2.5 text-center">
                <div className="text-lg font-bold text-emerald-700">{unitPolicies.length}</div>
                <div className="text-[11px] text-slate-500">{isAr ? 'السياسات' : 'Policies'}</div>
              </div>
            </div>
            {isQualityManager && activeUnit && onScheduleForUnit && (
              <button
                type="button"
                data-testid={`v2-schedule-audit-${activeUnit.code}`}
                onClick={() => onScheduleForUnit(activeUnit.id)}
                className="px-3.5 py-2 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-semibold shadow-xs transition-colors"
              >
                {isAr ? `+ جدولة تدقيق لـ ${activeUnit.nameAr}` : `+ Schedule Audit for ${activeUnit.code}`}
              </button>
            )}
          </div>
        </div>

        {(exp.specialNoticeAr || exp.specialNoticeEn) && (
          <div className="mt-4 p-3 rounded-lg bg-white/90 border border-amber-300 text-amber-900 text-xs flex items-start gap-2">
            <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5 text-amber-600" />
            <span>{isAr ? exp.specialNoticeAr : exp.specialNoticeEn}</span>
          </div>
        )}

        {/* Entity Workspace Sub-Navigation */}
        <div className="flex flex-wrap gap-2 mt-5 border-b border-slate-200 pb-3">
          {(
            [
              { id: 'overview', icon: LayoutDashboard, ar: 'نظرة عامة وحوكمة الجهة', en: 'Overview & Governance' },
              { id: 'audits', icon: ClipboardCheck, ar: `عمليات التدقيق (${scopedAudits.length})`, en: `Audits (${scopedAudits.length})` },
              { id: 'checklist', icon: BookOpen, ar: `قائمة المتطلبات (${catalog?.domains.length ?? 0})`, en: `Checklist (${catalog?.domains.length ?? 0})` },
              { id: 'findings', icon: AlertTriangle, ar: `الملاحظات و CAP (${unitFindings.length})`, en: `Findings & CAP (${unitFindings.length})` },
              { id: 'policies', icon: FileText, ar: `السياسات والأدلة والتسليمات (${unitPolicies.length}/${unitSubmissions.length})`, en: `Policies, Evidence & Subs (${unitPolicies.length}/${unitSubmissions.length})` },
              { id: 'reports', icon: BarChart3, ar: `التقارير (${unitReports.length})`, en: `Reports (${unitReports.length})` }
            ] as const
          ).map((t) => {
            const Icon = t.icon;
            const active = subTab === t.id;
            return (
              <button
                key={t.id}
                type="button"
                data-testid={`v2-subtab-${t.id}`}
                onClick={() => setSubTab(t.id)}
                className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold border transition-colors ${
                  active
                    ? 'bg-slate-900 text-white border-slate-900'
                    : 'bg-white text-slate-700 border-slate-200 hover:bg-slate-50'
                }`}
              >
                <Icon className="w-3.5 h-3.5" />
                <span>{isAr ? t.ar : t.en}</span>
              </button>
            );
          })}
        </div>

        {/* Sub-Tab 1: Overview & Operational Workflow */}
        {subTab === 'overview' && (
          <div className="space-y-4 mt-4">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
              <div className="bg-white rounded-lg border border-slate-200 p-4 space-y-2">
                <div className="flex items-center gap-2 text-sm font-bold text-slate-900">
                  <FileCheck2 className="w-4 h-4 text-indigo-600" />
                  <span>{isAr ? 'تركيز الأدلة والتحقق الخاص بالجهة' : 'Entity Evidence & Verification Focus'}</span>
                </div>
                <p className="text-xs text-slate-700 leading-relaxed">
                  {activeCollegeMeta
                    ? isAr
                      ? activeCollegeMeta.evidenceEmphasisAr
                      : activeCollegeMeta.evidenceEmphasisEn
                    : isAr
                      ? exp.evidenceFocusAr
                      : exp.evidenceFocusEn}
                </p>
                <div className="pt-2 border-t border-slate-100 text-xs text-slate-600">
                  <span className="font-semibold">{isAr ? 'محور التقرير الرسمي: ' : 'Official Report Emphasis: '}</span>
                  {isAr ? exp.reportSectionEmphasisAr : exp.reportSectionEmphasisEn}
                </div>
              </div>

              <div className="bg-white rounded-lg border border-slate-200 p-4">
                <div className="flex items-center gap-2 text-sm font-bold text-slate-900 mb-3">
                  <ClipboardCheck className="w-4 h-4 text-emerald-600" />
                  <span>{isAr ? 'مراحل مسار العمل المؤسسي للجهة' : 'Entity Workflow Stages'}</span>
                </div>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                  {exp.workflowSteps.map((step) => (
                    <div key={step.code} className="p-2.5 rounded-lg bg-slate-50 border border-slate-200 text-xs">
                      <div className="font-bold text-slate-800">
                        {step.code}: {isAr ? step.titleAr : step.titleEn}
                      </div>
                      <div className="text-slate-500 mt-0.5">{isAr ? step.ownerAr : step.ownerEn}</div>
                    </div>
                  ))}
                </div>
              </div>
            </div>
          </div>
        )}

        {/* Sub-Tab 2 (and quick operational panel in Overview): Live Isolated Audits */}
        {(subTab === 'overview' || subTab === 'audits') && (
          <div className="mt-4 bg-white rounded-lg border border-slate-200 p-4 space-y-3" data-testid="v2-operational-panel">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <h4 className="text-sm font-bold text-slate-900">
                  {isAr ? 'عمليات التدقيق التشغيلية للجهة' : 'Operational Audits for Selected Entity'}
                  {activeUnit ? ` — ${isAr ? activeUnit.nameAr : activeUnit.nameEn || activeUnit.nameAr} (${activeUnit.code})` : ''}
                </h4>
                <p className="text-xs text-slate-500">
                  {isAr
                    ? `عدد عمليات التدقيق المعزولة لهذه الوحدة: ${scopedAudits.length}`
                    : `Isolated audits for this unit: ${scopedAudits.length}`}
                </p>
              </div>
            </div>

            {scopedAudits.length === 0 ? (
              <div className="text-xs text-slate-500 bg-slate-50 border border-dashed border-slate-200 rounded-lg p-3">
                {isAr
                  ? 'لا توجد عمليات تدقيق مجدولة لهذه الجهة حالياً.'
                  : 'No audits scheduled for this entity yet.'}
              </div>
            ) : (
              <div className="space-y-2">
                {scopedAudits.map((a) => (
                  <div
                    key={a.id}
                    data-testid={`v2-entity-audit-${a.id}`}
                    className="p-3 rounded-lg border border-slate-200 bg-slate-50/70 flex flex-wrap items-center justify-between gap-2 text-xs"
                  >
                    <div>
                      <div className="font-bold text-slate-900">
                        {a.standardCode} · <span className="font-mono">{a.currentStatus}</span>
                      </div>
                      <div className="text-slate-600 mt-0.5">{a.standardTitleAr}</div>
                    </div>
                    <div className="flex flex-wrap gap-1.5">
                      {isQualityManager && a.currentStatus === 'Draft' && onPromoteAudit && (
                        <button type="button" onClick={() => onPromoteAudit(a)} className="px-2 py-1 rounded border border-emerald-300 bg-emerald-50 text-emerald-800 font-semibold">
                          {isAr ? 'اعتماد T-01' : 'Promote'}
                        </button>
                      )}
                      {isQualityManager && a.currentStatus === 'Ready' && onStartEvidenceCollection && (
                        <button type="button" onClick={() => onStartEvidenceCollection(a)} className="px-2 py-1 rounded border border-blue-300 bg-blue-50 text-blue-800 font-semibold">
                          {isAr ? 'بدء جمع الأدلة' : 'Collect'}
                        </button>
                      )}
                      {isQualityManager && onV1Transition && !['Draft', 'Ready', 'Closed'].includes(a.currentStatus) && (
                        <button type="button" onClick={() => onV1Transition(a)} className="px-2 py-1 rounded border border-violet-300 bg-violet-50 text-violet-800 font-semibold">
                          {isAr ? 'انتقال المرحلة' : 'Transition'}
                        </button>
                      )}
                      {isQualityManager && onOpenScope && (
                        <button type="button" onClick={() => onOpenScope(a)} className="px-2 py-1 rounded border border-cyan-300 bg-cyan-50 text-cyan-800 font-semibold">
                          {isAr ? 'النطاق' : 'Scope'}
                        </button>
                      )}
                      {isQualityManager && onOpenChecklist && (
                        <button type="button" onClick={() => onOpenChecklist(a)} className="px-2 py-1 rounded border border-violet-300 bg-violet-50 text-violet-900 font-semibold">
                          {isAr ? 'قائمة التحقق' : 'Checklist'}
                        </button>
                      )}
                      {onOpenEvidenceWorkspace && (
                        <button type="button" onClick={() => onOpenEvidenceWorkspace(a)} className="px-2 py-1 rounded border border-slate-300 bg-white text-slate-800 font-semibold">
                          {isAr ? 'الأدلة' : 'Evidence'}
                        </button>
                      )}
                      {isQualityManager && onOpenFindings && (
                        <button type="button" onClick={() => onOpenFindings(a)} className="px-2 py-1 rounded border border-orange-300 bg-orange-50 text-orange-800 font-semibold">
                          {isAr ? 'الملاحظات و CAP' : 'Findings/CAP'}
                        </button>
                      )}
                      {isQualityManager && onOpenAiReview && (
                        <button type="button" onClick={() => onOpenAiReview(a)} className="px-2 py-1 rounded border border-indigo-300 bg-indigo-50 text-indigo-800 font-semibold">
                          {isAr ? 'AI استشاري' : 'AI Review'}
                        </button>
                      )}
                      {onOpenReport && (
                        <button type="button" onClick={() => onOpenReport(a)} className="px-2 py-1 rounded border border-slate-300 bg-white text-slate-800 font-semibold">
                          {isAr ? 'التقرير' : 'Report'}
                        </button>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        )}

        {/* Sub-Tab 4: Entity-Scoped Policies & Submissions */}
        {subTab === 'policies' && (
          <div className="mt-4 grid grid-cols-1 lg:grid-cols-2 gap-4">
            <div className="bg-white rounded-lg border border-slate-200 p-4 space-y-3">
              <div className="flex items-center justify-between">
                <h4 className="text-sm font-bold text-slate-900 flex items-center gap-1.5">
                  <FileText className="w-4 h-4 text-indigo-600" />
                  <span>{isAr ? 'السياسات والإجراءات المرتبطة بالجهة' : 'Entity-Scoped Policies'}</span>
                </h4>
                {opsDataLoading && <RefreshCw className="w-3.5 h-3.5 animate-spin text-slate-400" />}
              </div>
              {unitPolicies.length === 0 ? (
                <p className="text-xs text-slate-500">
                  {isAr ? 'لا توجد سياسات مسجلة لهذه الجهة بعد.' : 'No policies registered for this entity yet.'}
                </p>
              ) : (
                <div className="space-y-2">
                  {unitPolicies.map((pol) => (
                    <div key={pol.id} className="p-2.5 rounded border border-slate-200 bg-slate-50 text-xs">
                      <div className="font-bold text-slate-900">{pol.titleAr || pol.titleEn}</div>
                      <div className="text-slate-500 font-mono mt-0.5">{pol.policyCode} · {pol.status}</div>
                    </div>
                  ))}
                </div>
              )}
            </div>

            <div className="bg-white rounded-lg border border-slate-200 p-4 space-y-3">
              <h4 className="text-sm font-bold text-slate-900 flex items-center gap-1.5">
                <Inbox className="w-4 h-4 text-emerald-600" />
                <span>{isAr ? 'طلبات التسليم الواردة من ممثل الجهة' : 'Unit Representative Submissions'}</span>
              </h4>
              {unitSubmissions.length === 0 ? (
                <p className="text-xs text-slate-500">
                  {isAr ? 'لا توجد طلبات تسليم مسجلة لهذه الجهة بعد.' : 'No submission requests recorded for this entity yet.'}
                </p>
              ) : (
                <div className="space-y-2">
                  {unitSubmissions.map((sub) => (
                    <div key={sub.id} className="p-2.5 rounded border border-slate-200 bg-slate-50 text-xs">
                      <div className="font-bold text-slate-900">{sub.title}</div>
                      <div className="text-slate-500 mt-0.5">{sub.status} · Rev #{sub.latestRevisionNumber}</div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>
        )}
      </div>

      {/* Live Entity Catalogue Domains & Evidence (always visible in Checklist tab or below) */}
      {(subTab === 'checklist' || subTab === 'overview') && (
        <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-sm">
          <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3 mb-4">
            <div className="flex items-center gap-2">
              <BookOpen className="w-5 h-5 text-indigo-600" />
              <h4 className="text-base font-bold text-slate-900">
                {isAr ? 'قائمة المجالات والأسئلة والأدلة المطلوبة من الخادم' : 'Server-Loaded Applicable Domains, Questions & Required Evidence'}
              </h4>
            </div>
            <div className="relative w-full sm:w-72">
              <Search className="w-4 h-4 text-slate-400 absolute top-2.5 start-3" />
              <input
                type="text"
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
                placeholder={isAr ? 'ابحث في المجالات أو الأسئلة...' : 'Search domains or questions...'}
                className="w-full ps-9 pe-3 py-1.5 text-sm border border-slate-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500/20"
              />
            </div>
          </div>

          {catalogLoading && (
            <div className="py-8 text-center text-sm text-slate-500 flex items-center justify-center gap-2">
              <RefreshCw className="w-4 h-4 animate-spin" />
              <span>{isAr ? 'جاري تحميل متطلبات الجهة من الخادم...' : 'Loading entity guide from backend...'}</span>
            </div>
          )}

          {catalogError && !catalogLoading && (
            <div className="p-4 rounded-lg bg-amber-50 border border-amber-200 text-amber-900 text-xs">
              {catalogError}
            </div>
          )}

          {!catalogLoading && !catalogError && filteredDomains.length === 0 && (
            <div className="py-6 text-center text-sm text-slate-500">
              {isAr ? 'لا توجد مجالات مطابقة.' : 'No matching domains found.'}
            </div>
          )}

          {!catalogLoading && !catalogError && filteredDomains.length > 0 && (
            <div className="space-y-3">
              {filteredDomains.map((domain) => (
                <div key={domain.id} className="border border-slate-200 rounded-lg p-4 bg-slate-50/40">
                  <div className="flex flex-wrap items-center justify-between gap-2 mb-2">
                    <div className="flex items-center gap-2">
                      <span className="font-mono text-xs font-bold px-2 py-0.5 rounded bg-indigo-100 text-indigo-800">
                        {domain.domainCode}
                      </span>
                      <span className="font-bold text-sm text-slate-900">
                        {isAr ? domain.titleAr : domain.titleEn || domain.titleAr}
                      </span>
                    </div>
                    <span className="text-xs px-2 py-0.5 rounded-full bg-white border border-slate-200 text-slate-600">
                      {domain.domainScope === 'Shared'
                        ? isAr
                          ? 'مجال مشترك'
                          : 'Shared Domain'
                        : isAr
                          ? `خاص بـ ${domain.applicableUnitCode}`
                          : `${domain.applicableUnitCode} Specific`}
                    </span>
                  </div>
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-3 mt-3">
                    <div>
                      <div className="text-xs font-semibold text-slate-700 mb-1.5">
                        {isAr ? `الأسئلة (${domain.questions.length})` : `Questions (${domain.questions.length})`}
                      </div>
                      <ul className="space-y-1.5">
                        {domain.questions.map((q) => (
                          <li key={q.id} className="text-xs text-slate-700 bg-white p-2 rounded border border-slate-200">
                            <span className="font-mono font-semibold text-indigo-700 me-1.5">{q.questionCode}</span>
                            <span>{isAr ? q.questionTextAr : q.questionTextEn || q.questionTextAr}</span>
                          </li>
                        ))}
                      </ul>
                    </div>
                    <div>
                      <div className="text-xs font-semibold text-slate-700 mb-1.5">
                        {isAr
                          ? `الأدلة المطلوبة (${domain.requiredEvidenceItems.length})`
                          : `Required Evidence (${domain.requiredEvidenceItems.length})`}
                      </div>
                      <ul className="space-y-1.5">
                        {domain.requiredEvidenceItems.map((ev) => (
                          <li key={ev.id} className="text-xs text-slate-700 bg-white p-2 rounded border border-slate-200">
                            <span className="font-mono font-semibold text-emerald-700 me-1.5">{ev.evidenceCode}</span>
                            <span>{isAr ? ev.evidenceNameAr : ev.evidenceNameEn || ev.evidenceNameAr}</span>
                          </li>
                        ))}
                      </ul>
                    </div>
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}

      {/* Quality Manager V2 Catalogue & Backfill Governance */}
      {isQualityManager && (
        <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-sm">
          <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
            <div>
              <div className="flex items-center gap-2 text-base font-bold text-slate-900">
                <ShieldCheck className="w-5 h-5 text-emerald-600" />
                <span>{isAr ? 'حوكمة استيراد الدليل V2 والربط التاريخي (QM)' : 'QM V2 Catalogue & Legacy Backfill Governance'}</span>
              </div>
              <p className="text-xs text-slate-600 mt-1">
                {isAr
                  ? 'فحص مسبق (Dry-Run) قبل أي تفعيل أو ترحيل لقائمة التدقيق الموحدة (39 مجالاً / 72 سؤالاً / 83 دليلاً).'
                  : 'Inspect dry-run reports before activating V2 catalogue (39 domains / 72 questions / 83 evidence items) or backfilling legacy audits.'}
              </p>
            </div>
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                data-testid="btn-v2-import-dry-run"
                onClick={handleRunImportDryRun}
                disabled={govLoading}
                className="px-3.5 py-2 rounded-lg bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-semibold disabled:opacity-50"
              >
                {isAr ? 'فحص استيراد V2 (Dry-Run)' : 'Run V2 Import Dry-Run'}
              </button>
              <button
                type="button"
                data-testid="btn-v2-backfill-dry-run"
                onClick={handleRunBackfillDryRun}
                disabled={govLoading}
                className="px-3.5 py-2 rounded-lg bg-slate-800 hover:bg-slate-900 text-white text-xs font-semibold disabled:opacity-50"
              >
                {isAr ? 'فحص التدقيقات السابقة (Backfill)' : 'Run Backfill Dry-Run'}
              </button>
            </div>
          </div>

          {govError && (
            <div className="mt-3 p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-800 text-xs">{govError}</div>
          )}

          {importDryRun && (
            <div data-testid="v2-import-dry-run-result" className="mt-4 p-4 rounded-lg bg-indigo-50/50 border border-indigo-200 text-xs space-y-1.5">
              <div className="font-bold text-indigo-900 flex items-center gap-1.5">
                <CheckCircle2 className="w-4 h-4 text-indigo-600" />
                <span>
                  {isAr ? 'نتيجة الفحص المسبق لاستيراد V2: ' : 'V2 Import Dry-Run: '}
                  {importDryRun.targetChecklistCode} v{importDryRun.targetVersion}
                </span>
              </div>
              <div>
                Domains: {importDryRun.uniqueDomainsCount} | Questions: {importDryRun.uniqueQuestionsCount} | Evidence: {importDryRun.uniqueEvidenceItemsCount}
              </div>
              <div className="text-slate-600">
                Missing EN — Questions: {importDryRun.questionsWithMissingEnTranslation} | Evidence: {importDryRun.evidenceItemsWithMissingEnTranslation}
              </div>
              <div>
                {isAr ? 'بوابة التفعيل: ' : 'Activation Gate: '}
                <span className={importDryRun.activationGatePassed ? 'text-emerald-700 font-semibold' : 'text-amber-800 font-semibold'}>
                  {importDryRun.activationGatePassed ? 'PASSED' : 'BLOCKED'}
                </span>
              </div>
            </div>
          )}

          {backfillDryRun && (
            <div className="mt-3 p-4 rounded-lg bg-slate-50 border border-slate-200 text-xs space-y-1">
              <div className="font-bold text-slate-900">
                {isAr ? 'نتيجة فحص التدقيقات التاريخية:' : 'Legacy Audit Backfill Dry-Run:'}
              </div>
              <div>
                Total={backfillDryRun.totalAudits} · AlreadyBound={backfillDryRun.alreadyBound} · ResolvableSoleV1={backfillDryRun.resolvableBySoleV1Rule} · Blocking={(backfillDryRun.conflictingReferences > 0 || backfillDryRun.missingChild > 0 || backfillDryRun.manualReviewRequired > 0) ? 'YES' : 'NO'}
              </div>
            </div>
          )}
        </div>
      )}

      {/* SUBTAB: FINDINGS & CAP */}
      {subTab === 'findings' && (
        <div className="bg-white border border-slate-200 rounded-xl p-5 shadow-sm space-y-3" data-testid="v2-entity-findings-panel">
          <div className="flex items-center justify-between">
            <h4 className="text-sm font-bold text-slate-900">
              {isAr ? `الملاحظات والإجراءات التصحيحية — ${activeUnit?.nameAr ?? selectedCode}` : `Findings & CAP — ${activeUnit?.nameEn ?? selectedCode}`}
            </h4>
            <span className="text-xs font-mono text-slate-500">{activeUnit?.code ?? selectedCode}</span>
          </div>
          {opsDataLoading ? (
            <div className="text-xs text-slate-500">{isAr ? 'جاري التحميل...' : 'Loading findings...'}</div>
          ) : unitFindings.length === 0 ? (
            <div className="text-xs text-slate-500">{isAr ? 'لا توجد ملاحظات مسجلة لهذه الجهة.' : 'No findings recorded for this entity.'}</div>
          ) : (
            <div className="space-y-2">
              {unitFindings.map((f) => {
                const matchedAudit = scopedAudits.find((a) => a.id === f.auditId);
                return (
                  <div key={f.findingId} className="p-3 rounded-lg border border-slate-200 flex flex-wrap items-center justify-between gap-3 text-xs">
                    <div>
                      <div className="flex items-center gap-2">
                        <span className="px-2 py-0.5 rounded bg-amber-50 text-amber-800 font-semibold">{f.severity}</span>
                        <span className="px-2 py-0.5 rounded bg-slate-100 text-slate-700 font-semibold">CAP: {f.capStatus}</span>
                        {f.isOverdue && <span className="px-2 py-0.5 rounded bg-rose-100 text-rose-800 font-bold">{isAr ? 'متأخر' : 'Overdue'}</span>}
                      </div>
                      <p className="mt-1 text-slate-800">{isAr ? f.descriptionAr : (f.descriptionEn ?? f.descriptionAr)}</p>
                    </div>
                    {matchedAudit && onOpenFindings && (
                      <button
                        type="button"
                        onClick={() => onOpenFindings(matchedAudit)}
                        className="px-3 py-1.5 rounded-lg bg-zu-primary text-white font-semibold"
                      >
                        {isAr ? 'فتح CAP' : 'Open CAP'}
                      </button>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </div>
      )}

      {/* SUBTAB: REPORTS */}
      {subTab === 'reports' && (
        <div className="bg-white border border-slate-200 rounded-xl p-5 shadow-sm space-y-3" data-testid="v2-entity-reports-panel">
          <div className="flex items-center justify-between">
            <h4 className="text-sm font-bold text-slate-900">
              {isAr ? `تقارير التدقيق — ${activeUnit?.nameAr ?? selectedCode}` : `Audit Reports — ${activeUnit?.nameEn ?? selectedCode}`}
            </h4>
            <span className="text-xs font-mono text-slate-500">{activeUnit?.code ?? selectedCode}</span>
          </div>
          {opsDataLoading ? (
            <div className="text-xs text-slate-500">{isAr ? 'جاري التحميل...' : 'Loading reports...'}</div>
          ) : unitReports.length === 0 ? (
            <div className="text-xs text-slate-500">{isAr ? 'لا توجد تقارير تدقيق لهذه الجهة بعد.' : 'No audit reports available for this entity yet.'}</div>
          ) : (
            <div className="space-y-2">
              {unitReports.map((r) => {
                const matchedAudit = scopedAudits.find((a) => a.id === r.auditId);
                return (
                  <div key={r.auditId} className="p-3 rounded-lg border border-slate-200 flex flex-wrap items-center justify-between gap-3 text-xs">
                    <div>
                      <div className="font-bold text-slate-900">{r.standardCode} — {r.auditStatus}</div>
                      <div className="text-slate-500 mt-0.5">
                        {isAr ? `الأدلة: ${r.evidenceCount} · الملاحظات المفتوحة: ${r.openFindingsCount}` : `Evidence: ${r.evidenceCount} · Open Findings: ${r.openFindingsCount}`}
                      </div>
                    </div>
                    {matchedAudit && onOpenReport && (
                      <button
                        type="button"
                        onClick={() => onOpenReport(matchedAudit)}
                        className="px-3 py-1.5 rounded-lg bg-zu-primary text-white font-semibold"
                      >
                        {isAr ? 'فتح التقرير الرسمي' : 'Open Official Report'}
                      </button>
                    )}
                  </div>
                );
              })}
            </div>
          )}
          {unitEvidence && (
            <div className="pt-2 border-t border-slate-100 text-xs text-slate-600">
              {isAr
                ? `إجمالي وثائق الأدلة للجهة: ${unitEvidence.totalDocuments} · النسخ المفحوصة: ${unitEvidence.totalVerifiedVersions}`
                : `Entity Evidence Documents: ${unitEvidence.totalDocuments} · Verified Versions: ${unitEvidence.totalVerifiedVersions}`}
            </div>
          )}
        </div>
      )}
    </div>
  );
}
