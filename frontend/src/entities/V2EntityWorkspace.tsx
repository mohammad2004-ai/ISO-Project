import { useEffect, useMemo, useState } from 'react';
import {
  AlertTriangle,
  ArrowLeft,
  Building2,
  Layers,
  RefreshCw,
  Search
} from 'lucide-react';
import { fetchV2EntityProfiles } from '../services/api';
import type {
  AuditItem,
  OrganizationalUnit,
  V2EntityProfileDescriptor
} from '../types/api';
import { COLLEGE_PROFILE_BY_CODE, OFFICIAL_ZU_COLLEGES, type CollegeClusterId } from './collegeProfiles';
import { V2_ENTITY_EXPERIENCES, resolveEntityExperienceCode, type V2EntityCode } from './entityExperiences';
import { resolveEntityWorkspace } from './registry/entityWorkspaceResolver';
import type { EntityWorkspaceSubTab } from './registry/entityWorkspaceTypes';
import { UnmappedEntityWorkspace } from './shared/UnmappedEntityWorkspace';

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
  const [subTab, setSubTab] = useState<EntityWorkspaceSubTab>('overview');

  useEffect(() => {
    if (initialEntityCode) {
      setSelectedCode(initialEntityCode);
    }
    if (initialUnitId) {
      setSelectedCollegeUnitId(initialUnitId);
    }
  }, [initialEntityCode, initialUnitId]);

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

  const activeUnit: OrganizationalUnit | null = useMemo(() => {
    if (selectedCode === 'COLLEGES') {
      if (activeCollegeUnit) return activeCollegeUnit;
      if (units.length === 0) {
        const firstCol = OFFICIAL_ZU_COLLEGES[0];
        return {
          id: firstCol.unitCode,
          code: firstCol.unitCode,
          nameAr: firstCol.officialNameAr,
          nameEn: firstCol.officialNameEn,
          unitType: 'AcademicFaculty',
          parentUnitId: null
        };
      }
      return null;
    }

    const found = units.find((u) => u.code.toUpperCase() === selectedCode);
    if (found) return found;
    if (units.length === 0) {
      const exp = V2_ENTITY_EXPERIENCES[selectedCode];
      return {
        id: selectedCode,
        code: selectedCode,
        nameAr: exp.defaultNameAr,
        nameEn: exp.defaultNameEn,
        unitType: 'ServiceUnit',
        parentUnitId: null
      };
    }
    return null;
  }, [selectedCode, activeCollegeUnit, units]);

  const resolution = useMemo(
    () => resolveEntityWorkspace(activeUnit ?? selectedCode, units.length > 0 ? units : activeUnit ? [activeUnit] : []),
    [activeUnit, selectedCode, units]
  );

  const selectedProfileDescriptor = useMemo(
    () => profiles.find((pr) => pr.unitCode === selectedCode) ?? null,
    [profiles, selectedCode]
  );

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
                      ? `${collegeUnits.length} ${isAr ? 'كلية' : 'Col'}`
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
                    <div className={`text-[10px] mt-1 line-clamp-1 ${isColActive ? 'text-indigo-100' : 'text-slate-500'}`}>
                      {isAr ? meta.clusterLabelAr : meta.clusterLabelEn}
                    </div>
                  )}
                </button>
              );
            })}
          </div>
        </div>
      )}

      {/* Dedicated Entity Workspace via Authoritative Registry */}
      {resolution.status === 'resolved' ? (
        <resolution.definition.component
          unit={resolution.unit}
          lang={lang}
          isQualityManager={isQualityManager}
          isRepresentative={false}
          audits={audits}
          profileDescriptor={selectedProfileDescriptor}
          subTab={subTab}
          onSubTabChange={setSubTab}
          onScheduleForUnit={onScheduleForUnit}
          onPromoteAudit={onPromoteAudit}
          onStartEvidenceCollection={onStartEvidenceCollection}
          onOpenScope={onOpenScope}
          onOpenChecklist={onOpenChecklist}
          onOpenEvidenceWorkspace={onOpenEvidenceWorkspace}
          onOpenFindings={onOpenFindings}
          onV1Transition={onV1Transition}
          onOpenAiReview={onOpenAiReview}
          onOpenReport={onOpenReport}
        />
      ) : (
        <UnmappedEntityWorkspace
          unitCode={resolution.unitCode}
          reason={resolution.reason}
          isRtl={isAr}
        />
      )}
    </div>
  );
}
