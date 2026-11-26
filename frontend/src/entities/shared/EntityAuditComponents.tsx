import React from 'react';
import type { AuditItem, OrganizationalUnit } from '../../types/api';
import type { EntityWorkspaceCallbacks } from '../registry/entityWorkspaceTypes';

interface EntityAuditComponentsProps extends EntityWorkspaceCallbacks {
  unit: OrganizationalUnit;
  unitAudits: AuditItem[];
  isRtl: boolean;
  isQualityManager: boolean;
}

export const EntityAuditComponents: React.FC<EntityAuditComponentsProps> = ({
  unit,
  unitAudits,
  isRtl,
  isQualityManager,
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
}) => {
  return (
    <div data-testid="v2-operational-panel" className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h3 className="text-sm font-bold text-slate-900">
            {isRtl ? `سجل التدقيقات المعزولة — ${unit.nameAr} (${unit.code})` : `Scoped Audits — ${unit.nameEn || unit.nameAr} (${unit.code})`}
          </h3>
          <p className="text-xs text-slate-500 mt-0.5">
            {isRtl
              ? `عدد عمليات التدقيق المعزولة لهذه الوحدة: ${unitAudits.length}`
              : `Isolated audits for this unit: ${unitAudits.length}`}
          </p>
        </div>

        {isQualityManager && onScheduleForUnit && (
          <button
            type="button"
            onClick={() => onScheduleForUnit(unit.id)}
            className="px-3.5 py-2 rounded-lg bg-zu-primary hover:bg-zu-primary-dark text-white text-xs font-semibold"
          >
            {isRtl ? '+ جدولة تدقيق جديد' : '+ Schedule New Audit'}
          </button>
        )}
      </div>

      {unitAudits.length === 0 ? (
        <div className="p-6 rounded-xl bg-slate-50 border border-dashed border-slate-300 text-center text-xs text-slate-500">
          {isRtl
            ? 'لا توجد عمليات تدقيق مسجلة لهذه الجهة حالياً.'
            : 'No audits are currently recorded for this institutional unit.'}
        </div>
      ) : (
        <div className="space-y-3">
          {unitAudits.map((audit) => (
            <div
              key={audit.id}
              data-testid={`v2-audit-card-${audit.id}`}
              className="p-4 rounded-xl border border-slate-200 bg-slate-50/40 flex flex-col lg:flex-row lg:items-center justify-between gap-3"
            >
              <div className="space-y-1">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-mono text-xs font-bold text-slate-900">{audit.id.slice(0, 8)}</span>
                  <span className="px-2 py-0.5 rounded-full text-[11px] font-semibold bg-blue-100 text-blue-800">
                    {audit.currentStatus}
                  </span>
                  <span className="text-[11px] text-slate-500 font-mono">{audit.organizationalUnitCode}</span>
                </div>
                <div className="text-xs text-slate-600">
                  {audit.standardTitleAr || audit.standardCode || 'ISO'} ·{' '}
                  {new Date(audit.startDate).toLocaleDateString()} — {new Date(audit.endDate).toLocaleDateString()}
                </div>
              </div>

              <div className="flex flex-wrap gap-1.5 text-xs">
                {isQualityManager && audit.currentStatus === 'Draft' && onPromoteAudit && (
                  <button
                    type="button"
                    onClick={() => onPromoteAudit(audit)}
                    className="px-2.5 py-1.5 rounded-lg bg-indigo-600 text-white font-semibold"
                  >
                    {isRtl ? 'اعتماد T-01' : 'Promote'}
                  </button>
                )}
                {isQualityManager && audit.currentStatus === 'Ready' && onStartEvidenceCollection && (
                  <button
                    type="button"
                    onClick={() => onStartEvidenceCollection(audit)}
                    className="px-2.5 py-1.5 rounded-lg bg-sky-600 text-white font-semibold"
                  >
                    {isRtl ? 'بدء جمع الأدلة' : 'Start Evidence'}
                  </button>
                )}
                {onOpenScope && (
                  <button
                    type="button"
                    onClick={() => onOpenScope(audit)}
                    className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 font-semibold text-slate-700"
                  >
                    {isRtl ? 'النطاق' : 'Scope'}
                  </button>
                )}
                {onOpenChecklist && (
                  <button
                    type="button"
                    onClick={() => onOpenChecklist(audit)}
                    className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 font-semibold text-slate-700"
                  >
                    {isRtl ? 'قائمة التحقق' : 'Checklist'}
                  </button>
                )}
                {onOpenEvidenceWorkspace && (
                  <button
                    type="button"
                    onClick={() => onOpenEvidenceWorkspace(audit)}
                    className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 font-semibold text-slate-700"
                  >
                    {isRtl ? 'الأدلة' : 'Evidence'}
                  </button>
                )}
                {onOpenFindings && (
                  <button
                    type="button"
                    onClick={() => onOpenFindings(audit)}
                    className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 font-semibold text-slate-700"
                  >
                    {isRtl ? 'الملاحظات' : 'Findings'}
                  </button>
                )}
                {isQualityManager && onV1Transition && (
                  <button
                    type="button"
                    onClick={() => onV1Transition(audit)}
                    className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 font-semibold text-slate-700"
                  >
                    {isRtl ? 'الانتقال' : 'Transition'}
                  </button>
                )}
                {isQualityManager && onOpenAiReview && (
                  <button
                    type="button"
                    onClick={() => onOpenAiReview(audit)}
                    className="px-2.5 py-1.5 rounded-lg border border-purple-200 bg-purple-50 hover:bg-purple-100 font-semibold text-purple-800"
                  >
                    {isRtl ? 'مساعد الذكاء (استشاري)' : 'AI Advisory'}
                  </button>
                )}
                {onOpenReport && (
                  <button
                    type="button"
                    onClick={() => onOpenReport(audit)}
                    className="px-2.5 py-1.5 rounded-lg bg-slate-800 text-white font-semibold"
                  >
                    {isRtl ? 'التقرير' : 'Report'}
                  </button>
                )}
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
};
