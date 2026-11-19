import React, { useState } from 'react';
import { 
  UserX, 
  AlertTriangle, 
  X, 
  ArrowLeft, 
  ArrowRight, 
  CheckCircle2, 
  RefreshCw,
  Building2,
  Users
} from 'lucide-react';
import type { QualityOfficerItem } from '../../types/api';
import { removeQualityOfficer } from '../../services/api';

interface RemoveOfficerModalProps {
  isOpen: boolean;
  onClose: () => void;
  unit: QualityOfficerItem | null;
  onSuccess: () => Promise<void>;
  isRtl: boolean;
}

export const RemoveOfficerModal: React.FC<RemoveOfficerModalProps> = ({
  isOpen,
  onClose,
  unit,
  onSuccess,
  isRtl
}) => {
  const [step, setStep] = useState<1 | 2>(1);
  const [reason, setReason] = useState<string>('');
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successNotice, setSuccessNotice] = useState<string | null>(null);

  if (!isOpen || !unit) {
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
  const isValidReason = trimmedReason.length >= 5;

  const handleNextStep = () => {
    if (!isValidReason) {
      setErrorMessage(
        isRtl 
          ? 'سبب إنهاء التكليف إلزامي ويجب ألا يقل عن 5 أحرف (باستثناء المسافات).' 
          : 'Termination reason is required and must be at least 5 characters (excluding whitespace).'
      );
      return;
    }
    setErrorMessage(null);
    setStep(2);
  };

  const handleBackStep = () => {
    setErrorMessage(null);
    setStep(1);
  };

  const handleConfirmRemoval = async () => {
    if (!isValidReason) {
      setErrorMessage(isRtl ? 'سبب إنهاء التكليف غير صالح أو يقل عن 5 أحرف.' : 'Invalid termination reason.');
      setStep(1);
      return;
    }

    setSubmitting(true);
    setErrorMessage(null);

    try {
      await removeQualityOfficer(unit.organizationalUnitId, trimmedReason);

      setSuccessNotice(
        isRtl 
          ? 'تم إنهاء تكليف مسؤول الجودة وتحديث حالة الوحدة إلى «غير مكلّف» بنجاح.' 
          : 'Quality officer appointment terminated successfully. Unit is now Unassigned.'
      );

      // Trigger data reload in parent component
      await onSuccess();

      // Brief delay so user sees confirmation before modal closes
      setTimeout(() => {
        onClose();
      }, 1200);
    } catch (err: unknown) {
      const errorObj = err as { status?: number; errorCode?: string; message?: string };
      const status = errorObj?.status;

      if (status === 409) {
        setErrorMessage(
          isRtl 
            ? 'تعارض في البيانات: تم إنهاء التكليف مسبقاً أو لم تعد الوحدة تملك مسؤول جودة نشط. جاري تحديث البيانات تلقائياً...' 
            : 'Conflict: This officer appointment has already been modified or the unit has no active officer. Refreshing data...'
        );
        // Automatically sync unit data with backend on conflict
        try {
          await onSuccess();
        } catch {
          // Ignore secondary refresh errors
        }
      } else if (status === 403) {
        setErrorMessage(
          isRtl 
            ? 'ليس لديك الصلاحية لتنفيذ هذا الإجراء. تقتصر صلاحية الإزالة على مدير الجودة فقط.' 
            : 'Access denied: Only Quality Managers are authorized to remove officers.'
        );
      } else if (status === 401) {
        setErrorMessage(
          isRtl 
            ? 'انتهت صلاحية جلسة العمل. يرجى تسجيل الدخول مجدداً.' 
            : 'Session expired. Please log in again.'
        );
      } else if (status === 400) {
        setErrorMessage(
          isRtl 
            ? 'بيانات غير صالحة: يرجى التحقق من سبب إنهاء التكليف وألا يقل عن 5 أحرف.' 
            : 'Invalid request: Please ensure the termination reason is at least 5 characters.'
        );
        setStep(1);
      } else {
        setErrorMessage(
          isRtl 
            ? 'حدث خطأ أثناء معالجة طلب إنهاء التكليف. يرجى المحاولة مرة أخرى لاحقاً.' 
            : 'An error occurred while processing officer removal. Please try again later.'
        );
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div 
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4 animate-in fade-in duration-200"
      dir={isRtl ? 'rtl' : 'ltr'}
    >
      <div 
        className="bg-white rounded-2xl border border-zu-border shadow-2xl w-full max-w-lg overflow-hidden flex flex-col max-h-[90vh]"
        onClick={(e) => e.stopPropagation()}
      >
        {/* Modal Header */}
        <div className="flex items-center justify-between p-5 border-b border-zu-border bg-gradient-to-r from-rose-50/70 via-white to-rose-50/30">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-rose-100 border border-rose-200 text-rose-700 flex items-center justify-center shrink-0 shadow-xs">
              <UserX className="w-5 h-5 text-rose-600" />
            </div>
            <div>
              <h2 className="text-base font-bold text-zu-text">
                {isRtl ? 'إنهاء تكليف وإزالة مسؤول الجودة' : 'Remove Quality Officer'}
              </h2>
              <p className="text-xs text-zu-text-muted">
                {step === 1 
                  ? (isRtl ? 'الخطوة 1 من 2: مبرر وتفاصيل الإزالة' : 'Step 1 of 2: Details & Reason') 
                  : (isRtl ? 'الخطوة 2 من 2: مراجعة القرار النهائي' : 'Step 2 of 2: Decision Review')}
              </p>
            </div>
          </div>

          <button
            onClick={handleClose}
            disabled={submitting}
            className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-zu-subtle transition-colors disabled:opacity-50"
            aria-label={isRtl ? 'إغلاق' : 'Close'}
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Modal Body */}
        <div className="p-6 overflow-y-auto space-y-5 flex-1">
          {/* Target Unit & Officer Summary Box */}
          <div className="p-4 rounded-xl border border-zu-border bg-zu-subtle/50 space-y-2">
            <div className="flex items-center justify-between text-xs">
              <div className="flex items-center gap-2">
                <Building2 className="w-4 h-4 text-zu-primary" />
                <span className="font-bold text-zu-text">
                  {isRtl ? unit.organizationalUnitNameAr : unit.organizationalUnitNameEn}
                </span>
              </div>
              <span className="font-mono text-[10px] font-bold px-2 py-0.5 rounded bg-blue-100 text-zu-primary border border-blue-200">
                <span dir="ltr">{unit.organizationalUnitCode}</span>
              </span>
            </div>

            <div className="flex items-center justify-between pt-2 border-t border-zu-border/60 text-xs">
              <div className="flex items-center gap-2">
                <Users className="w-4 h-4 text-zu-text-muted" />
                <span className="text-zu-text-muted">{isRtl ? 'المسؤول الحالي:' : 'Current Officer:'}</span>
                <span className="font-bold text-zu-text">{unit.officerFullNameAr}</span>
              </div>
              <span className="text-[10px] font-semibold px-2 py-0.5 rounded-full bg-green-100 text-green-800">
                {isRtl ? 'معين ونشط' : 'Active'}
              </span>
            </div>
          </div>

          {/* Success Notification */}
          {successNotice && (
            <div className="p-3.5 rounded-xl bg-green-50 border border-green-200 text-green-900 text-xs flex items-center gap-2 animate-in fade-in">
              <CheckCircle2 className="w-4 h-4 text-green-600 shrink-0" />
              <span className="font-semibold">{successNotice}</span>
            </div>
          )}

          {/* Error Banner */}
          {errorMessage && (
            <div className="p-3.5 rounded-xl bg-rose-50 border border-rose-200 text-rose-900 text-xs flex items-start gap-2.5 animate-in fade-in">
              <AlertTriangle className="w-4 h-4 text-rose-600 shrink-0 mt-0.5" />
              <div className="flex-1 font-medium leading-relaxed">
                {errorMessage}
              </div>
            </div>
          )}

          {/* STEP 1: Removal Information & Reason Input */}
          {step === 1 && (
            <div className="space-y-4">
              {/* Caution / Warning Notice */}
              <div className="p-4 rounded-xl bg-amber-50/80 border border-amber-200/90 text-amber-950 text-xs space-y-1.5 leading-relaxed">
                <div className="flex items-center gap-2 font-bold text-amber-900">
                  <AlertTriangle className="w-4 h-4 text-amber-700 shrink-0" />
                  <span>{isRtl ? 'تنبيه إداري وقانوني هام:' : 'Important Administrative Notice:'}</span>
                </div>
                <p className="text-amber-900/90 pr-6">
                  {isRtl 
                    ? 'سيؤدي تنفيذ هذا القرار إلى إنهاء تكليف مسؤول الجودة فوراً وسحب صلاحياته المخصصة لهذه الوحدة التنظيمية، وتصبح حالة الوحدة «غير مكلّف» (Unassigned). لا يمكن التراجع عن هذا الإجراء إلا بقرار تكليف جديد.' 
                    : 'This action will immediately terminate the officer’s assignment, revoke their unit-scoped permissions, and leave the unit Unassigned. Lineage will be preserved in the audit log.'}
                </p>
              </div>

              {/* Termination Reason Field */}
              <div className="space-y-1.5">
                <div className="flex items-center justify-between text-xs">
                  <label htmlFor="termination-reason" className="font-bold text-zu-text flex items-center gap-1">
                    <span>{isRtl ? 'سبب إنهاء التكليف المعتمد' : 'Official Termination Reason'}</span>
                    <span className="text-rose-600 font-bold">*</span>
                  </label>
                  <span className={`text-[11px] font-mono ${trimmedReason.length >= 5 ? 'text-green-700 font-semibold' : 'text-zu-text-muted'}`}>
                    {trimmedReason.length} / 5 {isRtl ? 'أحرف كحد أدنى' : 'chars min'}
                  </span>
                </div>

                <textarea
                  id="termination-reason"
                  rows={4}
                  value={reason}
                  onChange={(e) => setReason(e.target.value)}
                  placeholder={
                    isRtl 
                      ? 'أدخل مبرر أو قرار إنهاء التكليف الصادر عن إدارة الجودة (مثال: إعادة هيكلة، نقل مهام، إنهاء التفرغ)...' 
                      : 'Provide the official administrative justification for terminating this appointment...'
                  }
                  className={`w-full p-3 rounded-xl border text-xs text-zu-text focus:outline-hidden transition-all resize-none leading-relaxed ${
                    reason.length > 0 && trimmedReason.length < 5
                      ? 'border-rose-300 focus:border-rose-500 bg-rose-50/20'
                      : 'border-zu-border focus:border-zu-primary bg-white'
                  }`}
                  disabled={submitting}
                />

                {reason.length > 0 && trimmedReason.length < 5 && (
                  <p className="text-[11px] text-rose-600 font-medium">
                    {isRtl 
                      ? 'السبب قصير جداً؛ يجب أن يحتوي على 5 أحرف فعلية على الأقل.' 
                      : 'Reason is too short; must contain at least 5 non-whitespace characters.'}
                  </p>
                )}
              </div>
            </div>
          )}

          {/* STEP 2: Final Decision Review */}
          {step === 2 && (
            <div className="space-y-4">
              <div className="p-3.5 rounded-xl bg-blue-50/70 border border-blue-200 text-xs text-blue-900 leading-relaxed">
                <span className="font-bold">{isRtl ? 'مراجعة القرار قبل الاعتماد:' : 'Review Before Confirmation:'}</span>
                <p className="mt-1 text-blue-800">
                  {isRtl 
                    ? 'يرجى مراجعة تفاصيل القرار أدناه والتأكد من صحة المبرر المعتمد قبل الضغط على زر الاعتماد النهائي.' 
                    : 'Please carefully review the summary below before executing final termination.'}
                </p>
              </div>

              {/* Decision Summary Card */}
              <div className="p-4 rounded-xl border border-zu-border bg-white shadow-xs space-y-3 text-xs">
                <div className="flex justify-between items-center py-1 border-b border-zu-border/50">
                  <span className="text-zu-text-muted">{isRtl ? 'الوحدة التنظيمية:' : 'Organizational Unit:'}</span>
                  <span className="font-bold text-zu-text">
                    {isRtl ? unit.organizationalUnitNameAr : unit.organizationalUnitNameEn} ({unit.organizationalUnitCode})
                  </span>
                </div>

                <div className="flex justify-between items-center py-1 border-b border-zu-border/50">
                  <span className="text-zu-text-muted">{isRtl ? 'المسؤول المنهى تكليفه:' : 'Officer to Remove:'}</span>
                  <span className="font-bold text-rose-700">{unit.officerFullNameAr}</span>
                </div>

                <div className="flex justify-between items-center py-1 border-b border-zu-border/50">
                  <span className="text-zu-text-muted">{isRtl ? 'الحالة بعد التنفيذ:' : 'Status After Removal:'}</span>
                  <span className="font-semibold text-slate-700 bg-slate-100 px-2 py-0.5 rounded text-[11px]">
                    {isRtl ? 'غير مكلّف (Unassigned)' : 'Unassigned'}
                  </span>
                </div>

                <div className="pt-1 space-y-1">
                  <span className="text-zu-text-muted font-bold block">
                    {isRtl ? 'سبب إنهاء التكليف المعتمد:' : 'Approved Termination Reason:'}
                  </span>
                  <div className="p-3 rounded-lg bg-zu-subtle border border-zu-border/60 text-zu-text font-medium leading-relaxed">
                    {trimmedReason}
                  </div>
                </div>
              </div>
            </div>
          )}
        </div>

        {/* Modal Footer Controls */}
        <div className="p-4 border-t border-zu-border bg-zu-subtle/40 flex items-center justify-between gap-3">
          {step === 1 ? (
            <>
              <button
                type="button"
                onClick={handleClose}
                disabled={submitting}
                className="px-4 py-2 rounded-xl border border-zu-border bg-white text-xs font-semibold text-zu-text hover:bg-zu-subtle transition-colors disabled:opacity-50"
              >
                {isRtl ? 'إلغاء' : 'Cancel'}
              </button>

              <button
                type="button"
                onClick={handleNextStep}
                disabled={!isValidReason || submitting}
                className="px-5 py-2 rounded-xl bg-zu-primary text-white text-xs font-bold hover:bg-zu-primary-dark transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-1.5 shadow-xs"
              >
                <span>{isRtl ? 'متابعة للمراجعة' : 'Proceed to Review'}</span>
                {isRtl ? <ArrowLeft className="w-3.5 h-3.5" /> : <ArrowRight className="w-3.5 h-3.5" />}
              </button>
            </>
          ) : (
            <>
              <button
                type="button"
                onClick={handleBackStep}
                disabled={submitting}
                className="px-4 py-2 rounded-xl border border-zu-border bg-white text-xs font-semibold text-zu-text hover:bg-zu-subtle transition-colors disabled:opacity-50 flex items-center gap-1"
              >
                {isRtl ? <ArrowRight className="w-3.5 h-3.5" /> : <ArrowLeft className="w-3.5 h-3.5" />}
                <span>{isRtl ? 'رجوع للتعديل' : 'Back to Edit'}</span>
              </button>

              <button
                type="button"
                onClick={handleConfirmRemoval}
                disabled={submitting}
                className="px-5 py-2 rounded-xl bg-rose-600 hover:bg-rose-700 text-white text-xs font-bold transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-2 shadow-xs"
              >
                {submitting ? (
                  <>
                    <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                    <span>{isRtl ? 'جاري تنفيذ الإزالة...' : 'Terminating Officer...'}</span>
                  </>
                ) : (
                  <>
                    <UserX className="w-3.5 h-3.5" />
                    <span>{isRtl ? 'تأكيد إنهاء التكليف والإزالة' : 'Confirm Termination & Removal'}</span>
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
