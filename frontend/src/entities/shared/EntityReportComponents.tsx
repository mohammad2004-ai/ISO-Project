import React from 'react';
import { BarChart3 } from 'lucide-react';
import type { AuditItem, OrganizationalUnit, V2CrossEntityReportItemDto } from '../../types/api';

interface EntityReportComponentsProps {
  unit: OrganizationalUnit;
  unitReports: V2CrossEntityReportItemDto[];
  unitAudits: AuditItem[];
  isRtl: boolean;
  isQualityManager: boolean;
  onOpenReport?: (audit: AuditItem) => void;
}

export const EntityReportComponents: React.FC<EntityReportComponentsProps> = ({
  unit,
  unitReports,
  unitAudits,
  isRtl,
  isQualityManager,
  onOpenReport
}) => {
  if (!isQualityManager) {
    return (
      <div className="bg-white rounded-xl border border-slate-200 p-6 text-xs text-slate-600">
        {isRtl
          ? 'تُصدر وتُعتمد تقارير التدقيق الرسمية ذات الأقسام العشرة عبر مدير الجودة.'
          : 'Official 10-section audit reports are issued and finalized by the Quality Manager.'}
      </div>
    );
  }

  return (
    <div data-testid="v2-entity-reports-panel" className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-sm font-bold text-slate-900 flex items-center gap-2">
          <BarChart3 className="w-4 h-4 text-zu-primary" />
          <span>{isRtl ? `التقارير الرسمية — ${unit.nameAr}` : `Official Reports — ${unit.nameEn || unit.nameAr}`}</span>
        </h3>
        <span className="text-xs font-mono text-slate-500">{unitReports.length}</span>
      </div>

      {unitReports.length === 0 ? (
        <div className="p-6 rounded-xl bg-slate-50 border border-dashed border-slate-300 text-center text-xs text-slate-500">
          {isRtl ? 'لا توجد تقارير تدقيق رسمية لهذه الجهة بعد.' : 'No official audit reports generated for this unit yet.'}
        </div>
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
