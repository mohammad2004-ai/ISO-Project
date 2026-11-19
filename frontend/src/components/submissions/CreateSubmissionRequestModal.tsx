import React, { useEffect, useState } from 'react';
import { X, AlertCircle, Send } from 'lucide-react';
import type { SubmissionRequestDetailDto, SubmissionRequestEligibleAuditDto } from '../../types/api';
import { createSubmissionRequest, getEligibleSubmissionAudits } from '../../services/api';

interface CreateSubmissionRequestModalProps {
  isOpen: boolean;
  isRtl: boolean;
  onClose: () => void;
  onCreated: (created: SubmissionRequestDetailDto) => Promise<void> | void;
}

export const CreateSubmissionRequestModal: React.FC<CreateSubmissionRequestModalProps> = ({
  isOpen,
  isRtl,
  onClose,
  onCreated,
}) => {
  const [eligibleAudits, setEligibleAudits] = useState<SubmissionRequestEligibleAuditDto[]>([]);
  const [loadingAudits, setLoadingAudits] = useState(false);
  const [auditId, setAuditId] = useState('');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [dueDate, setDueDate] = useState('');
  const [requiredFieldsText, setRequiredFieldsText] = useState('');
  const [requiredEvidenceText, setRequiredEvidenceText] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const loadAudits = async () => {
    setLoadingAudits(true);
    setError(null);
    try {
      const data = await getEligibleSubmissionAudits();
      setEligibleAudits(data);
      if (data.length > 0 && !data.some((a) => a.auditId === auditId)) {
        setAuditId(data[0].auditId);
      }
    } catch (err: any) {
      setError(
        err?.message ||
          (isRtl ? 'تعذر تحميل عمليات التدقيق المؤهلة للمركز الصحي' : 'Failed to load eligible Health Center audits')
      );
    } finally {
      setLoadingAudits(false);
    }
  };

  useEffect(() => {
    if (isOpen) {
      setTitle('');
      setDescription('');
      setDueDate('');
      setRequiredFieldsText('');
      setRequiredEvidenceText('');
      setError(null);
      loadAudits();
    }
  }, [isOpen]);

  if (!isOpen) return null;

  const parseLines = (raw: string): string[] =>
    raw
      .split(/[\n,]+/)
      .map((s) => s.trim())
      .filter(Boolean);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);

    if (!auditId) {
      setError(
        isRtl ? 'يجب اختيار عملية تدقيق تابعة للمركز الصحي.' : 'Please select an eligible Health Center audit.'
      );
      return;
    }

    if (!title.trim() || !description.trim()) {
      setError(
        isRtl ? 'عنوان الطلب والوصف التفصيلي حقول إلزامية.' : 'Request title and description are required.'
      );
      return;
    }

    setSubmitting(true);
    try {
      const idempotencyKey =
        typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
          ? crypto.randomUUID()
          : `qm-req-${Date.now()}`;

      const created = await createSubmissionRequest({
        auditId,
        title: title.trim(),
        description: description.trim(),
        dueDate: dueDate || null,
        requiredReportFields: parseLines(requiredFieldsText),
        requiredEvidenceDescriptions: parseLines(requiredEvidenceText),
        idempotencyKey,
      });
      await onCreated(created);
      onClose();
    } catch (err: any) {
      setError(err?.message || (isRtl ? 'فشل إنشاء طلب التسليم' : 'Failed to create submission request'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 bg-slate-900/45 backdrop-blur-xs flex items-center justify-center p-4"
      dir={isRtl ? 'rtl' : 'ltr'}
    >
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-xl overflow-hidden">
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
          <div>
            <h3 className="text-sm font-bold text-zu-text">
              {isRtl ? 'طلب تسليم تقرير وأدلة من المركز الصحي' : 'Request Submission from Health Center'}
            </h3>
            <p className="text-[11px] text-zu-text-muted">
              {isRtl
                ? 'مقتصر على الوحدة التشغيلية المعتمدة (المركز الصحي - HEALTH_CENTER)'
                : 'Scoped strictly to operational pilot unit HEALTH_CENTER'}
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label={isRtl ? 'إغلاق' : 'Close'}
            className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="p-5 space-y-4 text-xs">
          {error && (
            <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-800 flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{error}</span>
            </div>
          )}

          <div>
            <label className="block text-[11px] font-bold text-zu-text mb-1">
              {isRtl ? 'عملية التدقيق المرتبطة (المركز الصحي)' : 'Target Health Center Audit'}
            </label>
            {loadingAudits ? (
              <div className="p-2.5 rounded-lg border border-zu-border text-zu-text-muted">
                {isRtl ? 'جاري تحميل التدقيقات المؤهلة...' : 'Loading eligible audits...'}
              </div>
            ) : eligibleAudits.length === 0 ? (
              <div className="p-3 rounded-lg bg-amber-50 border border-amber-200 text-amber-800">
                {isRtl
                  ? 'لا توجد عملية تدقيق مفتوحة مسجلة للمركز الصحي حالياً.'
                  : 'No open Health Center audit is currently eligible for a submission request.'}
              </div>
            ) : (
              <select
                data-testid="qm-create-submission-audit-select"
                value={auditId}
                onChange={(e) => setAuditId(e.target.value)}
                className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs bg-white"
              >
                {eligibleAudits.map((a) => (
                  <option key={a.auditId} value={a.auditId}>
                    {(isRtl ? a.unitNameAr : a.unitNameEn)} — {a.isoStandardCode}{' '}
                    {a.auditCycleCode ? `(${a.auditCycleCode})` : ''} [{a.currentStatus}]
                  </option>
                ))}
              </select>
            )}
          </div>

          <div>
            <label className="block text-[11px] font-bold text-zu-text mb-1">
              {isRtl ? 'عنوان الطلب' : 'Request Title'}
            </label>
            <input
              data-testid="qm-create-submission-title-input"
              type="text"
              required
              maxLength={300}
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              placeholder={
                isRtl
                  ? 'مثال: تسليم التقرير الدوري للسلامة الدوائية ومرفقات التعقيم'
                  : 'e.g., Health Center Sterilization & Medication Safety Package'
              }
              className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs"
            />
          </div>

          <div>
            <label className="block text-[11px] font-bold text-zu-text mb-1">
              {isRtl ? 'وصف الطلب ومتطلبات المراجعة' : 'Description & Instructions'}
            </label>
            <textarea
              data-testid="qm-create-submission-description-input"
              required
              rows={3}
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs"
            />
          </div>

          <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-semibold text-zu-text mb-1">
                {isRtl ? 'حقول التقرير المطلوبة (اختياري — سطر لكل حقل)' : 'Required Report Fields (optional, one per line)'}
              </label>
              <textarea
                rows={2}
                value={requiredFieldsText}
                onChange={(e) => setRequiredFieldsText(e.target.value)}
                placeholder={isRtl ? 'مؤشرات العدوى\nجاهزية الطوارئ' : 'Infection metrics\nEmergency readiness'}
                className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs"
              />
            </div>
            <div>
              <label className="block text-[11px] font-semibold text-zu-text mb-1">
                {isRtl ? 'الأدلة المطلوبة (اختياري — سطر لكل دليل)' : 'Required Supporting Evidence (optional, one per line)'}
              </label>
              <textarea
                rows={2}
                value={requiredEvidenceText}
                onChange={(e) => setRequiredEvidenceText(e.target.value)}
                placeholder={isRtl ? 'سجل التعقيم PDF\nتقرير التفتيش الشهري' : 'Sterilization log PDF\nMonthly inspection sheet'}
                className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs"
              />
            </div>
          </div>

          <div>
            <label className="block text-[11px] font-semibold text-zu-text mb-1">
              {isRtl ? 'تاريخ الاستحقاق (اختياري)' : 'Due Date (optional)'}
            </label>
            <input
              type="date"
              value={dueDate}
              onChange={(e) => setDueDate(e.target.value)}
              className="rounded-lg border border-zu-border px-3 py-2 text-xs"
            />
          </div>

          <div className="flex items-center justify-end gap-2 pt-3 border-t border-zu-border">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 rounded-lg border border-zu-border text-zu-text font-semibold"
            >
              {isRtl ? 'إلغاء' : 'Cancel'}
            </button>
            <button
              type="submit"
              data-testid="qm-create-submission-submit-btn"
              disabled={submitting || eligibleAudits.length === 0}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-sky-700 hover:bg-sky-800 text-white font-bold disabled:opacity-50"
            >
              <Send className="w-3.5 h-3.5" />
              {submitting ? (isRtl ? 'جاري الإرسال...' : 'Creating...') : isRtl ? 'إرسال الطلب للمركز الصحي' : 'Send Request to Health Center'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};

