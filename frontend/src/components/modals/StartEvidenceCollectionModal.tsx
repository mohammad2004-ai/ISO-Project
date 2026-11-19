import React, { useState, useEffect } from 'react';
import {
  FolderPlus,
  CheckCircle2,
  AlertTriangle,
  X,
  ArrowLeft,
  ArrowRight,
  RefreshCw,
  Building2,
  Calendar,
  UserCheck,
  Key,
  Copy,
  Check,
  FileCheck2,
  Shield
} from 'lucide-react';
import type { AuditItem, AuditDetail, TransitionAuditRequest } from '../../types/api';
import { transitionAudit } from '../../services/api';

export interface StartEvidenceCollectionModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  onSuccess: (updatedAudit: AuditDetail) => Promise<void> | void;
  isRtl: boolean;
}

function generateIdempotencyKey(auditId: string): string {
  const uuid = typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(36).substring(2, 11)}`;
  return `T02_${auditId}_${uuid}`.substring(0, 100);
}

export const StartEvidenceCollectionModal: React.FC<StartEvidenceCollectionModalProps> = ({
  isOpen,
  onClose,
  audit,
  onSuccess,
  isRtl
}) => {
  const [step, setStep] = useState<1 | 2>(1);
  const [reason, setReason] = useState<string>('');
  const [idempotencyKey, setIdempotencyKey] = useState<string>('');
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successNotice, setSuccessNotice] = useState<string | null>(null);
  const [copiedKey, setCopiedKey] = useState<boolean>(false);

  // Initialize or reset state when modal opens with an audit
  useEffect(() => {
    if (isOpen && audit) {
      setStep(1);
      setReason('');
      setErrorMessage(null);
      setSuccessNotice(null);
      setSubmitting(false);
      setCopiedKey(false);
      // Generate unique idempotency key once per transition attempt
      setIdempotencyKey(generateIdempotencyKey(audit.id));
    }
  }, [isOpen, audit?.id]);

  if (!isOpen || !audit) {
    return null;
  }

  const handleClose = () => {
    if (submitting) return;
    setStep(1);
    setReason('');
    setErrorMessage(null);
    setSuccessNotice(null);
    onClose();
  };

  const trimmedReason = reason.trim();
  const hasValidLength = trimmedReason.length >= 5 && trimmedReason.length <= 500;
  const hasLeadAuditor = Boolean(audit.leadAuditorUserId);
  // V1 QM-exclusive governance: Lead Auditor is optional/legacy and never blocks T-02 initiation
  const canProceed = hasValidLength;

  const handleNextStep = () => {
    if (!hasValidLength) {
      if (trimmedReason.length < 5) {
        setErrorMessage(
          isRtl
            ? 'سبب بدء جمع الأدلة إلزامي ويجب ألا يقل عن 5 أحرف (باستثناء المسافات).'
            : 'Reason is required and must be at least 5 non-whitespace characters.'
        );
      } else {
        setErrorMessage(
          isRtl
            ? 'سبب بدء جمع الأدلة يجب ألا يتجاوز 500 حرف.'
            : 'Reason must not exceed 500 characters.'
        );
      }
      return;
    }

    setErrorMessage(null);
    setStep(2);
  };

  const handleBackStep = () => {
    setErrorMessage(null);
    setStep(1);
  };

  const handleCopyKey = () => {
    if (idempotencyKey) {
      navigator.clipboard.writeText(idempotencyKey);
      setCopiedKey(true);
      setTimeout(() => setCopiedKey(false), 2000);
    }
  };

  const handleConfirmTransition = async () => {
    if (!canProceed) {
      setStep(1);
      return;
    }

    setSubmitting(true);
    setErrorMessage(null);

    const payload: TransitionAuditRequest = {
      toStatus: 'EvidenceCollection',
      reason: trimmedReason,
      idempotencyKey
    };

    try {
      const updatedAudit = await transitionAudit(audit.id, payload);

      setSuccessNotice(
        isRtl
          ? 'تم بدء مرحلة جمع الأدلة الميدانية بنجاح (EvidenceCollection).'
          : 'Evidence collection started successfully (EvidenceCollection).'
      );

      // Trigger state and timeline synchronization in parent
      await onSuccess(updatedAudit);

      // Brief delay so the user sees the confirmation notice before close
      setTimeout(() => {
        onClose();
      }, 1000);
    } catch (err: unknown) {
      setSubmitting(false);
      const errorObj = err as { status?: number; errorCode?: string; message?: string };
      const status = errorObj?.status;
      const code = errorObj?.errorCode;

      let msg = isRtl
        ? 'حدث خطأ غير متوقع أثناء بدء مرحلة جمع الأدلة.'
        : 'An unexpected error occurred while starting evidence collection.';

      if (status === 400) {
        if (code === 'LEAD_AUDITOR_REQUIRED') {
          msg = isRtl
            ? 'لا يمكن بدء جمع الأدلة دون تعيين مدقق رئيس نشط أولاً.'
            : 'Cannot start evidence collection without an active assigned Lead Auditor.';
        } else if (code === 'INVALID_AUDIT_SCHEDULE_DATES') {
          msg = isRtl
            ? 'تواريخ فترة التدقيق غير صالحة؛ تاريخ النهاية يسبق تاريخ البدء.'
            : 'Invalid audit schedule dates; end date cannot precede start date.';
        } else if (code === 'INVALID_IDEMPOTENCY_KEY') {
          msg = isRtl
            ? 'مفتاح عدم التكرار غير صالح أو فارغ.'
            : 'Invalid or empty idempotency key.';
        } else if (code === 'UNSUPPORTED_TARGET_STATUS') {
          msg = isRtl
            ? 'الحالة المستهدفة غير مدعومة في النظام.'
            : 'Target audit status is unsupported by the system.';
        } else {
          msg = isRtl
            ? 'بيانات التدقيق غير صالحة للبدء (HTTP 400).'
            : 'Invalid transition request (HTTP 400).';
        }
      } else if (status === 401) {
        msg = isRtl
          ? 'انتهت صلاحية الجلسة، يرجى تسجيل الدخول مجدداً.'
          : 'Session expired. Please log in again.';
      } else if (status === 403) {
        msg = isRtl
          ? 'ليس لديك الصلاحية لاعتماد هذا الإجراء؛ هذه العملية مخصصة لمدير الجودة حصرياً.'
          : 'Forbidden: You do not have permission to execute this transition. Only Quality Manager may initiate.';
      } else if (status === 404) {
        msg = isRtl
          ? 'عملية التدقيق المحددة غير موجودة أو تم حذفها.'
          : 'The specified audit does not exist or has been deleted.';
      } else if (status === 409) {
        if (code === 'IDEMPOTENCY_KEY_PAYLOAD_MISMATCH') {
          msg = isRtl
            ? 'تعارض في مفتاح العملية: المفتاح مستخدم مسبقاً بمعاملات غير متطابقة.'
            : 'Idempotency conflict: Key was previously used with different parameters.';
        } else if (code === 'IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES') {
          msg = isRtl
            ? 'تعارض في مفتاح العملية: المفتاح مستخدم مسبقاً لعملية تدقيق أخرى.'
            : 'Idempotency conflict: Key is already used for another audit.';
        } else if (code === 'INVALID_TRANSITION_SEQUENCE') {
          msg = isRtl
            ? 'تسلسل الانتقال غير صالح؛ لا يمكن بدء جمع الأدلة إلا عندما تكون الحالة Ready.'
            : 'Invalid transition sequence; starting evidence collection is only permitted from Ready status.';
        } else if (code === 'AUDIT_ALREADY_CLOSED') {
          msg = isRtl
            ? 'عملية التدقيق مغلقة نهائياً ولا تقبل أي تعديل.'
            : 'Audit is permanently closed and cannot be modified.';
        } else if (code?.startsWith('TRANSITION_DISABLED')) {
          msg = isRtl
            ? 'هذا الانتقال معطل حالياً وفقاً لسياسات الحوكمة المؤسسية.'
            : 'This transition is currently disabled under institutional governance.';
        } else {
          msg = isRtl
            ? 'تعارض في حالة التدقيق أو التكرار (HTTP 409).'
            : 'State transition conflict (HTTP 409).';
        }
      } else if (status && status >= 500) {
        msg = isRtl
          ? 'حدث خطأ في الخادم أثناء معالجة الطلب. يرجى المحاولة لاحقاً.'
          : 'A server error occurred while processing the request. Please try again later.';
      } else if (!status) {
        msg = isRtl
          ? 'تعذر الاتصال بالخادم. يرجى التحقق من الشبكة وإعادة المحاولة بنفس المفتاح.'
          : 'Failed to connect to server. Please check your network and retry with the same key.';
      }

      setErrorMessage(msg);
    }
  };

  const NextArrow = isRtl ? ArrowLeft : ArrowRight;
  const BackArrow = isRtl ? ArrowRight : ArrowLeft;

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-xl overflow-hidden animate-in fade-in zoom-in-95 duration-150 flex flex-col max-h-[90vh]">
        {/* Modal Header */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="w-9 h-9 rounded-lg bg-emerald-100 text-emerald-700 flex items-center justify-center">
              <FolderPlus className="w-5 h-5" />
            </div>
            <div>
              <h2 className="text-base font-bold text-zu-dark">
                {isRtl ? 'بدء جمع الأدلة الميدانية (T-02)' : 'Start Evidence Collection (T-02)'}
              </h2>
              <p className="text-xs text-zu-text-muted">
                {step === 1
                  ? isRtl
                    ? 'الخطوة 1 من 2: مبرر الإطلاق ومتطلبات البدء'
                    : 'Step 1 of 2: Justification and Preconditions'
                  : isRtl
                  ? 'الخطوة 2 من 2: مراجعة الطلب وتأكيد مفتاح الأصالة'
                  : 'Step 2 of 2: Review and Idempotency Key Confirmation'}
              </p>
            </div>
          </div>
          <button
            onClick={handleClose}
            disabled={submitting}
            className="p-1 rounded-md text-zu-text-muted hover:text-zu-dark hover:bg-zu-border/50 transition-colors disabled:opacity-50"
            title={isRtl ? 'إغلاق' : 'Close'}
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Modal Body */}
        <div className="p-5 overflow-y-auto space-y-4 text-xs">
          {/* Audit Details Summary Card */}
          <div className="p-3 bg-zu-subtle rounded-lg border border-zu-border space-y-2">
            <div className="flex items-center justify-between border-b border-zu-border/60 pb-2">
              <span className="font-semibold text-zu-dark flex items-center gap-1.5">
                <Building2 className="w-4 h-4 text-zu-accent" />
                {isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn}
                <span className="text-zu-text-muted text-[11px]">({audit.organizationalUnitCode})</span>
              </span>
              <span className="font-mono text-[11px] text-zu-text-muted bg-white px-2 py-0.5 rounded border border-zu-border">
                {audit.isoStandardId ? audit.standardCode : 'ISO'}
              </span>
            </div>

            <div className="grid grid-cols-2 gap-2 pt-1 text-zu-text-muted">
              <div className="flex items-center gap-1.5">
                <Calendar className="w-3.5 h-3.5 text-zu-accent" />
                <span>
                  {audit.startDate} → {audit.endDate}
                </span>
              </div>
              <div className="flex items-center gap-1.5">
                <UserCheck className="w-3.5 h-3.5 text-zu-accent" />
                <span className={hasLeadAuditor ? 'text-zu-dark font-medium' : 'text-zu-text-muted italic'}>
                  {hasLeadAuditor
                    ? (isRtl ? audit.leadAuditorNameAr : audit.leadAuditorEmail) || audit.leadAuditorEmail
                    : isRtl
                    ? 'بإدارة مدير الجودة (اختياري V1)'
                    : 'QM-Managed (V1 Optional)'}
                </span>
              </div>
            </div>

            {/* Lifecycle Status Flow */}
            <div className="flex items-center justify-between pt-2 border-t border-zu-border/60 text-xs">
              <div className="flex items-center gap-1.5">
                <span className="text-zu-text-muted">{isRtl ? 'الحالة الحالية:' : 'Current:'}</span>
                <span className="px-2 py-0.5 rounded-full font-medium bg-emerald-100 text-emerald-800 border border-emerald-200">
                  {audit.currentStatus}
                </span>
              </div>
              <NextArrow className="w-4 h-4 text-zu-text-muted" />
              <div className="flex items-center gap-1.5">
                <span className="text-zu-text-muted">{isRtl ? 'المستهدفة:' : 'Target:'}</span>
                <span className="px-2 py-0.5 rounded-full font-medium bg-blue-100 text-blue-800 border border-blue-200">
                  EvidenceCollection
                </span>
              </div>
            </div>
          </div>

          {/* Governance Notice Card (DEC-01) */}
          <div className="p-3 bg-amber-50/80 border border-amber-200 rounded-lg text-amber-900 space-y-1.5">
            <div className="flex items-start gap-2">
              <Shield className="w-4 h-4 text-amber-700 mt-0.5 shrink-0" />
              <div className="space-y-1">
                <p className="font-semibold text-[11px] text-amber-900">
                  {isRtl
                    ? 'تنبيه حوكمة واعتماد رسمي (DEC-01):'
                    : 'Governance Notice (DEC-01):'}
                </p>
                <p className="text-[11px] leading-relaxed text-amber-800">
                  {isRtl
                    ? 'القرار DEC-01 (حصرية إطلاق T-02 لمدير الجودة) هو قرار تصميم مشروع قيد الاعتماد المؤسسي الرسمي من الجهات المختصة في الجامعة، وليس سياسة جامعية معتمدة بعد.'
                    : 'Decision DEC-01 (exclusive T-02 initiation by Quality Manager) is a project design decision pending formal institutional ratification by competent university authorities, and is not yet approved university policy.'}
                </p>
                <p className="text-[11px] leading-relaxed text-amber-800 font-medium">
                  {isRtl
                    ? 'بدء جمع الأدلة يتيح لضابط الجودة رفع الوثائق ضمن الوحدة التنظيمية المعينة، ويمكّن المدقق الرئيس من تقييم كفاية الأدلة للتدقيق المعين حصرياً.'
                    : 'Starting evidence collection unlocks evidence upload for the Quality Officer in the assigned unit, and enables the Lead Auditor to evaluate evidence sufficiency for this assigned audit.'}
                </p>
              </div>
            </div>
          </div>

          {/* Step 1: Input Reason */}
          {step === 1 && (
            <div className="space-y-2">
              <label htmlFor="t02-reason-input" className="block font-semibold text-zu-dark">
                {isRtl ? 'مبرر وتفويض بدء جمع الأدلة' : 'Reason for Starting Evidence Collection'}{' '}
                <span className="text-rose-500">*</span>
              </label>
              <textarea
                id="t02-reason-input"
                rows={3}
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder={
                  isRtl
                    ? 'أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية (5 أحرف على الأقل)...'
                    : 'Enter justification for starting evidence collection (minimum 5 characters)...'
                }
                className={`w-full px-3 py-2 text-xs rounded-lg border focus:outline-hidden transition-colors ${
                  reason.length > 0 && !hasValidLength
                    ? 'border-rose-400 focus:border-rose-500 bg-rose-50/20'
                    : 'border-zu-border focus:border-zu-accent'
                }`}
                disabled={submitting}
                maxLength={500}
              />
              <div className="flex items-center justify-between text-[11px] text-zu-text-muted">
                <span>
                  {isRtl ? 'الحد الأدنى 5 أحرف — الحد الأقصى 500 حرف' : 'Min 5 characters — Max 500 characters'}
                </span>
                <span className={trimmedReason.length < 5 || trimmedReason.length > 500 ? 'text-amber-600 font-medium' : 'text-zu-dark'}>
                  {trimmedReason.length} / 500
                </span>
              </div>
            </div>
          )}

          {/* Step 2: Confirmation & Idempotency Key */}
          {step === 2 && (
            <div className="space-y-3 animate-in fade-in duration-150">
              <div className="p-3 bg-zu-subtle rounded-lg border border-zu-border space-y-2">
                <span className="font-semibold text-zu-dark block">
                  {isRtl ? 'مراجعة بيانات إطلاق جمع الأدلة:' : 'Review Transition Details:'}
                </span>
                <div className="space-y-1.5 text-zu-text-muted">
                  <div className="flex justify-between">
                    <span>{isRtl ? 'الإجراء المستهدف:' : 'Target Transition:'}</span>
                    <span className="font-medium text-zu-dark">Ready → EvidenceCollection (T-02)</span>
                  </div>
                  <div className="flex justify-between">
                    <span>{isRtl ? 'المسؤول التشغيلي:' : 'Operational Owner:'}</span>
                    <span className="font-medium text-zu-dark">
                      {(isRtl ? audit.leadAuditorNameAr : audit.leadAuditorEmail) ||
                        audit.leadAuditorEmail ||
                        (isRtl ? 'مدير الجودة (V1)' : 'Quality Manager (V1)')}
                    </span>
                  </div>
                  <div className="border-t border-zu-border/60 pt-1.5">
                    <span className="block mb-0.5">{isRtl ? 'سبب الإطلاق:' : 'Justification:'}</span>
                    <p className="text-zu-dark bg-white p-2 rounded border border-zu-border/60 italic">
                      "{trimmedReason}"
                    </p>
                  </div>
                </div>
              </div>

              {/* Idempotency Key Card */}
              <div className="p-3 bg-slate-50 border border-slate-200 rounded-lg space-y-1.5">
                <div className="flex items-center justify-between">
                  <span className="font-semibold text-slate-800 flex items-center gap-1.5 text-[11px]">
                    <Key className="w-3.5 h-3.5 text-slate-600" />
                    {isRtl ? 'مفتاح عدم التكرار (Idempotency Key):' : 'Idempotency Key:'}
                  </span>
                  <button
                    type="button"
                    onClick={handleCopyKey}
                    className="flex items-center gap-1 text-[11px] text-zu-accent hover:underline font-mono"
                    title={isRtl ? 'نسخ المفتاح' : 'Copy Key'}
                  >
                    {copiedKey ? (
                      <>
                        <Check className="w-3 h-3 text-emerald-600" />
                        <span className="text-emerald-600">{isRtl ? 'تم النسخ' : 'Copied'}</span>
                      </>
                    ) : (
                      <>
                        <Copy className="w-3 h-3" />
                        <span>{isRtl ? 'نسخ' : 'Copy'}</span>
                      </>
                    )}
                  </button>
                </div>
                <div className="font-mono text-[10px] text-slate-700 bg-white p-2 rounded border border-slate-200 break-all select-all">
                  {idempotencyKey}
                </div>
                <p className="text-[10px] text-slate-500">
                  {isRtl
                    ? 'يضمن هذا المفتاح تنفيذ العملية لمرة واحدة فقط ويمنع تكرار الانتقال عند إعادة المحاولة.'
                    : 'Ensures exactly-once transition semantics and protects against duplicate submissions.'}
                </p>
              </div>
            </div>
          )}

          {/* Feedback Messages */}
          {errorMessage && (
            <div className="p-3 bg-rose-50 border border-rose-200 rounded-lg text-rose-800 flex items-start gap-2 animate-in fade-in duration-150">
              <AlertTriangle className="w-4 h-4 text-rose-600 mt-0.5 shrink-0" />
              <div className="text-xs leading-relaxed">{errorMessage}</div>
            </div>
          )}

          {successNotice && (
            <div className="p-3 bg-emerald-50 border border-emerald-200 rounded-lg text-emerald-800 flex items-start gap-2 animate-in fade-in duration-150">
              <CheckCircle2 className="w-4 h-4 text-emerald-600 mt-0.5 shrink-0" />
              <div className="text-xs font-medium">{successNotice}</div>
            </div>
          )}
        </div>

        {/* Modal Footer */}
        <div className="p-4 border-t border-zu-border bg-zu-subtle/30 flex items-center justify-between">
          {step === 1 ? (
            <>
              <button
                type="button"
                onClick={handleClose}
                disabled={submitting}
                className="px-4 py-2 rounded-lg border border-zu-border text-zu-text-muted hover:bg-zu-border/40 transition-colors text-xs font-medium disabled:opacity-50"
              >
                {isRtl ? 'إلغاء' : 'Cancel'}
              </button>
              <button
                type="button"
                onClick={handleNextStep}
                disabled={!canProceed || submitting}
                className="flex items-center gap-2 px-4 py-2 rounded-lg bg-emerald-600 text-white hover:bg-emerald-700 transition-colors text-xs font-semibold disabled:opacity-50 disabled:cursor-not-allowed shadow-xs"
              >
                <span>{isRtl ? 'التالي: مراجعة الطلب' : 'Next: Review Details'}</span>
                <NextArrow className="w-4 h-4" />
              </button>
            </>
          ) : (
            <>
              <button
                type="button"
                onClick={handleBackStep}
                disabled={submitting || Boolean(successNotice)}
                className="flex items-center gap-1.5 px-3 py-2 rounded-lg border border-zu-border text-zu-text-muted hover:bg-zu-border/40 transition-colors text-xs font-medium disabled:opacity-50"
              >
                <BackArrow className="w-4 h-4" />
                <span>{isRtl ? 'السابق' : 'Back'}</span>
              </button>

              <button
                type="button"
                onClick={handleConfirmTransition}
                disabled={submitting || Boolean(successNotice)}
                className="flex items-center gap-2 px-5 py-2 rounded-lg bg-emerald-600 text-white hover:bg-emerald-700 transition-colors text-xs font-semibold disabled:opacity-50 shadow-xs"
              >
                {submitting ? (
                  <>
                    <RefreshCw className="w-4 h-4 animate-spin" />
                    <span>{isRtl ? 'جارٍ بدء جمع الأدلة...' : 'Starting Collection...'}</span>
                  </>
                ) : (
                  <>
                    <FileCheck2 className="w-4 h-4" />
                    <span>{isRtl ? 'تأكيد وبدء جمع الأدلة' : 'Confirm & Start Collection'}</span>
                  </>
                )}
              </button>
            </>
          )}
        </div>
      </div>
    </div>
  );
};

