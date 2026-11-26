import React from 'react';
import { BarChart3 } from 'lucide-react';
import type { AuditItem, OrganizationalUnit, V2CrossEntityReportItemDto } from '../../types/api';
import type { DomainLoadState } from '../registry/entityWorkspaceTypes';
import { DomainStatusBanner } from './DomainStatusBanner';

interface EntityReportComponentsProps {
  unit: OrganizationalUnit;
  unitReports: V2CrossEntityReportItemDto[];
  reportsState: DomainLoadState<V2CrossEntityReportItemDto[]>;
  unitAudits: AuditItem[];
  isRtl: boolean;
  isQualityManager: boolean;
  onRetry?: () => void;
  onOpenReport?: (audit: AuditItem) => void;
}

export const EntityReportComponents: React.FC<EntityReportComponentsProps> = ({
  unit,
  unitReports,
  reportsState,
  unitAudits,
  isRtl,
  isQualityManager,
  onRetry,
  onOpenReport
}) => {
  if (!isQualityManager) {
    return (
      <DomainStatusBanner
        status="unsupported"
        isRtl={isRtl}
        unsupportedTextAr="تُصدر وتُعتمد تقارير التدقيق الرسمية ذات الأقسام العشرة عبر مدير الجودة."
        unsupportedTextEn="Official 10-section audit reports are issued and finalized by the Quality Manager."
      />
    );
  }

  return (
    <div data-testid="v2-entity-reports-panel" className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-sm font-bold text-slate-900 flex items-center gap-2">
          <BarChart3 className="w-4 h-4 text-zu-primary" />
          <span>{isRtl ? `التقارير الرسمية — ${unit.nameAr}` : `Official Reports — ${unit.nameEn || unit.nameAr}`}</span>
        </h3>
        <span className="text-xs font-mono text-slate-500">
          {reportsState.status === 'success' ? unitReports.length : '—'}
        </span>
      </div>

      {reportsState.status !== 'success' ? (
        <DomainStatusBanner status={reportsState.status} isRtl={isRtl} onRetry={onRetry} />
      ) : unitReports.length === 0 ? (
        <DomainStatusBanner status="success" isRtl={isRtl} />
      ) : (
        <div className="divide-y divide-slate-100">
          {unitReports.map((r) => {
            const matchedAudit = unitAudits.find((a) => a.id === r.auditId);
            return (
              <div key={r.auditId} className="py-3 flex flex-wrap items-center justify-between gap-2 text-xs">
                <div>
                  <div className="font-bold text-slate-900">
                    <span className="font-mono text-zu-primary me-2">{r.standardCode}</span>
                    <span>{r.isFinalized ? (isRtl ? 'معتمد نهائياً' : 'Finalized') : r.auditStatus}</span>
                  </div>
                  <div className="text-slate-500 mt-0.5">
                    {r.finalComplianceRating || '—'} · {new Date(r.finalizedAtUtc || r.endDate).toLocaleDateString()}
                  </div>
                </div>
                {matchedAudit && onOpenReport && (
                  <button
                    type="button"
                    onClick={() => onOpenReport(matchedAudit)}
                    className="px-3 py-1.5 rounded-lg bg-slate-800 text-white font-semibold"
                  >
                    {isRtl ? 'فتح التقرير' : 'Open Report'}
                  </button>
                )}
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
};
