import React from 'react';
import { FolderOpen, Inbox, ShieldCheck } from 'lucide-react';
import type {
  AuditItem,
  OrganizationalUnit,
  SubmissionRequestSummaryDto,
  UserProfile,
  V2CrossEntityEvidenceOverviewDto
} from '../../types/api';
import { UnitSubmissionsWorkspace } from '../../components/submissions/UnitSubmissionsWorkspace';
import type { DomainLoadState } from '../registry/entityWorkspaceTypes';
import { DomainStatusBanner } from './DomainStatusBanner';

interface EntityEvidenceComponentsProps {
  unit: OrganizationalUnit;
  unitSubmissions: SubmissionRequestSummaryDto[];
  submissionsState: DomainLoadState<SubmissionRequestSummaryDto[]>;
  unitEvidence: V2CrossEntityEvidenceOverviewDto | null;
  evidenceState: DomainLoadState<V2CrossEntityEvidenceOverviewDto | null>;
  unitAudits: AuditItem[];
  isRtl: boolean;
  isQualityManager: boolean;
  isRepresentative?: boolean;
  currentUser?: UserProfile | null;
  onRetry?: () => void;
  onOpenEvidenceWorkspace?: (audit: AuditItem) => void;
}

export const EntityEvidenceComponents: React.FC<EntityEvidenceComponentsProps> = ({
  unit,
  unitSubmissions,
  submissionsState,
  unitEvidence,
  evidenceState,
  unitAudits,
  isRtl,
  isQualityManager,
  isRepresentative = false,
  currentUser,
  onRetry,
  onOpenEvidenceWorkspace
}) => {
  if (isRepresentative && !isQualityManager && currentUser) {
    return (
      <div data-testid={`unit-submissions-panel-${unit.code}`} className="space-y-4">
        <UnitSubmissionsWorkspace unit={unit} currentUser={currentUser} isRtl={isRtl} />
      </div>
    );
  }

  return (
    <div data-testid="v2-evidence-submissions-panel" className="space-y-4">
      <div className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-3">
        <div className="flex items-center justify-between gap-2">
          <h3 className="text-sm font-bold text-slate-900 flex items-center gap-2">
            <ShieldCheck className="w-4 h-4 text-zu-primary" />
            <span>{isRtl ? 'حالة الأدلة والتحقق الأمني للوحدة' : 'Unit Evidence & Scan Integrity Overview'}</span>
          </h3>
          <span className="text-xs font-mono text-slate-500">{unit.code}</span>
        </div>

        {evidenceState.status !== 'success' || !unitEvidence ? (
          <DomainStatusBanner status={evidenceState.status} isRtl={isRtl} onRetry={onRetry} />
        ) : (
          <>
            <div className="grid grid-cols-2 sm:grid-cols-3 gap-2.5 text-xs">
              <div className="p-3 rounded-lg bg-slate-50 border border-slate-200">
                <div className="text-slate-500">{isRtl ? 'إجمالي الوثائق' : 'Total Documents'}</div>
                <div className="text-base font-bold text-slate-900 mt-0.5">{unitEvidence.totalDocuments}</div>
              </div>
              <div className="p-3 rounded-lg bg-emerald-50/70 border border-emerald-200">
                <div className="text-emerald-800">{isRtl ? 'إصدارات مفحوصة ومعتمدة' : 'Verified Versions'}</div>
                <div className="text-base font-bold text-emerald-900 mt-0.5">{unitEvidence.totalVerifiedVersions}</div>
              </div>
              <div className="p-3 rounded-lg bg-amber-50/70 border border-amber-200">
                <div className="text-amber-800">{isRtl ? 'بنود بأدلة ناقصة' : 'Missing Evidence Items'}</div>
                <div className="text-base font-bold text-amber-900 mt-0.5">{unitEvidence.totalMissingQuestions}</div>
              </div>
            </div>

            {onOpenEvidenceWorkspace && unitAudits.length > 0 && (
              <div className="flex flex-wrap gap-2 pt-1">
                {unitAudits.map((audit) => (
                  <button
                    key={audit.id}
                    type="button"
                    onClick={() => onOpenEvidenceWorkspace(audit)}
                    className="px-3 py-1.5 rounded-lg border border-slate-200 bg-slate-50 hover:bg-slate-100 text-xs font-semibold text-slate-800 inline-flex items-center gap-1.5"
                  >
                    <FolderOpen className="w-3.5 h-3.5 text-zu-primary" />
                    <span>{audit.id.slice(0, 8)}</span>
                  </button>
                ))}
              </div>
            )}
          </>
        )}
      </div>

      <div className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-3">
        <h3 className="text-sm font-bold text-slate-900 flex items-center gap-2">
          <Inbox className="w-4 h-4 text-zu-primary" />
          <span>{isRtl ? 'طلبات التسليم للوحدة' : 'Unit Submission Requests'}</span>
        </h3>

        {submissionsState.status !== 'success' ? (
          <DomainStatusBanner status={submissionsState.status} isRtl={isRtl} onRetry={onRetry} />
        ) : unitSubmissions.length === 0 ? (
          <DomainStatusBanner status="success" isRtl={isRtl} />
        ) : (
          <div className="divide-y divide-slate-100">
            {unitSubmissions.map((sub) => (
              <div key={sub.id} className="py-3 flex flex-wrap items-center justify-between gap-2 text-xs">
                <div>
                  <div className="font-semibold text-slate-900">{sub.title}</div>
                  <div className="text-slate-500 font-mono text-[11px]">
                    {sub.unitCode} · {sub.auditStatus}
                  </div>
                </div>
                <span className="px-2.5 py-0.5 rounded-full bg-slate-100 border border-slate-200 font-semibold text-slate-700">
                  {sub.status}
                </span>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
};
