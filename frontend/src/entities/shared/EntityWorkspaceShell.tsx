import React from 'react';
import {
  BarChart3,
  BookOpen,
  Building2,
  ClipboardCheck,
  FileCheck2,
  FileText,
  Inbox,
  LayoutDashboard,
  RefreshCw,
  ShieldCheck
} from 'lucide-react';
import type { OrganizationalUnit, V2EntityProfileDescriptor } from '../../types/api';
import type { CollegeProfileMetadata } from '../collegeProfiles';
import type { EntityExperienceConfig } from '../entityExperiences';
import type { EntityWorkspaceSubTab } from '../registry/entityWorkspaceTypes';

interface EntityWorkspaceShellProps {
  unit: OrganizationalUnit;
  profile: EntityExperienceConfig;
  collegeProfile?: CollegeProfileMetadata;
  profileDescriptor?: V2EntityProfileDescriptor | null;
  isRtl: boolean;
  isQualityManager: boolean;
  isRepresentative?: boolean;
  subTab: EntityWorkspaceSubTab;
  onSubTabChange: (tab: EntityWorkspaceSubTab) => void;
  onRefresh?: () => void;
  onScheduleForUnit?: (unitId: string) => void;
  children: React.ReactNode;
}

export const EntityWorkspaceShell: React.FC<EntityWorkspaceShellProps> = ({
  unit,
  profile,
  collegeProfile,
  profileDescriptor,
  isRtl,
  isQualityManager,
  isRepresentative = false,
  subTab,
  onSubTabChange,
  onRefresh,
  onScheduleForUnit,
  children
}) => {
  const displayName = isRtl
    ? collegeProfile?.officialNameAr || unit.nameAr
    : collegeProfile?.officialNameEn || unit.nameEn || unit.nameAr;

  const subTabs: Array<{ id: EntityWorkspaceSubTab; labelAr: string; labelEn: string; icon: React.ReactNode }> = [
    { id: 'overview', labelAr: 'نظرة عامة', labelEn: 'Overview', icon: <LayoutDashboard className="w-3.5 h-3.5" /> },
    { id: 'audits', labelAr: 'التدقيقات', labelEn: 'Audits', icon: <ClipboardCheck className="w-3.5 h-3.5" /> },
    { id: 'checklist', labelAr: 'قائمة التحقق والأدلة', labelEn: 'Checklist & Guide', icon: <BookOpen className="w-3.5 h-3.5" /> },
    { id: 'submissions', labelAr: 'التسليمات والأدلة', labelEn: 'Submissions & Evidence', icon: <Inbox className="w-3.5 h-3.5" /> },
    { id: 'findings', labelAr: 'الملاحظات والتصحيح', labelEn: 'Findings & CAP', icon: <FileCheck2 className="w-3.5 h-3.5" /> },
    { id: 'policies', labelAr: 'السياسات', labelEn: 'Policies', icon: <FileText className="w-3.5 h-3.5" /> },
    { id: 'reports', labelAr: 'التقارير', labelEn: 'Reports', icon: <BarChart3 className="w-3.5 h-3.5" /> }
  ];

  return (
    <div
      data-testid={`dedicated-workspace-${unit.code}`}
      dir={isRtl ? 'rtl' : 'ltr'}
      className="space-y-4"
    >
      <div
        className={`rounded-xl border p-4 sm:p-5 bg-white shadow-xs ${
          collegeProfile ? collegeProfile.accentBorder : 'border-slate-200'
        }`}
      >
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="space-y-1.5">
            <div className="flex flex-wrap items-center gap-2">
              <span
                className={`inline-flex items-center gap-1.5 px-2.5 py-0.5 rounded-full text-[11px] font-bold border ${profile.badgeClass}`}
              >
                <Building2 className="w-3.5 h-3.5" />
                <span className="font-mono">{unit.code}</span>
              </span>
              {collegeProfile && (
                <span className="px-2.5 py-0.5 rounded-full text-[11px] font-semibold bg-indigo-50 text-indigo-800 border border-indigo-200">
                  {isRtl ? collegeProfile.clusterLabelAr : collegeProfile.clusterLabelEn}
                </span>
              )}
              <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-medium bg-slate-100 text-slate-700 border border-slate-200">
                <ShieldCheck className="w-3 h-3" />
                {isRepresentative && !isQualityManager
                  ? isRtl
                    ? 'بيئة ممثل الجهة المعزولة'
                    : 'Isolated Representative Scope'
                  : isRtl
                    ? 'إدارة مدير الجودة — نطاق الجهة'
                    : 'QM Governance — Scoped Entity'}
              </span>
              {profileDescriptor && (
                <span className="text-[11px] text-slate-500 font-mono">
                  {profileDescriptor.expectedTotalDomains}D · {profileDescriptor.expectedTotalQuestions}Q · {profileDescriptor.expectedTotalEvidenceItems}E
                </span>
              )}
            </div>

            <h2 className="text-lg sm:text-xl font-bold text-slate-900">{displayName}</h2>
            <p className="text-xs text-slate-600">
              {isRtl ? profile.workspaceSubtitleAr : profile.workspaceSubtitleEn}
            </p>
            <div className="text-[11px] text-slate-500 flex flex-wrap gap-x-4 gap-y-1 pt-0.5">
              <span>
                <strong>{isRtl ? 'المسؤول المؤسسي: ' : 'Governance Owner: '}</strong>
                {isRtl
                  ? collegeProfile?.deanTitleAr || profile.governanceOwnerAr
                  : collegeProfile?.deanTitleEn || profile.governanceOwnerEn}
              </span>
              <span className="font-mono text-slate-400">ID: {unit.id.slice(0, 8)}</span>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {onRefresh && (
              <button
                type="button"
                onClick={onRefresh}
                data-testid={`workspace-refresh-${unit.code}`}
                className="px-3 py-1.5 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 text-xs font-semibold text-slate-700 flex items-center gap-1.5"
              >
                <RefreshCw className="w-3.5 h-3.5" />
                <span>{isRtl ? 'تحديث' : 'Refresh'}</span>
              </button>
            )}
            {isQualityManager && onScheduleForUnit && (
              <button
                type="button"
                data-testid={`v2-schedule-audit-${unit.code}`}
                onClick={() => onScheduleForUnit(unit.id)}
                className="px-3.5 py-1.5 rounded-lg bg-zu-primary hover:bg-zu-primary-dark text-white text-xs font-semibold shadow-xs"
              >
                {isRtl ? '+ جدولة تدقيق للوحدة' : '+ Schedule Unit Audit'}
              </button>
            )}
          </div>
        </div>

        {/* Dedicated Entity Workflow Bar */}
        <div className="mt-4 pt-3 border-t border-slate-100 grid grid-cols-2 lg:grid-cols-4 gap-2">
          {profile.workflowSteps.map((step) => (
            <div key={step.code} className="p-2.5 rounded-lg bg-slate-50 border border-slate-200/80 text-xs">
              <div className="flex items-center justify-between gap-1">
                <span className="font-mono text-[10px] font-bold text-indigo-700">{step.code}</span>
                <span className="text-[10px] text-slate-500">{isRtl ? step.ownerAr : step.ownerEn}</span>
              </div>
              <div className="font-semibold text-slate-800 mt-0.5 line-clamp-1">
                {isRtl ? step.titleAr : step.titleEn}
              </div>
            </div>
          ))}
        </div>

        {/* Workspace Sub-Navigation */}
        <div className="mt-4 flex flex-wrap gap-1.5 border-t border-slate-100 pt-3">
          {subTabs.map((tab) => (
            <button
              key={tab.id}
              type="button"
              data-testid={`v2-subtab-${tab.id}`}
              onClick={() => onSubTabChange(tab.id)}
              className={`px-3 py-1.5 rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors ${
                subTab === tab.id
                  ? 'bg-zu-primary text-white shadow-xs'
                  : 'bg-slate-100 text-slate-700 hover:bg-slate-200/70'
              }`}
            >
              {tab.icon}
              <span>{isRtl ? tab.labelAr : tab.labelEn}</span>
            </button>
          ))}
        </div>
      </div>

      {children}
    </div>
  );
};
