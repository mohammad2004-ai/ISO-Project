import React from 'react';
import { AlertCircle } from 'lucide-react';
import type { OrganizationalUnit, V2CrossEntityFindingDto } from '../../types/api';
import type { DomainLoadState } from '../registry/entityWorkspaceTypes';
import { DomainStatusBanner } from './DomainStatusBanner';

interface EntityFindingsComponentsProps {
  unit: OrganizationalUnit;
  unitFindings: V2CrossEntityFindingDto[];
  findingsState: DomainLoadState<V2CrossEntityFindingDto[]>;
  isRtl: boolean;
  isQualityManager: boolean;
  onRetry?: () => void;
}

export const EntityFindingsComponents: React.FC<EntityFindingsComponentsProps> = ({
  unit,
  unitFindings,
  findingsState,
  isRtl,
  isQualityManager,
  onRetry
}) => {
  if (!isQualityManager) {
    return (
      <DomainStatusBanner
        status="unsupported"
        isRtl={isRtl}
        unsupportedTextAr="تُدار الملاحظات الرسمية وإجراءات التحقق والإغلاق من خلال مدير الجودة وفق صلاحيات الحوكمة المعتمدة."
        unsupportedTextEn="Official audit findings, CAP verification, and closure decisions are governed by the Quality Manager."
      />
    );
  }

  return (
    <div data-testid="v2-entity-findings-panel" className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-sm font-bold text-slate-900">
          {isRtl ? `الملاحظات والإجراءات التصحيحية — ${unit.nameAr}` : `Findings & Corrective Actions — ${unit.nameEn || unit.nameAr}`}
        </h3>
        <span className="text-xs font-mono text-slate-500">
          {findingsState.status === 'success' ? unitFindings.length : '—'}
        </span>
      </div>

      {findingsState.status !== 'success' ? (
        <DomainStatusBanner status={findingsState.status} isRtl={isRtl} onRetry={onRetry} />
      ) : unitFindings.length === 0 ? (
        <DomainStatusBanner
          status="success"
          isRtl={isRtl}
          emptyTextAr="لا توجد ملاحظات مسجلة لهذه الجهة."
          emptyTextEn="No findings recorded for this entity."
        />
      ) : (
        <div className="space-y-2.5">
          {unitFindings.map((f) => (
            <div key={f.findingId} className="p-3.5 rounded-xl border border-slate-200 bg-slate-50/40 text-xs space-y-1">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="font-bold text-slate-900 flex items-center gap-2">
                  <span className="font-mono text-zu-primary">{f.clauseReference || f.findingId.slice(0, 8)}</span>
                  <span>{isRtl ? f.descriptionAr : f.descriptionEn || f.descriptionAr}</span>
                </div>
                <div className="flex items-center gap-1.5">
                  <span className="px-2 py-0.5 rounded-full bg-slate-100 border border-slate-200 font-semibold text-slate-700">
                    {f.status}
                  </span>
                  {f.isOverdue && (
                    <span className="px-2 py-0.5 rounded-full bg-rose-100 border border-rose-200 font-semibold text-rose-800 inline-flex items-center gap-1">
                      <AlertCircle className="w-3 h-3" />
                      {isRtl ? 'متأخر عن الموعد' : 'Overdue'}
                    </span>
                  )}
                </div>
              </div>
              <div className="text-slate-500 flex flex-wrap gap-3">
                <span>{f.unitCode}</span>
                <span>{f.severity}</span>
                <span>CAP: {f.capStatus}</span>
                {f.responseDueDate && (
                  <span>
                    {isRtl ? 'تاريخ الاستحقاق: ' : 'Due: '}
                    {new Date(f.responseDueDate).toLocaleDateString()}
                  </span>
                )}
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
};
