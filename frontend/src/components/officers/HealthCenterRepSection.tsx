import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  AlertCircle,
  AlertTriangle,
  Building2,
  CheckCircle2,
  History,
  RefreshCw,
  ShieldCheck,
  UserCheck,
  UserPlus,
  UserX,
  X
} from 'lucide-react';
import type {
  HealthCenterRepCandidateDto,
  HealthCenterRepCurrentDto,
  HealthCenterRepHistoryItemDto
} from '../../types/api';
import {
  assignHealthCenterRep,
  fetchHealthCenterRepCandidates,
  fetchHealthCenterRepCurrent,
  fetchHealthCenterRepHistory,
  replaceHealthCenterRep,
  revokeHealthCenterRep
} from '../../services/api';

interface HealthCenterRepSectionProps {
  isRtl: boolean;
}

type ModalMode = 'assign' | 'replace' | 'revoke' | null;

export const HealthCenterRepSection: React.FC<HealthCenterRepSectionProps> = ({ isRtl }) => {
  const [current, setCurrent] = useState<HealthCenterRepCurrentDto | null>(null);
  const [candidates, setCandidates] = useState<HealthCenterRepCandidateDto[]>([]);
  const [history, setHistory] = useState<HealthCenterRepHistoryItemDto[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [loadError, setLoadError] = useState<string | null>(null);

  const [showHistory, setShowHistory] = useState<boolean>(false);
  const [modalMode, setModalMode] = useState<ModalMode>(null);
  const [candidateSearch, setCandidateSearch] = useState<string>('');
  const [selectedUserId, setSelectedUserId] = useState<string>('');
  const [reason, setReason] = useState<string>('');
  const [revokeConfirmStep, setRevokeConfirmStep] = useState<boolean>(false);
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [feedbackBanner, setFeedbackBanner] = useState<string | null>(null);

  const loadAll = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const [currRes, candRes, histRes] = await Promise.all([
        fetchHealthCenterRepCurrent(),
        fetchHealthCenterRepCandidates(),
        fetchHealthCenterRepHistory()
      ]);
      setCurrent(currRes);
      setCandidates(candRes);
      setHistory(histRes);
    } catch (err: any) {
      setLoadError(
        err?.message ||
          (isRtl
            ? 'تعذر تحميل بيانات تكليف ممثل المركز الصحي.'
            : 'Failed to load Health Center representative governance state.')
      );
    } finally {
      setLoading(false);
    }
  }, [isRtl]);

  useEffect(() => {
    loadAll();
  }, [loadAll]);

  const selectableCandidates = useMemo(() => {
    const q = candidateSearch.trim().toLowerCase();
    return candidates.filter((c) => {
      if (modalMode === 'replace' && c.isCurrentHealthCenterRep) {
        return false;
      }
      if (!q) return true;
      return (
        c.fullNameAr.toLowerCase().includes(q) ||
        c.fullNameEn.toLowerCase().includes(q) ||
        c.username.toLowerCase().includes(q) ||
        (c.employeeNumber ?? '').toLowerCase().includes(q) ||
        c.email.toLowerCase().includes(q)
      );
    });
  }, [candidates, candidateSearch, modalMode]);

  const openModal = (mode: Exclude<ModalMode, null>) => {
    setActionError(null);
    setReason('');
    setCandidateSearch('');
    setSelectedUserId('');
    setRevokeConfirmStep(false);
    setModalMode(mode);
  };

  const closeModal = () => {
    if (submitting) return;
    setModalMode(null);
    setActionError(null);
    setRevokeConfirmStep(false);
  };

  const trimmedReason = reason.trim();
  const isReasonValid = trimmedReason.length >= 5;

  const handleSubmitAssignOrReplace = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedUserId) {
      setActionError(
        isRtl
          ? 'يرجى اختيار موظف جامعي مؤهل من القائمة.'
          : 'Please select an eligible university employee.'
      );
      return;
    }
    if (!isReasonValid) {
      setActionError(
        isRtl
          ? 'سبب التكليف/الاستبدال إلزامي ويجب ألا يقل عن 5 أحرف.'
          : 'Official reason is required and must be at least 5 characters.'
      );
      return;
    }

    setSubmitting(true);
    setActionError(null);
    try {
      if (modalMode === 'assign') {
        await assignHealthCenterRep({ userId: selectedUserId, reason: trimmedReason });
        setFeedbackBanner(
          isRtl
            ? 'تم تكليف ممثل المركز الصحي (ROLE_HEALTH_CENTER_REP) بنجاح لوحدة HEALTH_CENTER.'
            : 'Assigned Health Center Representative (ROLE_HEALTH_CENTER_REP) strictly for HEALTH_CENTER.'
        );
      } else if (modalMode === 'replace') {
        await replaceHealthCenterRep({ newUserId: selectedUserId, reason: trimmedReason });
        setFeedbackBanner(
          isRtl
            ? 'تم استبدال ممثل المركز الصحي ضمن معاملة ذرية واحدة وحفظ السجل والطلبات السابقة.'
            : 'Replaced Health Center Representative transactionally while preserving submission and assignment history.'
        );
      }
      setModalMode(null);
      await loadAll();
    } catch (err: any) {
      setActionError(
        err?.message ||
          (isRtl ? 'فشل تنفيذ العملية المطلوبة.' : 'Failed to execute Health Center representative operation.')
      );
    } finally {
      setSubmitting(false);
    }
  };

  const handleSubmitRevoke = async () => {
    if (!isReasonValid) {
      setActionError(
        isRtl
          ? 'سبب سحب التكليف إلزامي ويجب ألا يقل عن 5 أحرف.'
          : 'Revocation reason is required and must be at least 5 characters.'
      );
      setRevokeConfirmStep(false);
      return;
    }

    setSubmitting(true);
    setActionError(null);
    try {
      await revokeHealthCenterRep({ reason: trimmedReason });
      setFeedbackBanner(
        isRtl
          ? 'تم سحب صلاحية ممثل المركز الصحي بنجاح وإبطال أي جلسة نشطة مع حفظ السجل التاريخي.'
          : 'Revoked Health Center representative access immediately and preserved assignment history.'
      );
      setModalMode(null);
      await loadAll();
    } catch (err: any) {
      setActionError(
        err?.message ||
          (isRtl ? 'تعذر سحب تكليف ممثل المركز الصحي.' : 'Failed to revoke Health Center representative.')
      );
    } finally {
      setSubmitting(false);
    }
  };

  const renderStatusBadge = (status: string) => {
    if (status === 'Active') {
      return (
        <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-emerald-100 text-emerald-800 border border-emerald-200">
          {isRtl ? 'نشط (Active)' : 'Active'}
        </span>
      );
    }
    if (status === 'Replaced') {
      return (
        <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-amber-100 text-amber-800 border border-amber-200">
          {isRtl ? 'مستبدل (Replaced)' : 'Replaced'}
        </span>
      );
    }
    if (status === 'Revoked') {
      return (
        <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-rose-100 text-rose-800 border border-rose-200">
          {isRtl ? 'مسحوب (Revoked)' : 'Revoked'}
        </span>
      );
    }
    return (
      <span className="px-2.5 py-0.5 rounded-full text-[11px] font-semibold bg-slate-100 text-slate-600 border border-slate-200">
        {isRtl ? 'غير مكلّف (Unassigned)' : 'Unassigned'}
      </span>
    );
  };

  return (
    <section
      data-testid="hc-rep-section"
      className="bg-white rounded-xl border border-sky-200 shadow-xs overflow-hidden"
    >
      {/* Section Header — Strictly Independent from ROLE_QUALITY_OFFICER */}
      <div className="p-5 bg-gradient-to-l from-sky-50 via-white to-white border-b border-sky-200/70 flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-start gap-3">
          <div className="w-10 h-10 rounded-xl bg-sky-700 text-white flex items-center justify-center shrink-0">
            <Building2 className="w-5 h-5" />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h3 className="text-base font-bold text-zu-text">
                {isRtl
                  ? 'المكلّف برفع تقارير المركز الصحي (Health Center Submission Officer)'
                  : 'Health Center Submission Officer Governance'}
              </h3>
              <span className="font-mono text-[10px] font-bold px-2 py-0.5 rounded bg-sky-100 text-sky-900 border border-sky-200" dir="ltr">
                HEALTH_CENTER
              </span>
            </div>
            <p className="text-xs text-zu-text-muted mt-1">
              {isRtl
                ? 'إدارة حصرية لمدير الجودة لاختيار، استبدال، وسحب تكليف الموظف المكلّف بإعداد ورفع تقارير المركز الصحي.'
                : 'Exclusive Quality Manager administration to appoint, replace, and revoke the delegated Health Center Submission Officer.'}
            </p>
          </div>
        </div>

        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => setShowHistory((v) => !v)}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg border border-zu-border bg-white text-xs font-semibold text-zu-text hover:bg-zu-subtle transition-colors"
            data-testid="hc-rep-toggle-history-btn"
          >
            <History className="w-3.5 h-3.5 text-zu-text-muted" />
            <span>
              {showHistory
                ? isRtl
                  ? 'إخفاء سجل التكليفات'
                  : 'Hide History'
                : isRtl
                  ? `سجل تكليفات رفع التقارير (${history.length})`
                  : `Submission Officer History (${history.length})`}
            </span>
          </button>

          <button
            type="button"
            onClick={loadAll}
            disabled={loading}
            className="p-1.5 rounded-lg border border-zu-border bg-white text-zu-text-muted hover:text-zu-text hover:bg-zu-subtle transition-colors"
            title={isRtl ? 'تحديث بيانات ممثل المركز الصحي' : 'Refresh representative status'}
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </div>

      {/* Feedback or Error Banner */}
      <div className="p-5 space-y-4">
        {feedbackBanner && (
          <div
            role="status"
            className="p-3 rounded-lg bg-emerald-50 border border-emerald-200 text-emerald-900 text-xs flex items-center justify-between gap-2"
          >
            <div className="flex items-center gap-2">
              <CheckCircle2 className="w-4 h-4 text-emerald-700 shrink-0" />
              <span>{feedbackBanner}</span>
            </div>
            <button
              type="button"
              onClick={() => setFeedbackBanner(null)}
              className="text-emerald-700 hover:text-emerald-950"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          </div>
        )}

        {loadError && (
          <div
            role="alert"
            className="p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center gap-2"
          >
            <AlertCircle className="w-4 h-4 shrink-0" />
            <span>{loadError}</span>
          </div>
        )}

        {/* Current Representative Status Card */}
        {loading && !current ? (
          <div className="p-6 text-center text-xs text-zu-text-muted">
            {isRtl ? 'جارٍ تحميل حالة المكلّف برفع تقارير المركز الصحي...' : 'Loading Health Center Submission Officer status...'}
          </div>
        ) : (
          <div className="grid grid-cols-1 lg:grid-cols-3 gap-4 items-stretch">
            <div className="lg:col-span-2 p-4 rounded-xl bg-zu-subtle border border-zu-border flex flex-col justify-between gap-3">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  <ShieldCheck className="w-4 h-4 text-sky-700" />
                  <span className="text-xs font-bold text-zu-text">
                    {isRtl ? 'المكلّف الحالي برفع تقارير المركز الصحي' : 'Current Health Center Submission Officer'}
                  </span>
                </div>
                {renderStatusBadge(current?.hasActiveRep ? 'Active' : 'Unassigned')}
              </div>

              {current?.hasActiveRep ? (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 text-xs bg-white p-3.5 rounded-lg border border-zu-border/70">
                  <div>
                    <span className="text-[11px] text-zu-text-muted block">
                      {isRtl ? 'الاسم الكامل:' : 'Full Name:'}
                    </span>
                    <span className="font-bold text-zu-text text-sm" data-testid="hc-rep-current-name">
                      {isRtl ? current.fullNameAr : current.fullNameEn || current.fullNameAr}
                    </span>
                    {current.employeeNumber && (
                      <span className="ms-2 font-mono text-[11px] px-1.5 py-0.5 rounded bg-sky-50 text-sky-900 border border-sky-200" dir="ltr">
                        #{current.employeeNumber}
                      </span>
                    )}
                  </div>

                  <div>
                    <span className="text-[11px] text-zu-text-muted block">
                      {isRtl ? 'البريد الجامعي:' : 'University Email:'}
                    </span>
                    <span className="font-mono text-zu-text" dir="ltr">
                      {current.email}
                    </span>
                  </div>

                  <div>
                    <span className="text-[11px] text-zu-text-muted block">
                      {isRtl ? 'تاريخ بدء التكليف:' : 'Effective From:'}
                    </span>
                    <span className="text-zu-text">
                      {current.effectiveFromUtc
                        ? new Date(current.effectiveFromUtc).toLocaleString(isRtl ? 'ar-JO' : 'en-US')
                        : '—'}
                    </span>
                  </div>

                  <div>
                    <span className="text-[11px] text-zu-text-muted block">
                      {isRtl ? 'صدر التكليف بواسطة:' : 'Assigned By:'}
                    </span>
                    <span className="text-zu-text">{current.assignedByNameAr || '—'}</span>
                  </div>

                  {current.reason && (
                    <div className="sm:col-span-2 pt-2 border-t border-zu-border/50">
                      <span className="text-[11px] text-zu-text-muted block">
                        {isRtl ? 'مبرر التكليف:' : 'Assignment Reason:'}
                      </span>
                      <p className="text-zu-text mt-0.5">{current.reason}</p>
                    </div>
                  )}
                </div>
              ) : (
                <div className="bg-white p-4 rounded-lg border border-dashed border-zu-border text-xs text-zu-text-muted" data-testid="hc-rep-unassigned-state">
                  <p className="font-semibold text-zu-text mb-1">
                    {isRtl
                      ? 'لا يوجد مكلّف نشط حالياً برفع تقارير المركز الصحي.'
                      : 'No Health Center Submission Officer is currently assigned to HEALTH_CENTER.'}
                  </p>
                  <p>
                    {isRtl
                      ? 'يمكن لمدير الجودة تكليف موظف جامعي مؤهل لتولي إعداد ورفع طلبات التسليم الخاصة بالمركز الصحي فقط.'
                      : 'As Quality Manager, you may assign one active eligible university employee to access the Health Center submission portal.'}
                  </p>
                </div>
              )}
            </div>

            {/* Action Panel */}
            <div className="p-4 rounded-xl bg-slate-50/70 border border-zu-border flex flex-col justify-between gap-3">
              <div>
                <h4 className="text-xs font-bold text-zu-text mb-1">
                  {isRtl ? 'إجراءات مدير الجودة على التكليف' : 'Quality Manager Actions'}
                </h4>
                <p className="text-[11px] text-zu-text-muted leading-relaxed">
                  {isRtl
                    ? 'يُسمح بمكلّف نشط واحد فقط للمركز الصحي في أي وقت. يتم حفظ جميع الطلبات والمسودات وسجل التكليفات عند السحب أو الاستبدال.'
                    : 'Only one active Health Center Submission Officer is permitted at a time. All submissions, drafts, and assignment history remain preserved.'}
                </p>
              </div>

              <div className="space-y-2">
                {!current?.hasActiveRep ? (
                  <button
                    type="button"
                    onClick={() => openModal('assign')}
                    data-testid="hc-rep-assign-btn"
                    className="w-full flex items-center justify-center gap-1.5 py-2 px-3 rounded-lg bg-sky-700 text-white text-xs font-semibold hover:bg-sky-800 transition-colors shadow-xs"
                  >
                    <UserPlus className="w-3.5 h-3.5" />
                    <span>{isRtl ? 'تكليف ممثل المركز الصحي' : 'Assign Representative'}</span>
                  </button>
                ) : (
                  <>
                    <button
                      type="button"
                      onClick={() => openModal('replace')}
                      data-testid="hc-rep-replace-btn"
                      className="w-full flex items-center justify-center gap-1.5 py-2 px-3 rounded-lg bg-sky-700 text-white text-xs font-semibold hover:bg-sky-800 transition-colors shadow-xs"
                    >
                      <UserCheck className="w-3.5 h-3.5" />
                      <span>{isRtl ? 'استبدال ممثل المركز الصحي' : 'Replace Representative'}</span>
                    </button>

                    <button
                      type="button"
                      onClick={() => openModal('revoke')}
                      data-testid="hc-rep-revoke-btn"
                      className="w-full flex items-center justify-center gap-1.5 py-2 px-3 rounded-lg border border-rose-200 bg-rose-50 text-rose-700 text-xs font-semibold hover:bg-rose-100 transition-colors"
                    >
                      <UserX className="w-3.5 h-3.5" />
                      <span>{isRtl ? 'سحب تكليف الممثل' : 'Revoke Assignment'}</span>
                    </button>
                  </>
                )}
              </div>
            </div>
          </div>
        )}

        {/* Preserved Assignment History Panel */}
        {showHistory && (
          <div
            data-testid="hc-rep-history-panel"
            className="rounded-xl border border-zu-border bg-zu-subtle/50 p-4 space-y-3"
          >
            <div className="flex items-center justify-between">
              <h4 className="text-xs font-bold text-zu-text">
                {isRtl
                  ? 'السجل التاريخي لتكليفات ممثل المركز الصحي'
                  : 'Health Center Representative Assignment History'}
              </h4>
              <span className="text-[11px] text-zu-text-muted">
                {isRtl ? `${history.length} سجل محفوظ` : `${history.length} preserved record(s)`}
              </span>
            </div>

            {history.length === 0 ? (
              <p className="text-xs text-zu-text-muted italic py-3 text-center">
                {isRtl ? 'لا توجد حركات تكليف سابقة مسجلة حتى الآن.' : 'No historical assignment records found yet.'}
              </p>
            ) : (
              <div className="space-y-2.5">
                {history.map((item) => (
                  <div
                    key={item.id}
                    className="p-3.5 rounded-lg bg-white border border-zu-border text-xs space-y-2"
                  >
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="flex flex-wrap items-center gap-2">
                        {renderStatusBadge(item.assignmentStatus)}
                        <span className="font-bold text-zu-text">
                          {isRtl ? item.fullNameAr : item.fullNameEn || item.fullNameAr}
                        </span>
                        {item.employeeNumber && (
                          <span className="font-mono text-[10px] text-zu-text-muted" dir="ltr">
                            #{item.employeeNumber}
                          </span>
                        )}
                      </div>
                      <span className="text-[11px] text-zu-text-muted">
                        {new Date(item.effectiveFromUtc).toLocaleString(isRtl ? 'ar-JO' : 'en-US')}
                        {item.effectiveToUtc
                          ? ` → ${new Date(item.effectiveToUtc).toLocaleString(isRtl ? 'ar-JO' : 'en-US')}`
                          : ''}
                      </span>
                    </div>

                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-[11px] text-zu-text-muted">
                      <div>
                        <span>{isRtl ? 'صدر التكليف بواسطة: ' : 'Assigned by: '}</span>
                        <span className="font-medium text-zu-text">{item.assignedByNameAr}</span>
                      </div>
                      {item.previousRepNameAr && (
                        <div>
                          <span>{isRtl ? 'حلّ محل الممثل: ' : 'Replaced outgoing rep: '}</span>
                          <span className="font-medium text-zu-text">
                            {isRtl ? item.previousRepNameAr : item.previousRepNameEn || item.previousRepNameAr}
                          </span>
                        </div>
                      )}
                      {item.revokedByNameAr && (
                        <div>
                          <span>{isRtl ? 'تم الإنهاء بواسطة: ' : 'Terminated by: '}</span>
                          <span className="font-medium text-zu-text">{item.revokedByNameAr}</span>
                        </div>
                      )}
                    </div>

                    <div className="pt-1.5 border-t border-zu-border/50 space-y-1 text-[11px]">
                      <p>
                        <span className="font-semibold text-zu-text-muted">
                          {isRtl ? 'مبرر التكليف: ' : 'Assignment reason: '}
                        </span>
                        <span className="text-zu-text">{item.reason}</span>
                      </p>
                      {item.terminationReason && (
                        <p>
                          <span className="font-semibold text-rose-700">
                            {isRtl ? 'سبب السحب / الاستبدال: ' : 'Termination reason: '}
                          </span>
                          <span className="text-zu-text">{item.terminationReason}</span>
                        </p>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        )}
      </div>

      {/* Action Modal: Assign / Replace / Revoke */}
      {modalMode && (
        <div
          className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4"
          data-testid="hc-rep-modal"
        >
          <div className="bg-white rounded-xl shadow-xl border border-zu-border w-full max-w-lg overflow-hidden">
            <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
              <div>
                <h4 className="text-sm font-bold text-zu-text">
                  {modalMode === 'assign' &&
                    (isRtl ? 'تكليف ممثل المركز الصحي' : 'Assign Health Center Representative')}
                  {modalMode === 'replace' &&
                    (isRtl ? 'استبدال ممثل المركز الصحي' : 'Replace Health Center Representative')}
                  {modalMode === 'revoke' &&
                    (isRtl ? 'سحب تكليف ممثل المركز الصحي' : 'Revoke Health Center Representative')}
                </h4>
                <p className="text-[11px] text-zu-text-muted">
                  {isRtl
                    ? 'الوحدة الملزمة على الخادم: المركز الصحي (HEALTH_CENTER)'
                    : 'Server-enforced unit scope: HEALTH_CENTER'}
                </p>
              </div>
              <button
                type="button"
                onClick={closeModal}
                disabled={submitting}
                className="text-zu-text-muted hover:text-zu-text p-1 rounded-md"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            {modalMode === 'revoke' ? (
              <div className="p-5 space-y-4 text-xs">
                <div className="p-3 rounded-lg bg-amber-50 border border-amber-200 text-amber-900 flex items-start gap-2">
                  <AlertTriangle className="w-4 h-4 text-amber-700 shrink-0 mt-0.5" />
                  <p className="leading-relaxed">
                    {isRtl
                      ? `سيؤدي سحب التكليف إلى إيقاف صلاحية وصول "${current?.fullNameAr ?? ''}" لملف تسليمات المركز الصحي فوراً (بما في ذلك الجلسات الحالية)، دون حذف حسابه أو المساس بدوره كمسؤول جودة إن وُجد، ومع حفظ كافة الطلبات والمرفقات السابقة.`
                      : `Revoking will immediately terminate "${current?.fullNameEn || current?.fullNameAr || ''}"'s access to Health Center submissions (including stale sessions), without deleting user accounts or Quality Officer roles, while preserving all submissions and history.`}
                  </p>
                </div>

                {!revokeConfirmStep ? (
                  <>
                    <div>
                      <label className="block font-semibold text-zu-text mb-1">
                        {isRtl ? 'مبرر سحب التكليف (إلزامي، 5 أحرف فأكثر):' : 'Revocation reason (required, min 5 characters):'}
                      </label>
                      <textarea
                        rows={3}
                        value={reason}
                        onChange={(e) => setReason(e.target.value)}
                        data-testid="hc-rep-reason-input"
                        placeholder={
                          isRtl
                            ? 'مثال: إنهاء تكليف ممثل المركز الصحي بناءً على كتاب رسمي...'
                            : 'e.g., Official reassignment of Health Center duties...'
                        }
                        className="w-full p-2.5 rounded-lg border border-zu-border text-xs focus:outline-none focus:border-sky-600"
                      />
                    </div>

                    {actionError && (
                      <p className="text-rose-700 font-medium">{actionError}</p>
                    )}

                    <div className="flex items-center justify-end gap-2 pt-2 border-t border-zu-border">
                      <button
                        type="button"
                        onClick={closeModal}
                        className="px-3 py-1.5 rounded-lg border border-zu-border text-zu-text hover:bg-zu-subtle"
                      >
                        {isRtl ? 'إلغاء' : 'Cancel'}
                      </button>
                      <button
                        type="button"
                        onClick={() => {
                          if (!isReasonValid) {
                            setActionError(
                              isRtl
                                ? 'يرجى إدخال مبرر لا يقل عن 5 أحرف.'
                                : 'Please enter a reason of at least 5 characters.'
                            );
                            return;
                          }
                          setActionError(null);
                          setRevokeConfirmStep(true);
                        }}
                        data-testid="hc-rep-revoke-next-btn"
                        className="px-4 py-1.5 rounded-lg bg-rose-600 text-white font-semibold hover:bg-rose-700"
                      >
                        {isRtl ? 'متابعة للتأكيد' : 'Continue to Confirm'}
                      </button>
                    </div>
                  </>
                ) : (
                  <div className="space-y-4">
                    <div className="p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-900">
                      <p className="font-bold mb-1">
                        {isRtl ? 'تأكيد سحب صلاحية ممثل المركز الصحي' : 'Confirm Revocation'}
                      </p>
                      <p>{trimmedReason}</p>
                    </div>

                    {actionError && (
                      <p className="text-rose-700 font-medium">{actionError}</p>
                    )}

                    <div className="flex items-center justify-end gap-2 pt-2 border-t border-zu-border">
                      <button
                        type="button"
                        onClick={() => setRevokeConfirmStep(false)}
                        disabled={submitting}
                        className="px-3 py-1.5 rounded-lg border border-zu-border text-zu-text hover:bg-zu-subtle"
                      >
                        {isRtl ? 'رجوع' : 'Back'}
                      </button>
                      <button
                        type="button"
                        onClick={handleSubmitRevoke}
                        disabled={submitting}
                        data-testid="hc-rep-revoke-confirm-btn"
                        className="px-4 py-1.5 rounded-lg bg-rose-700 text-white font-semibold hover:bg-rose-800 disabled:opacity-50"
                      >
                        {submitting
                          ? isRtl
                            ? 'جارٍ التنفيذ...'
                            : 'Revoking...'
                          : isRtl
                            ? 'تأكيد سحب الصلاحية'
                            : 'Confirm Revoke'}
                      </button>
                    </div>
                  </div>
                )}
              </div>
            ) : (
              <form onSubmit={handleSubmitAssignOrReplace} className="p-5 space-y-4 text-xs">
                {modalMode === 'replace' && current?.hasActiveRep && (
                  <div className="p-3 rounded-lg bg-blue-50 border border-blue-200 text-blue-900 leading-relaxed">
                    {isRtl
                      ? `سيتم سحب دور ممثل المركز الصحي من "${current.fullNameAr}" وتكليف الموظف البديل فوراً ضمن معاملة واحدة مع حفظ جميع التسليمات السابقة.`
                      : `Outgoing representative "${current.fullNameEn || current.fullNameAr}" will be revoked immediately and replaced atomically, preserving all prior submissions and history.`}
                  </div>
                )}

                <div>
                  <label className="block font-semibold text-zu-text mb-1">
                    {isRtl ? 'تصفية قائمة الموظفين الجامعيين:' : 'Filter Eligible Employees:'}
                  </label>
                  <input
                    type="text"
                    value={candidateSearch}
                    onChange={(e) => setCandidateSearch(e.target.value)}
                    placeholder={isRtl ? 'ابحث بالاسم أو الرقم الوظيفي أو البريد...' : 'Search by name, employee #, or email...'}
                    className="w-full p-2 rounded-lg border border-zu-border text-xs mb-2 focus:outline-none focus:border-sky-600"
                  />

                  <label htmlFor="hcRepCandidateSelect" className="block font-semibold text-zu-text mb-1">
                    {isRtl ? 'اختر الموظف المؤهل:' : 'Select Eligible Employee:'}
                  </label>
                  <select
                    id="hcRepCandidateSelect"
                    data-testid="hc-rep-candidate-select"
                    value={selectedUserId}
                    onChange={(e) => setSelectedUserId(e.target.value)}
                    className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs focus:outline-none focus:border-sky-600"
                  >
                    <option value="">
                      {isRtl ? '— اختر موظفاً من القائمة —' : '— Select an employee —'}
                    </option>
                    {selectableCandidates.map((cand) => (
                      <option key={cand.id} value={cand.id}>
                        {isRtl ? cand.fullNameAr : cand.fullNameEn || cand.fullNameAr}
                        {cand.employeeNumber ? ` (#${cand.employeeNumber})` : ''} — {cand.email}
                      </option>
                    ))}
                  </select>
                </div>

                <div>
                  <label htmlFor="hcRepReasonTextarea" className="block font-semibold text-zu-text mb-1">
                    {isRtl
                      ? 'المبرر الرسمي للقرار (إلزامي، 5 أحرف فأكثر):'
                      : 'Official Justification (required, min 5 characters):'}
                  </label>
                  <textarea
                    id="hcRepReasonTextarea"
                    data-testid="hc-rep-reason-input"
                    rows={3}
                    value={reason}
                    onChange={(e) => setReason(e.target.value)}
                    placeholder={
                      isRtl
                        ? 'مثال: تكليف ممثل معتمد للمركز الصحي لمتابعة ملفات التسليم...'
                        : 'e.g., Official appointment of Health Center representative...'
                    }
                    className="w-full p-2.5 rounded-lg border border-zu-border text-xs focus:outline-none focus:border-sky-600"
                  />
                </div>

                {actionError && (
                  <p className="text-rose-700 font-medium" role="alert">
                    {actionError}
                  </p>
                )}

                <div className="flex items-center justify-end gap-2 pt-2 border-t border-zu-border">
                  <button
                    type="button"
                    onClick={closeModal}
                    disabled={submitting}
                    className="px-3 py-1.5 rounded-lg border border-zu-border text-zu-text hover:bg-zu-subtle"
                  >
                    {isRtl ? 'إلغاء' : 'Cancel'}
                  </button>
                  <button
                    type="submit"
                    disabled={submitting}
                    data-testid="hc-rep-submit-btn"
                    className="px-4 py-1.5 rounded-lg bg-sky-700 text-white font-semibold hover:bg-sky-800 disabled:opacity-50"
                  >
                    {submitting
                      ? isRtl
                        ? 'جارٍ الحفظ...'
                        : 'Saving...'
                      : modalMode === 'assign'
                        ? isRtl
                          ? 'اعتماد التكليف'
                          : 'Confirm Assign'
                        : isRtl
                          ? 'تأكيد الاستبدال'
                          : 'Confirm Replace'}
                  </button>
                </div>
              </form>
            )}
          </div>
        </div>
      )}
    </section>
  );
};

