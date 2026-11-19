import React, { useEffect, useState } from 'react';
import { X, ArrowRightCircle, CheckCircle2, AlertCircle, RefreshCw } from 'lucide-react';
import type { AuditDetail, AuditItem } from '../../types/api';
import { transitionAudit } from '../../services/api';

export interface NextTransitionMeta {
  toStatus: string;
  code: string;
  labelAr: string;
  labelEn: string;
  hintAr: string;
  requiresClosureFields?: boolean;
}

export function getV1NextTransition(currentStatus: string): NextTransitionMeta | null {
  switch (currentStatus) {
    case 'EvidenceCollection':
      return {
        toStatus: 'Assessment',
        code: 'T-03',
        labelAr: 'بدء مرحلة التقييم الميداني',
        labelEn: 'Start Assessment (T-03)',
        hintAr: 'يتطلب وجود دليل نشط ومجتاز للفحص الأمني (Passed) أو تصنيف نطاق للمتطلبات.'
      };
    case 'Assessment':
      return {
        toStatus: 'QualityReview',
        code: 'T-04',
        labelAr: 'إحالة إلى مراجعة الجودة',
        labelEn: 'Submit to Quality Review (T-04)',
        hintAr: 'يتحقق النظام من اكتمال تصنيف نطاق المتطلبات وتغطية المتطلبات المطبقة بأدلة كافية أو مخالفات مسجلة.'
      };
    case 'QualityReview':
      return {
        toStatus: 'ReadyForClosure',
        code: 'T-07',
        labelAr: 'اعتماد الجاهزية للإغلاق',
        labelEn: 'Approve Ready for Closure (T-07)',
        hintAr: 'ملاحظة: مسار T-05 (الإرجاع للتقييم) و T-06/T-08/T-09 (خطط التصحيح CAP) مؤجلة/معطلة في الإصدار V1.'
      };
    case 'ReadyForClosure':
      return {
        toStatus: 'Closed',
        code: 'T-10',
        labelAr: 'إغلاق التدقيق نهائياً',
        labelEn: 'Finalize & Close Audit (T-10)',
        hintAr: 'يتم توثيق ملخص الإغلاق المعتمد وتصنيف الامتثال النهائي من قبل مدير الجودة بشكل غير قابل للتراجع.',
        requiresClosureFields: true
      };
    default:
      return null;
  }
}

interface AuditTransitionModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  onSuccess: (updated: AuditDetail) => Promise<void> | void;
  isRtl: boolean;
}

export const AuditTransitionModal: React.FC<AuditTransitionModalProps> = ({
  isOpen,
  onClose,
  audit,
  onSuccess,
  isRtl
}) => {
  const [reason, setReason] = useState<string>('');
  const [closureSummary, setClosureSummary] = useState<string>('');
  const [finalRating, setFinalRating] = useState<string>('Compliant');
  const [idempotencyKey, setIdempotencyKey] = useState<string>('');
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen && audit) {
      setReason('');
      setClosureSummary('');
      setFinalRating('Compliant');
      setError(null);
      setSubmitting(false);
      setIdempotencyKey(`V1_${audit.id.slice(0, 8)}_${Date.now()}`);
    }
  }, [isOpen, audit?.id]);

  if (!isOpen || !audit) return null;
  const meta = getV1NextTransition(audit.currentStatus);
  if (!meta) return null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    setError(null);
    try {
      const updated = await transitionAudit(audit.id, {
        toStatus: meta.toStatus,
        reason: reason.trim() || meta.labelAr,
        idempotencyKey,
        closureSummary: meta.requiresClosureFields ? closureSummary.trim() : undefined,
        finalComplianceRating: meta.requiresClosureFields ? finalRating : undefined
      });
      await onSuccess(updated);
      onClose();
    } catch (err: any) {
      setError(err.message || 'تعذر تنفيذ الانتقال المطلوب.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-lg overflow-hidden">
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <ArrowRightCircle className="w-5 h-5 text-zu-primary" />
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl ? `${meta.code}: ${meta.labelAr}` : meta.labelEn}
              </h3>
              <p className="text-[11px] text-zu-text-muted">
                {audit.organizationalUnitNameAr} — {audit.currentStatus} ➔ {meta.toStatus}
              </p>
            </div>
          </div>
          <button onClick={onClose} className="p-1 text-zu-text-muted hover:text-zu-text">
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="p-5 space-y-4 text-xs">
          <div className="p-3 rounded-lg bg-blue-50/70 border border-blue-200 text-blue-900 leading-relaxed">
            {meta.hintAr}
          </div>

          {error && (
            <div className="p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-800 flex items-start gap-2">
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span>{error}</span>
            </div>
          )}

          <div>
            <label className="block font-semibold mb-1">{isRtl ? 'مبرر / ملاحظة الانتقال:' : 'Transition Reason:'}</label>
            <textarea
              rows={2}
              value={reason}
              onChange={e => setReason(e.target.value)}
              placeholder={meta.labelAr}
              className="w-full p-2 rounded-lg border border-zu-border"
            />
          </div>

          {meta.requiresClosureFields && (
            <>
              <div>
                <label className="block font-semibold mb-1">{isRtl ? 'تصنيف الامتثال النهائي *' : 'Final Compliance Rating *'}</label>
                <select
                  value={finalRating}
                  onChange={e => setFinalRating(e.target.value)}
                  className="w-full p-2 rounded-lg border border-zu-border bg-white font-semibold"
                >
                  <option value="Compliant">{isRtl ? 'ممتثل بالكامل (Compliant)' : 'Compliant'}</option>
                  <option value="PartiallyCompliant">{isRtl ? 'امتثال جزئي (PartiallyCompliant)' : 'PartiallyCompliant'}</option>
                  <option value="NonCompliant">{isRtl ? 'غير ممتثل (NonCompliant)' : 'NonCompliant'}</option>
                </select>
              </div>
              <div>
                <label className="block font-semibold mb-1">{isRtl ? 'ملخص الإغلاق الرسمي المعتمد *' : 'Official Closure Summary *'}</label>
                <textarea
                  required
                  rows={3}
                  value={closureSummary}
                  onChange={e => setClosureSummary(e.target.value)}
                  placeholder={isRtl ? 'ملخص نتائج التدقيق والامتثال لمركز جامعة الزرقاء الصحي...' : 'Formal audit closure summary...'}
                  className="w-full p-2 rounded-lg border border-zu-border"
                />
              </div>
            </>
          )}

          <div className="flex justify-end gap-2 pt-2 border-t border-zu-border">
            <button type="button" onClick={onClose} className="px-4 py-2 rounded-lg border border-zu-border bg-white font-semibold">
              {isRtl ? 'إلغاء' : 'Cancel'}
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="px-4 py-2 rounded-lg bg-zu-primary text-white font-semibold flex items-center gap-1.5 disabled:opacity-50"
            >
              {submitting ? <RefreshCw className="w-3.5 h-3.5 animate-spin" /> : <CheckCircle2 className="w-3.5 h-3.5" />}
              <span>{submitting ? (isRtl ? 'جاري التنفيذ...' : 'Executing...') : (isRtl ? 'تأكيد الانتقال' : 'Confirm Transition')}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};

