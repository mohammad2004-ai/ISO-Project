import React, { useState, useEffect } from 'react';
import {
  ShieldCheck,
  CheckCircle2,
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
  AlertCircle
} from 'lucide-react';
import type { AuditItem, AuditDetail, CandidateUser, TransitionAuditRequest } from '../../types/api';
import { transitionAudit } from '../../services/api';

export interface PromoteAuditModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  onSuccess: (updatedAudit: AuditDetail) => Promise<void> | void;
  isRtl: boolean;
  candidates?: CandidateUser[];
  onAuditUpdated?: (updatedAudit: AuditDetail) => Promise<void> | void;
}

function generateIdempotencyKey(auditId: string): string {
  const uuid = typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(36).substring(2, 11)}`;
  return `T01_${auditId}_${uuid}`.substring(0, 100);
}

export const PromoteAuditModal: React.FC<PromoteAuditModalProps> = ({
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
      // Generate a strong unique idempotency key once per promotion attempt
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
  // V1 QM-exclusive governance: Lead Auditor is optional/legacy and never blocks T-01 readiness
  const canProceed = hasValidLength;

  const handleNextStep = () => {
    if (!hasValidLength) {
      if (trimmedReason.length < 5) {
        setErrorMessage(
          isRtl
            ? 'سبب اعتماد الجاهزية إلزامي ويجب ألا يقل عن 5 أحرف (باستثناء المسافات).'
            : 'Promotion reason is required and must be at least 5 non-whitespace characters.'
        );
      } else {
        setErrorMessage(
          isRtl
            ? 'سبب اعتماد الجاهزية يجب ألا يتجاوز 500 حرف.'
            : 'Promotion reason must not exceed 500 characters.'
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

  const handleConfirmPromotion = async () => {
    if (!canProceed) {
      setStep(1);
      return;
    }

    setSubmitting(true);
    setErrorMessage(null);

    const payload: TransitionAuditRequest = {
      toStatus: 'Ready',
      reason: trimmedReason,
      idempotencyKey
    };

    try {
      const updatedAudit = await transitionAudit(audit.id, payload);

      setSuccessNotice(
        isRtl
          ? 'تم اعتماد جاهزية التدقيق بنجاح وترقية الحالة إلى Ready (جاهز للبدء).'
          : 'Audit promoted to Ready successfully.'
      );

      // Trigger state and timeline synchronization in parent
      await onSuccess(updatedAudit);

      // Brief pause so the user sees the confirmation notice before close
      setTimeout(() => {
        onClose();
      }, 1000);
    } catch (err: unknown) {
      setSubmitting(false);
      const errorObj = err as { status?: number; errorCode?: string; message?: string };
      const status = errorObj?.status;
      const code = errorObj?.errorCode;

      let msg = isRtl
        ? 'حدث خطأ غير متوقع أثناء اعتماد جاهزية التدقيق.'
        : 'An unexpected error occurred during audit promotion.';

      if (status === 400) {
        if (code === 'LEAD_AUDITOR_REQUIRED') {
          msg = isRtl
            ? 'لا يمكن ترقية التدقيق إلى Ready دون تعيين مدقق رئيس نشط أولاً.'
            : 'Cannot promote audit to Ready without an active assigned Lead Auditor.';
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
            ? 'بيانات التدقيق غير صالحة للاعتماد (HTTP 400).'
            : 'Invalid audit promotion request (HTTP 400).';
        }
      } else if (status === 401) {
        msg = isRtl
          ? 'انتهت صلاحية الجلسة، يرجى تسجيل الدخول مجدداً.'
          : 'Session expired. Please log in again.';
      } else if (status === 403) {
        msg = isRtl
          ? 'ليس لديك الصلاحية لاعتماد هذا الإجراء؛ هذه العملية مخصصة لمدير الجودة حصرياً.'
          : 'Forbidden: You do not have permission to execute this transition.';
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
            ? 'تسلسل الانتقال غير صالح؛ لا يمكن الترقية إلى Ready إلا من مسودة Draft.'
            : 'Invalid transition sequence; promotion to Ready is only permitted from Draft.';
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
          <div className="flex items-center gap-2">
            <div className="p-2 bg-blue-100 rounded-lg text-zu-primary">
              <ShieldCheck className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl ? 'اعتماد جاهزية التدقيق الإداري (T-01)' : 'Promote Audit to Ready (T-01)'}
              </h3>
              <p className="text-xs text-zu-text-muted">
                {step === 1
                  ? isRtl
                    ? 'الخطوة 1 من 2: مبرر واعتماد الجاهزية'
                    : 'Step 1 of 2: Reason & Preconditions'
                  : isRtl
                  ? 'الخطوة 2 من 2: مراجعة وتأكيد القرار النهائي'
                  : 'Step 2 of 2: Review & Final Confirmation'}
              </p>
            </div>
          </div>

          <button
            onClick={handleClose}
            disabled={submitting}
            className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-slate-100 transition-colors disabled:opacity-50"
            aria-label={isRtl ? 'إغلاق' : 'Close'}
            title={isRtl ? 'إغلاق' : 'Close'}
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Modal Body */}
        <div className="p-6 overflow-y-auto flex-1 space-y-4 text-xs">
          {/* Error Notice */}
          {errorMessage && (
            <div className="p-3 bg-red-50 border border-red-200 rounded-xl text-red-700 flex items-start gap-2 animate-in fade-in">
              <AlertCircle className="w-4 h-4 text-red-600 shrink-0 mt-0.5" />
              <div className="flex-1 text-[11px] font-medium leading-relaxed">
                {errorMessage}
              </div>
            </div>
          )}

          {/* Success Notice */}
          {successNotice && (
            <div className="p-3 bg-emerald-50 border border-emerald-200 rounded-xl text-emerald-800 flex items-center gap-2 animate-in fade-in">
              <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0" />
              <span className="text-[11px] font-semibold">{successNotice}</span>
            </div>
          )}

          {/* STEP 1: Reason and Details Input */}
          {step === 1 && (
            <div className="space-y-4">
              {/* Audit Summary Card */}
              <div className="p-3.5 rounded-xl border border-zu-border bg-slate-50/70 space-y-2.5">
                <div className="flex items-center justify-between pb-2 border-b border-zu-border/60">
                  <div className="flex items-center gap-2">
                    <Building2 className="w-4 h-4 text-zu-primary" />
                    <span className="font-bold text-zu-text">
                      {isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn}
                    </span>
                    <span className="font-mono text-[10px] text-zu-text-muted" dir="ltr">
                      ({audit.organizationalUnitCode})
                    </span>
                  </div>
                  <span className="font-mono text-[11px] font-semibold text-zu-primary" dir="ltr">
                    {audit.standardCode}
                  </span>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5 text-[11px]">
                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'رقم التدقيق المرجعي:' : 'Audit Reference ID:'}</span>
                    <span className="font-mono text-zu-text font-semibold truncate block select-all" dir="ltr">
                      {audit.id}
                    </span>
                  </div>

                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'دورة التدقيق:' : 'Audit Cycle:'}</span>
                    <span className="text-zu-text font-medium">
                      {audit.auditCycleCode ? (
                        <span className="font-mono text-blue-800 bg-blue-50 px-1.5 py-0.5 rounded border border-blue-200" dir="ltr">
                          {audit.auditCycleCode}
                        </span>
                      ) : (
                        <span className="text-zu-text-muted italic">{isRtl ? 'غير محددة' : 'Unspecified'}</span>
                      )}
                    </span>
                  </div>

                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'المدقق الرئيس المعين:' : 'Assigned Lead Auditor:'}</span>
                    <span className="font-semibold text-zu-text flex items-center gap-1 mt-0.5">
                      <UserCheck className="w-3.5 h-3.5 text-zu-text-muted" />
                      {audit.leadAuditorNameAr ? (
                        <span className="text-emerald-700 font-bold">{audit.leadAuditorNameAr}</span>
                      ) : (
                        <span className="text-zu-text-muted italic">{isRtl ? 'غير معين (بإدارة مدير الجودة)' : 'QM-Managed (Optional)'}</span>
                      )}
                    </span>
                  </div>

                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الفترة المجدولة:' : 'Scheduled Period:'}</span>
                    <span className="font-mono text-zu-text font-medium flex items-center gap-1 mt-0.5" dir="ltr">
                      <Calendar className="w-3.5 h-3.5 text-slate-400" />
                      {audit.startDate} → {audit.endDate}
                    </span>
                  </div>
                </div>

                {/* State Transition Flow Indicator */}
                <div className="pt-2 border-t border-zu-border/50 flex items-center justify-between text-[11px]">
                  <span className="text-zu-text-muted">{isRtl ? 'مسار الحركة المستهدف:' : 'Target State Transition:'}</span>
                  <div className="flex items-center gap-2">
                    <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-slate-100 text-slate-700 border border-slate-300">
                      {isRtl ? 'مسودة (Draft)' : 'Draft'}
                    </span>
                    <NextArrow className="w-3 h-3 text-slate-400" />
                    <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-blue-100 text-blue-800 border border-blue-300 font-bold">
                      {isRtl ? 'جاهز للبدء (Ready)' : 'Ready'}
                    </span>
                  </div>
                </div>
              </div>

              {/* Reason Input */}
              <div className="space-y-1.5">
                <div className="flex items-center justify-between">
                  <label className="text-[11px] font-bold text-zu-text block">
                    {isRtl ? 'مبرر اعتماد الجاهزية (إلزامي):' : 'Promotion Reason (Required):'}
                    <span className="text-red-500 ms-1">*</span>
                  </label>
                  <span className={`text-[10px] font-mono ${trimmedReason.length > 500 ? 'text-red-600 font-bold' : 'text-zu-text-muted'}`}>
                    {trimmedReason.length} / 500
                  </span>
                </div>

                <textarea
                  value={reason}
                  onChange={e => setReason(e.target.value)}
                  disabled={submitting}
                  maxLength={550}
                  rows={4}
                  placeholder={
                    isRtl
                      ? 'أدخل مبرر اعتماد جاهزية التدقيق، وتأكيد تعيين المدقق الرئيس وصلاحية التواريخ...'
                      : 'Enter reason for promoting audit to Ready, verifying Lead Auditor and scheduling dates...'
                  }
                  className="w-full p-3 rounded-xl border border-zu-border text-xs focus:outline-zu-primary focus:border-zu-primary bg-white transition-colors resize-none leading-relaxed"
                />

                <div className="flex items-center justify-between text-[10px] text-zu-text-muted">
                  <span>
                    {trimmedReason.length > 0 && trimmedReason.length < 5 && (
                      <span className="text-amber-600 font-medium">
                        {isRtl ? 'السبب قصير جداً (الحد الأدنى 5 أحرف)' : 'Reason is too short (min 5 characters)'}
                      </span>
                    )}
                  </span>
                  <span>{isRtl ? 'يتم توثيق المبرر في سجل الحركات الدائم' : 'Recorded in permanent transition history'}</span>
                </div>
              </div>
            </div>
          )}

          {/* STEP 2: Review and Confirm Step */}
          {step === 2 && (
            <div className="space-y-4 animate-in fade-in duration-100">
              <div className="p-4 rounded-xl border border-blue-200 bg-blue-50/50 space-y-3">
                <div className="flex items-center gap-2 text-blue-900 font-bold text-xs pb-2 border-b border-blue-200">
                  <CheckCircle2 className="w-4 h-4 text-blue-600" />
                  <span>{isRtl ? 'ملخص القرار النهائي قبل الاعتماد' : 'Decision Summary & Final Review'}</span>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 text-[11px]">
                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الوحدة التنظيمية:' : 'Organizational Unit:'}</span>
                    <span className="font-bold text-zu-text">
                      {isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn}
                    </span>
                  </div>

                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'المدقق الرئيس:' : 'Lead Auditor:'}</span>
                    <span className="font-bold text-emerald-800">
                      {audit.leadAuditorNameAr}
                    </span>
                  </div>

                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الحالة الحالية ➔ المستهدفة:' : 'Transition:'}</span>
                    <span className="font-semibold text-zu-text">
                      Draft ➔ <strong className="text-blue-700">Ready</strong>
                    </span>
                  </div>

                  <div>
                    <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الفترة المجدولة:' : 'Dates:'}</span>
                    <span className="font-mono text-zu-text" dir="ltr">
                      {audit.startDate} → {audit.endDate}
                    </span>
                  </div>
                </div>

                <div className="pt-2 border-t border-blue-200/60">
                  <span className="text-zu-text-muted block text-[10px] mb-1">{isRtl ? 'المبرر المدخل:' : 'Entered Reason:'}</span>
                  <div className="bg-white p-2.5 rounded-lg border border-blue-200 text-zu-text text-[11px] leading-relaxed whitespace-pre-wrap">
                    {trimmedReason}
                  </div>
                </div>

                {/* Technical Idempotency Key Info */}
                <div className="pt-2 border-t border-blue-200/60 flex items-center justify-between text-[10px] text-zu-text-muted">
                  <div className="flex items-center gap-1.5 flex-1 min-w-0">
                    <Key className="w-3 h-3 text-slate-400 shrink-0" />
                    <span className="truncate font-mono" dir="ltr">
                      {idempotencyKey}
                    </span>
                  </div>
                  <button
                    type="button"
                    onClick={handleCopyKey}
                    className="p-1 hover:text-zu-primary text-slate-500 rounded ms-2 transition-colors shrink-0"
                    title={isRtl ? 'نسخ مفتاح الأصالة' : 'Copy Idempotency Key'}
                  >
                    {copiedKey ? <Check className="w-3 h-3 text-status-success" /> : <Copy className="w-3 h-3" />}
                  </button>
                </div>
              </div>

              <div className="p-3 bg-slate-50 border border-slate-200 rounded-xl text-[11px] text-zu-text-muted leading-relaxed">
                {isRtl
                  ? 'سيؤدي هذا الإجراء إلى ترقية حالة التدقيق رسمياً إلى «جاهز للبدء (Ready)»، وتوثيق الانتقال في سجل الحركات الدائم للمنظومة.'
                  : 'This action will officially promote the audit status to "Ready", recording the transition in the permanent workflow history.'}
              </div>
            </div>
          )}
        </div>

        {/* Modal Footer */}
        <div className="p-4 border-t border-zu-border bg-zu-subtle/40 flex items-center justify-between">
          <div>
            {step === 2 && (
              <button
                type="button"
                onClick={handleBackStep}
                disabled={submitting}
                className="flex items-center gap-1 px-3 py-1.5 rounded-lg border border-zu-border bg-white text-zu-text text-xs font-medium hover:bg-zu-subtle transition-colors disabled:opacity-50"
              >
                <BackArrow className="w-3.5 h-3.5" />
                <span>{isRtl ? 'رجوع للتعديل' : 'Back to Edit'}</span>
              </button>
            )}
          </div>

          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={handleClose}
              disabled={submitting}
              className="px-4 py-1.5 rounded-lg bg-white border border-zu-border text-xs font-semibold text-zu-text hover:bg-zu-subtle transition-colors disabled:opacity-50"
            >
              {isRtl ? 'إلغاء' : 'Cancel'}
            </button>

            {step === 1 ? (
              <button
                type="button"
                onClick={handleNextStep}
                disabled={!canProceed || submitting}
                className="flex items-center gap-1.5 px-4 py-1.5 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs disabled:opacity-50 disabled:cursor-not-allowed"
              >
                <span>{isRtl ? 'متابعة للمراجعة' : 'Proceed to Review'}</span>
                <NextArrow className="w-3.5 h-3.5" />
              </button>
            ) : (
              <button
                type="button"
                onClick={handleConfirmPromotion}
                disabled={submitting}
                className="flex items-center gap-1.5 px-4 py-1.5 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs disabled:opacity-50 disabled:cursor-not-allowed"
              >
                {submitting ? (
                  <>
                    <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                    <span>{isRtl ? 'جاري الاعتماد...' : 'Promoting...'}</span>
                  </>
                ) : (
                  <>
                    <CheckCircle2 className="w-3.5 h-3.5" />
                    <span>{isRtl ? 'تأكيد اعتماد الجاهزية (Ready)' : 'Confirm Promotion (Ready)'}</span>
                  </>
                )}
              </button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
};
