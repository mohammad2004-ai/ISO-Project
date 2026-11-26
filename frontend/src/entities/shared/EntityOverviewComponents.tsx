import React from 'react';
import { AlertTriangle, ArrowUpRight, Info } from 'lucide-react';
import type { OrganizationalUnit } from '../../types/api';
import type { CollegeProfileMetadata } from '../collegeProfiles';
import type { EntityExperienceConfig } from '../entityExperiences';
import type { EntityWorkspaceDataState, EntityWorkspaceSubTab } from '../registry/entityWorkspaceTypes';

interface EntityOverviewComponentsProps {
  unit: OrganizationalUnit;
  profile: EntityExperienceConfig;
  collegeProfile?: CollegeProfileMetadata;
  data: EntityWorkspaceDataState;
  isRtl: boolean;
  onNavigateSubTab: (tab: EntityWorkspaceSubTab) => void;
  entitySpecificHighlights?: Array<{ labelAr: string; labelEn: string; valueAr: string; valueEn: string }>;
}

export const EntityOverviewComponents: React.FC<EntityOverviewComponentsProps> = ({
  unit,
  profile,
  collegeProfile,
  data,
  isRtl,
  onNavigateSubTab,
  entitySpecificHighlights = []
}) => {
  const submissionsReady = data.submissionsState.status === 'success';
  const findingsReady = data.findingsState.status === 'success';
  const policiesReady = data.policiesState.status === 'success';
  const reportsReady = data.reportsState.status === 'success';

  const openFindingsCount = findingsReady
    ? data.unitFindings.filter((f) => f.status !== 'Closed' && f.status !== 'Verified').length
    : null;
  const overdueFindingsCount = findingsReady
    ? data.unitFindings.filter((f) => f.isOverdue).length
    : 0;
  const pendingSubmissionsCount = submissionsReady
    ? data.unitSubmissions.filter(
        (s) => s.status === 'Pending' || s.status === 'Requested' || s.status === 'ReturnedForCorrection'
      ).length
    : null;

  return (
    <div data-testid="v2-overview-summary" className="space-y-4">
      {(profile.specialNoticeAr || profile.specialNoticeEn) && (
        <div className="p-3.5 rounded-xl bg-amber-50 border border-amber-200 text-amber-950 text-xs flex items-start gap-2.5">
          <AlertTriangle className="w-4 h-4 text-amber-700 shrink-0 mt-0.5" />
          <div>{isRtl ? profile.specialNoticeAr : profile.specialNoticeEn}</div>
        </div>
      )}

      {/* Truthful KPI Strip */}
      <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-3">
        <button
          type="button"
          onClick={() => onNavigateSubTab('audits')}
          className="text-start p-3.5 rounded-xl bg-white border border-slate-200 hover:border-zu-primary transition-colors"
        >
          <div className="text-[11px] text-slate-500">{isRtl ? 'التدقيقات المعزولة' : 'Scoped Audits'}</div>
          <div className="text-xl font-bold text-slate-900 mt-1">{data.unitAudits.length}</div>
        </button>

        <button
          type="button"
          onClick={() => onNavigateSubTab('checklist')}
          className="text-start p-3.5 rounded-xl bg-white border border-slate-200 hover:border-zu-primary transition-colors"
        >
          <div className="text-[11px] text-slate-500">{isRtl ? 'مجالات الدليل' : 'Guide Domains'}</div>
          <div className="text-xl font-bold text-slate-900 mt-1">
            {data.catalog ? data.catalog.domains.length : '—'}
          </div>
        </button>

        <button
          type="button"
          onClick={() => onNavigateSubTab('submissions')}
          className="text-start p-3.5 rounded-xl bg-white border border-slate-200 hover:border-zu-primary transition-colors"
        >
          <div className="text-[11px] text-slate-500">{isRtl ? 'تسليمات بانتظار الإجراء' : 'Pending Submissions'}</div>
          <div className="text-xl font-bold text-slate-900 mt-1">
            {pendingSubmissionsCount === null ? '—' : pendingSubmissionsCount}
          </div>
        </button>

        <button
          type="button"
          onClick={() => onNavigateSubTab('findings')}
          className="text-start p-3.5 rounded-xl bg-white border border-slate-200 hover:border-zu-primary transition-colors"
        >
          <div className="text-[11px] text-slate-500">{isRtl ? 'ملاحظات مفتوحة' : 'Open Findings'}</div>
          <div className="text-xl font-bold text-slate-900 mt-1">
            {openFindingsCount === null ? '—' : openFindingsCount}
            {overdueFindingsCount > 0 && (
              <span className="ms-1.5 text-[11px] font-semibold text-rose-700">
                ({overdueFindingsCount} {isRtl ? 'متأخرة' : 'overdue'})
              </span>
            )}
          </div>
        </button>

        <button
          type="button"
          onClick={() => onNavigateSubTab('policies')}
          className="text-start p-3.5 rounded-xl bg-white border border-slate-200 hover:border-zu-primary transition-colors"
        >
          <div className="text-[11px] text-slate-500">{isRtl ? 'السياسات المرتبطة' : 'Unit Policies'}</div>
          <div className="text-xl font-bold text-slate-900 mt-1">
            {!policiesReady || data.policiesUnavailableForRole ? '—' : data.unitPolicies.length}
          </div>
        </button>

        <button
          type="button"
          onClick={() => onNavigateSubTab('reports')}
          className="text-start p-3.5 rounded-xl bg-white border border-slate-200 hover:border-zu-primary transition-colors"
        >
          <div className="text-[11px] text-slate-500">{isRtl ? 'التقارير الرسمية' : 'Official Reports'}</div>
          <div className="text-xl font-bold text-slate-900 mt-1">
            {!reportsReady ? '—' : data.unitReports.length}
          </div>
        </button>
      </div>

      {/* Entity Identity & Operational Focus */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
        <div className="p-4 rounded-xl bg-white border border-slate-200 space-y-2 text-xs">
          <div className="font-bold text-slate-900 flex items-center gap-1.5">
            <Info className="w-4 h-4 text-zu-primary" />
            <span>{isRtl ? 'التركيز الرقابي والأدلة المطلوبة' : 'Operational Audit & Evidence Focus'}</span>
          </div>
          <p className="text-slate-700 leading-relaxed">
            {isRtl
              ? collegeProfile?.academicFocusAr || profile.evidenceFocusAr
              : collegeProfile?.academicFocusEn || profile.evidenceFocusEn}
          </p>
          {collegeProfile && (
            <p className="text-slate-600 pt-1 border-t border-slate-100">
              <strong>{isRtl ? 'الأدلة المحورية: ' : 'Key Evidence: '}</strong>
              {isRtl ? collegeProfile.evidenceEmphasisAr : collegeProfile.evidenceEmphasisEn}
            </p>
          )}
        </div>

        <div className="p-4 rounded-xl bg-white border border-slate-200 space-y-2 text-xs">
          <div className="font-bold text-slate-900">
            {isRtl ? 'محور التقرير الرسمي للجهة' : 'Entity Report Emphasis'}
          </div>
          <p className="text-slate-700 leading-relaxed">
            {isRtl ? profile.reportSectionEmphasisAr : profile.reportSectionEmphasisEn}
          </p>

          {entitySpecificHighlights.length > 0 && (
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 pt-2 border-t border-slate-100">
              {entitySpecificHighlights.map((h, idx) => (
                <div key={idx} className="p-2 rounded-lg bg-slate-50 border border-slate-200/80">
                  <div className="text-[10px] text-slate-500">{isRtl ? h.labelAr : h.labelEn}</div>
                  <div className="font-semibold text-slate-800 mt-0.5">{isRtl ? h.valueAr : h.valueEn}</div>
                </div>
              ))}
            </div>
          )}

          <div className="flex flex-wrap gap-2 pt-2">
            <button
              type="button"
              onClick={() => onNavigateSubTab('audits')}
              className="px-3 py-1.5 rounded-lg bg-slate-100 hover:bg-slate-200 text-slate-800 font-semibold inline-flex items-center gap-1"
            >
              <span>{isRtl ? 'إدارة التدقيقات' : 'Open Audits'}</span>
              <ArrowUpRight className="w-3.5 h-3.5" />
            </button>
            <button
              type="button"
              onClick={() => onNavigateSubTab('checklist')}
              className="px-3 py-1.5 rounded-lg bg-slate-100 hover:bg-slate-200 text-slate-800 font-semibold inline-flex items-center gap-1"
            >
              <span>{isRtl ? 'استعراض قائمة التحقق' : 'Open Checklist'}</span>
              <ArrowUpRight className="w-3.5 h-3.5" />
            </button>
          </div>
        </div>
      </div>

      <div className="text-[11px] text-slate-400 font-mono">
        {unit.code} · {unit.unitType} · {isRtl ? 'بيانات معزولة من الخادم' : 'Live Backend-Scoped Data'}
      </div>
    </div>
  );
};
