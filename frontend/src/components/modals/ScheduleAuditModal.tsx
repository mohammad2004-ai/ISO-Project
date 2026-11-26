import React from 'react';
import { X, AlertCircle } from 'lucide-react';
import type { OrganizationalUnit, IsoStandard, CandidateUser, AuditCycle } from '../../types/api';
import { isOperationalEntityUnit } from '../../entities/entityExperiences';

export interface ScheduleAuditModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSubmit: (e: React.FormEvent) => void;
  units: OrganizationalUnit[];
  standards: IsoStandard[];
  candidates: CandidateUser[];
  auditCycles: AuditCycle[];
  schedUnitId: string;
  setSchedUnitId: (val: string) => void;
  schedStandardId: string;
  setSchedStandardId: (val: string) => void;
  schedCycleId: string;
  setSchedCycleId: (val: string) => void;
  schedStartDate: string;
  setSchedStartDate: (val: string) => void;
  schedEndDate: string;
  setSchedEndDate: (val: string) => void;
  schedAuditorId: string;
  setSchedAuditorId: (val: string) => void;
  schedScope: string;
  setSchedScope: (val: string) => void;
  schedError: string | null;
  schedSubmitting: boolean;
  isRtl: boolean;
}

export const ScheduleAuditModal: React.FC<ScheduleAuditModalProps> = ({
  isOpen,
  onClose,
  onSubmit,
  units,
  standards,
  candidates,
  auditCycles,
  schedUnitId,
  setSchedUnitId,
  schedStandardId,
  setSchedStandardId,
  schedCycleId,
  setSchedCycleId,
  schedStartDate,
  setSchedStartDate,
  schedEndDate,
  setSchedEndDate,
  schedAuditorId,
  setSchedAuditorId,
  schedScope,
  setSchedScope,
  schedError,
  schedSubmitting,
  isRtl,
}) => {
  if (!isOpen) return null;

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-xl border border-zu-border w-full max-w-lg overflow-hidden animate-in fade-in zoom-in-95 duration-150">
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
          <div>
            <h3 className="text-sm font-bold text-zu-text">
              {isRtl ? 'جدولة عملية تدقيق إداري جديدة' : 'Schedule New Administrative Audit'}
            </h3>
            <p className="text-xs text-zu-text-muted">
              {isRtl ? 'حصر الصلاحية لمدير الجودة بموجب سياسة جامعة الزرقاء' : 'Restricted to Quality Manager authority'}
            </p>
          </div>

          <button 
            type="button"
            onClick={onClose}
            className="text-zu-text-muted hover:text-zu-text p-1 rounded-md"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={onSubmit} className="p-6 space-y-4 text-xs">
          {auditCycles.length === 0 && (
            <div className="p-3 rounded-lg bg-amber-50 border border-amber-200 text-amber-800 text-[11px] leading-relaxed flex items-center gap-2">
              <AlertCircle className="w-4 h-4 text-amber-600 shrink-0" />
              <span>
                {isRtl 
                  ? 'تنبيه: لا توجد دورة تدقيق مؤسسية نشطة أو تعذر تحميل الدورات. لا يمكن جدولة تدقيق جديد بدون دورة معتمدة.' 
                  : 'Warning: No active audit cycle found or failed to load cycles. Cannot schedule an audit without an approved cycle.'}
              </span>
            </div>
          )}

          {schedError && (
            <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-800">
              {schedError}
            </div>
          )}

          {/* Audit Cycle Selector */}
          <div>
            <label className="font-bold text-zu-text block mb-1">
              {isRtl ? 'دورة التدقيق المؤسسية:' : 'Institutional Audit Cycle:'}
            </label>
            <select
              value={schedCycleId}
              onChange={e => setSchedCycleId(e.target.value)}
              required
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:outline-zu-primary"
            >
              <option value="" disabled>
                {isRtl ? '— اختر دورة التدقيق المؤسسية —' : '— Select Institutional Audit Cycle —'}
              </option>
              {auditCycles.map(c => (
                <option key={c.id} value={c.id}>
                  {isRtl ? c.nameAr : c.nameEn} ({c.code}){c.isActive ? (isRtl ? ' — [نشطة]' : ' — [Active]') : ''}
                </option>
              ))}
            </select>
          </div>

          {/* Target Organizational Unit */}
          <div>
            <label className="font-bold text-zu-text block mb-1">
              {isRtl ? 'الوحدة التنظيمية الخاضعة للتدقيق:' : 'Target Organizational Unit:'}
            </label>
            <select
              value={schedUnitId}
              onChange={e => setSchedUnitId(e.target.value)}
              required
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:outline-zu-primary"
            >
              {units.map(u => (
                <option key={u.id} value={u.id}>
                  {isRtl ? u.nameAr : u.nameEn || u.nameAr} ({u.code})
                  {u.code === 'HEALTH_CENTER'
                    ? isRtl
                      ? ' ★ الوحدة التجريبية المفعّلة V1'
                      : ' ★ V1 Active Pilot'
                    : isOperationalEntityUnit(u.code, u.unitType)
                      ? isRtl
                        ? ' ★ وحدة تشغيلية مفعّلة V2'
                        : ' ★ V2 Operational'
                      : isRtl
                        ? ' — قراءة فقط'
                        : ' — Read-Only'}
                </option>
              ))}
            </select>
            {(() => {
              const selectedUnit = units.find(u => u.id === schedUnitId);
              if (!selectedUnit || isOperationalEntityUnit(selectedUnit.code, selectedUnit.unitType)) return null;
              return (
                <p className="mt-1.5 text-[11px] font-medium text-amber-800 bg-amber-50 border border-amber-200 rounded-md px-2.5 py-1.5">
                  {isRtl
                    ? 'تنبيه حوكمة: هذه الوحدة غير مشمولة في النطاق التشغيلي المعتمد حالياً وتخضع للعرض الهيكلي فقط.'
                    : 'Governance Notice: This structural unit is outside the active operational audit scope and is read-only.'}
                </p>
              );
            })()}
          </div>

          {/* ISO Standard Selector */}
          <div>
            <label className="font-bold text-zu-text block mb-1">
              {isRtl ? 'المعيار المرجعي للتدقيق:' : 'Reference ISO Standard:'}
            </label>
            <select
              value={schedStandardId}
              onChange={e => setSchedStandardId(e.target.value)}
              required
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:outline-zu-primary"
            >
              {standards.map(s => (
                <option key={s.id} value={s.id}>
                  {s.titleAr} ({s.code})
                </option>
              ))}
            </select>
          </div>

          {/* Date Range Inputs */}
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="font-bold text-zu-text block mb-1">
                {isRtl ? 'تاريخ بدء التدقيق:' : 'Start Date:'}
              </label>
              <input
                type="date"
                value={schedStartDate}
                onChange={e => setSchedStartDate(e.target.value)}
                required
                className="w-full p-2 rounded-lg border border-zu-border bg-white text-xs focus:outline-zu-primary"
              />
            </div>
            <div>
              <label className="font-bold text-zu-text block mb-1">
                {isRtl ? 'تاريخ نهاية التدقيق:' : 'End Date:'}
              </label>
              <input
                type="date"
                value={schedEndDate}
                onChange={e => setSchedEndDate(e.target.value)}
                required
                className="w-full p-2 rounded-lg border border-zu-border bg-white text-xs focus:outline-zu-primary"
              />
            </div>
          </div>

          {/* Lead Auditor Selector */}
          <div>
            <label className="font-bold text-zu-text block mb-1">
              {isRtl ? 'المدقق الرئيس المكلف بالعملية:' : 'Designated Lead Auditor:'}
            </label>
            <select
              value={schedAuditorId}
              onChange={e => setSchedAuditorId(e.target.value)}
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:outline-zu-primary"
            >
              <option value="">{isRtl ? '— تعيين لاحقاً (ستكون الحالة مسودة Draft) —' : '— Assign Later (Status will be Draft) —'}</option>
              {candidates.map(c => (
                <option key={c.id} value={c.id}>
                  {c.fullNameAr} ({c.email})
                </option>
              ))}
            </select>
            <p className="text-[10px] text-zu-text-muted mt-1">
              {isRtl 
                ? 'عند تعيين المدقق الرئيس، تصبح العملية بحالة (Ready) مباشرة.' 
                : 'Assigning a lead auditor transitions the audit to Ready status immediately.'}
            </p>
          </div>

          {/* Scope Description */}
          <div>
            <label className="font-bold text-zu-text block mb-1">
              {isRtl ? 'نطاق وأهداف التدقيق الإداري:' : 'Scope & Audit Objectives:'}
            </label>
            <textarea
              rows={3}
              value={schedScope}
              onChange={e => setSchedScope(e.target.value)}
              placeholder={isRtl ? 'مثال: فحص مدى الامتثال لمتطلبات المعيار، مراجعة الوثائق المعتمدة وضبط العمليات...' : 'e.g. Audit scope and requirements...'}
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs focus:outline-zu-primary resize-none"
            />
          </div>

          <div className="pt-3 border-t border-zu-border flex items-center justify-end gap-2">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 rounded-lg border border-zu-border text-xs font-medium hover:bg-zu-subtle text-zu-text transition-colors"
            >
              {isRtl ? 'إلغاء' : 'Cancel'}
            </button>
            <button
              type="submit"
              disabled={schedSubmitting || !schedCycleId || auditCycles.length === 0}
              className="px-5 py-2 rounded-lg bg-zu-primary text-white text-xs font-bold hover:bg-zu-primary-dark transition-colors shadow-xs disabled:opacity-50"
            >
              {schedSubmitting ? (isRtl ? 'جاري الحفظ...' : 'Saving...') : (isRtl ? 'اعتماد وجدولة التدقيق' : 'Schedule Audit')}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};

