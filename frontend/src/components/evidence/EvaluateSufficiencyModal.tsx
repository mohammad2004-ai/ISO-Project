import React, { useState } from 'react';
import { X, CheckSquare, ShieldCheck, AlertCircle, RefreshCw } from 'lucide-react';
import { evaluateEvidenceSufficiency } from '../../services/api';
import type { EvidenceRequirementMappingDto } from '../../types/api';

interface EvaluateSufficiencyModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSuccess: (updatedMapping: EvidenceRequirementMappingDto) => void;
  mapping: EvidenceRequirementMappingDto | null;
  isRtl: boolean;
}

export const EvaluateSufficiencyModal: React.FC<EvaluateSufficiencyModalProps> = ({
  isOpen,
  onClose,
  onSuccess,
  mapping,
  isRtl,
}) => {
  if (!isOpen || !mapping) return null;

  return (
    <EvaluateSufficiencyModalContent
      onClose={onClose}
      onSuccess={onSuccess}
      mapping={mapping}
      isRtl={isRtl}
    />
  );
};

interface EvaluateSufficiencyModalContentProps {
  onClose: () => void;
  onSuccess: (updatedMapping: EvidenceRequirementMappingDto) => void;
  mapping: EvidenceRequirementMappingDto;
  isRtl: boolean;
}

const EvaluateSufficiencyModalContent: React.FC<EvaluateSufficiencyModalContentProps> = ({
  onClose,
  onSuccess,
  mapping,
  isRtl,
}) => {
  const getValidStatus = (status?: string | null): 'Sufficient' | 'PartiallySufficient' | 'Insufficient' => {
    if (status === 'Sufficient' || status === 'PartiallySufficient' || status === 'Insufficient') {
      return status;
    }
    return 'Sufficient';
  };

  const [sufficiencyStatus, setSufficiencyStatus] = useState<'Sufficient' | 'PartiallySufficient' | 'Insufficient'>(
    getValidStatus(mapping.sufficiencyStatus)
  );
  const [auditorComments, setAuditorComments] = useState<string>(mapping.auditorComments || '');
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();

    setSubmitting(true);
    setError(null);

    try {
      const updated = await evaluateEvidenceSufficiency(mapping.id, {
        sufficiencyStatus,
        auditorComments: auditorComments.trim() || undefined,
      });

      onSuccess(updated);
      onClose();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : (isRtl ? 'فشل حفظ تقييم الكفاية' : 'Failed to evaluate sufficiency');
      setError(msg);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-lg overflow-hidden animate-in fade-in zoom-in-95 duration-150">
        {/* Header */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <div className="p-2 bg-indigo-100 rounded-lg text-indigo-700">
              <CheckSquare className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl ? 'التقييم الفني لكفاية الدليل التدقيقي' : 'Technical Evidence Sufficiency Evaluation'}
              </h3>
              <p className="text-xs text-zu-text-muted">
                {isRtl ? 'صلاحية حصرية لمدير الجودة في الإصدار الأول' : 'Exclusive to the Quality Manager in V1'}
              </p>
            </div>
          </div>

          <button
            onClick={onClose}
            className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-slate-100 transition-colors"
            title={isRtl ? 'إغلاق' : 'Close'}
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Form Body */}
        <form onSubmit={handleSubmit} className="p-5 space-y-4 text-xs">
          {error && (
            <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-800 flex items-start gap-2">
              <AlertCircle className="w-4 h-4 text-red-600 shrink-0 mt-0.5" />
              <span>{error}</span>
            </div>
          )}

          {/* Context Card: Document & Requirement */}
          <div className="p-3.5 rounded-xl bg-slate-50 border border-slate-200 space-y-2">
            <div className="flex items-center justify-between border-b border-slate-200 pb-2">
              <span className="text-zu-text-muted text-[11px] font-semibold">{isRtl ? 'المتطلب التدقيقي:' : 'Requirement:'}</span>
              <span className="font-mono text-xs font-bold text-zu-primary" dir="ltr">{mapping.requirementCode}</span>
            </div>
            <p className="text-zu-text text-[11px] leading-relaxed">{mapping.requirementDescriptionAr}</p>

            <div className="pt-2 border-t border-slate-200 flex items-center justify-between text-[11px]">
              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'وثيقة الدليل:' : 'Document:'}</span>
                <span className="font-semibold text-zu-text">{mapping.documentCode} — {mapping.documentTitle}</span>
              </div>
              <div className="text-end">
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الإصدار المرفوع:' : 'Version:'}</span>
                <span className="font-mono font-bold text-slate-700 bg-white px-2 py-0.5 rounded border border-slate-200" dir="ltr">
                  v{mapping.versionNumber}
                </span>
              </div>
            </div>
          </div>

          {/* Sufficiency Status Radio Group */}
          <div>
            <label className="block font-semibold text-zu-text mb-2">
              {isRtl ? 'قرار كفاية الدليل الفني (Sufficiency Status):' : 'Sufficiency Judgment:'}
              <span className="text-red-500 ms-1">*</span>
            </label>
            <div className="grid grid-cols-1 sm:grid-cols-3 gap-2">
              {[
                {
                  value: 'Sufficient',
                  labelAr: 'مستوفٍ / كافٍ',
                  labelEn: 'Sufficient',
                  bg: 'hover:border-emerald-500 hover:bg-emerald-50/50',
                  activeBg: 'border-emerald-600 bg-emerald-50 text-emerald-900',
                  badge: 'bg-emerald-100 text-emerald-800'
                },
                {
                  value: 'PartiallySufficient',
                  labelAr: 'مستوفٍ جزئياً',
                  labelEn: 'Partially Sufficient',
                  bg: 'hover:border-amber-500 hover:bg-amber-50/50',
                  activeBg: 'border-amber-600 bg-amber-50 text-amber-900',
                  badge: 'bg-amber-100 text-amber-800'
                },
                {
                  value: 'Insufficient',
                  labelAr: 'غير مستوفٍ / غير كافٍ',
                  labelEn: 'Insufficient',
                  bg: 'hover:border-rose-500 hover:bg-rose-50/50',
                  activeBg: 'border-rose-600 bg-rose-50 text-rose-900',
                  badge: 'bg-rose-100 text-rose-800'
                }
              ].map(opt => {
                const isSelected = sufficiencyStatus === opt.value;
                return (
                  <label
                    key={opt.value}
                    className={`p-3 rounded-xl border text-center cursor-pointer transition-all flex flex-col justify-between ${
                      isSelected ? opt.activeBg + ' ring-1 ring-offset-1' : 'border-zu-border bg-white text-zu-text ' + opt.bg
                    }`}
                  >
                    <input
                      type="radio"
                      name="sufficiencyStatus"
                      value={opt.value}
                      checked={isSelected}
                      onChange={() => setSufficiencyStatus(opt.value as any)}
                      className="hidden"
                    />
                    <span className="font-bold text-xs block mb-1">
                      {isRtl ? opt.labelAr : opt.labelEn}
                    </span>
                    <span className={`text-[10px] px-2 py-0.5 rounded-full font-medium inline-block mx-auto ${opt.badge}`}>
                      {opt.value}
                    </span>
                  </label>
                );
              })}
            </div>
          </div>

          {/* Auditor Comments Textarea */}
          <div>
            <label className="block font-semibold text-zu-text mb-1">
              {isRtl ? 'ملاحظات وتبرير قرار التقييم الفني:' : 'Evaluation Justification & Findings:'}
            </label>
            <textarea
              value={auditorComments}
              onChange={e => setAuditorComments(e.target.value)}
              placeholder={
                isRtl
                  ? 'أدخل تبرير الحكم الفني أو الملاحظات التدقيقية المرتبطة بمدى استيفاء متطلبات المعيار المرجعي...'
                  : 'Enter professional evaluation notes or non-conformity findings...'
              }
              rows={4}
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:ring-1 focus:ring-zu-primary focus:outline-hidden"
            />
          </div>

          {/* Governance Notice */}
          <div className="p-2.5 rounded-lg bg-blue-50/80 border border-blue-200 text-blue-900 text-[11px] flex items-center gap-2">
            <ShieldCheck className="w-4 h-4 text-zu-primary shrink-0" />
            <span>
              {isRtl
                ? 'يتم توثيق تقييم الكفاية وتاريخه واسم مدير الجودة في سجل التدقيق غير القابل للتعديل.'
                : 'Evaluation timestamp and Quality Manager identity are immutably logged in the audit trail.'}
            </span>
          </div>

          <div className="flex items-center justify-end gap-2.5 pt-3 border-t border-zu-border/60">
            <button
              type="button"
              onClick={onClose}
              disabled={submitting}
              className="px-4 py-2 rounded-lg border border-zu-border text-zu-text hover:bg-slate-100 transition-colors font-medium"
            >
              {isRtl ? 'إلغاء' : 'Cancel'}
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="flex items-center gap-1.5 px-4 py-2 rounded-lg bg-indigo-600 text-white font-semibold hover:bg-indigo-700 transition-colors disabled:opacity-50 shadow-xs"
            >
              {submitting ? (
                <>
                  <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                  <span>{isRtl ? 'جاري الحفظ...' : 'Saving...'}</span>
                </>
              ) : (
                <>
                  <CheckSquare className="w-3.5 h-3.5" />
                  <span>{isRtl ? 'اعتماد التقييم الفني' : 'Save Evaluation'}</span>
                </>
              )}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};
