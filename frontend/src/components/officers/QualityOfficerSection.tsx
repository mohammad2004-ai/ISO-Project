import React, { useCallback, useEffect, useState } from 'react';
import {
  AlertCircle,
  AlertTriangle,
  Building2,
  CheckCircle2,
  Clock,
  History,
  RefreshCw,
  ShieldCheck,
  UserCheck,
  UserPlus,
  UserX,
  X
} from 'lucide-react';
import type {
  AppointmentHistory,
  CandidateUser,
  QualityOfficerItem
} from '../../types/api';
import {
  appointQualityOfficer,
  fetchAppointmentHistory,
  fetchCandidateUsers,
  fetchQualityOfficers
} from '../../services/api';
import { RemoveOfficerModal } from '../modals/RemoveOfficerModal';

interface QualityOfficerSectionProps {
  isRtl: boolean;
  onChanged?: () => Promise<void> | void;
}

const formatUtcDate = (iso: string, isRtl: boolean) => {
  if (!iso || iso.startsWith('0001-')) return '—';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return d.toLocaleString(isRtl ? 'ar-JO' : 'en-US', {
    year: 'numeric',
    month: 'short',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit'
  });
};

const EMPTY_GUID = '00000000-0000-0000-0000-000000000000';

export const QualityOfficerSection: React.FC<QualityOfficerSectionProps> = ({ isRtl, onChanged }) => {
  const [officers, setOfficers] = useState<QualityOfficerItem[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [feedbackBanner, setFeedbackBanner] = useState<string | null>(null);

  // Appoint / Replace modal state
  const [targetUnit, setTargetUnit] = useState<QualityOfficerItem | null>(null);
  const [candidates, setCandidates] = useState<CandidateUser[]>([]);
  const [loadingCandidates, setLoadingCandidates] = useState<boolean>(false);
  const [selectedCandidateId, setSelectedCandidateId] = useState<string>('');
  const [appointReason, setAppointReason] = useState<string>('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [submittingAppoint, setSubmittingAppoint] = useState<boolean>(false);

  // Remove modal state
  const [unitToRemove, setUnitToRemove] = useState<QualityOfficerItem | null>(null);

  // History modal state
  const [historyUnit, setHistoryUnit] = useState<QualityOfficerItem | null>(null);
  const [historyItems, setHistoryItems] = useState<AppointmentHistory[]>([]);
  const [loadingHistory, setLoadingHistory] = useState<boolean>(false);
  const [historyError, setHistoryError] = useState<string | null>(null);

  const loadOfficers = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const data = await fetchQualityOfficers();
      setOfficers(data);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : '';
      setLoadError(
        msg ||
          (isRtl
            ? 'تعذر تحميل بيانات مسؤولي الجودة وتكليفات الوحدات.'
            : 'Failed to load Quality Officer appointments.')
      );
    } finally {
      setLoading(false);
    }
  }, [isRtl]);

  useEffect(() => {
    void loadOfficers();
  }, [loadOfficers]);

  const openAppointOrReplaceModal = async (unit: QualityOfficerItem) => {
    setTargetUnit(unit);
    setCandidates([]);
    setSelectedCandidateId('');
    setAppointReason('');
    setActionError(null);
    setLoadingCandidates(true);
    try {
      const candList = await fetchCandidateUsers(unit.organizationalUnitId);
      setCandidates(candList);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : '';
      setActionError(
        msg ||
          (isRtl ? 'تعذر تحميل قائمة المرشحين المؤهلين.' : 'Failed to load eligible Quality Officer candidates.')
      );
    } finally {
      setLoadingCandidates(false);
    }
  };

  const closeAppointModal = () => {
    if (submittingAppoint) return;
    setTargetUnit(null);
    setActionError(null);
    setAppointReason('');
    setSelectedCandidateId('');
  };

  const trimmedAppointReason = appointReason.trim();
  const isAppointFormValid = !!selectedCandidateId && trimmedAppointReason.length >= 5;

  const handleAppointSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!targetUnit) return;
    if (!selectedCandidateId) {
      setActionError(
        isRtl ? 'يرجى اختيار مرشح مؤهل من القائمة.' : 'Please select an eligible Quality Officer candidate.'
      );
      return;
    }
    if (trimmedAppointReason.length < 5) {
      setActionError(
        isRtl
          ? 'سبب التكليف/الاستبدال إلزامي ويجب ألا يقل عن 5 أحرف.'
          : 'Appointment justification is required and must be at least 5 characters.'
      );
      return;
    }

    const isReplace = targetUnit.appointmentStatus === 'Active';
    setSubmittingAppoint(true);
    setActionError(null);
    try {
      await appointQualityOfficer({
        organizationalUnitId: targetUnit.organizationalUnitId,
        newOfficerUserId: selectedCandidateId,
        reason: trimmedAppointReason
      });
      setTargetUnit(null);
      setFeedbackBanner(
        isReplace
          ? isRtl
            ? `تم استبدال مسؤول الجودة لوحدة "${targetUnit.organizationalUnitNameAr}" بنجاح وحفظ السجل التاريخي.`
            : `Replaced Quality Officer for "${targetUnit.organizationalUnitNameEn}" and preserved history.`
          : isRtl
            ? `تم تكليف مسؤول الجودة لوحدة "${targetUnit.organizationalUnitNameAr}" بنجاح.`
            : `Appointed Quality Officer for "${targetUnit.organizationalUnitNameEn}".`
      );
      await loadOfficers();
      if (onChanged) await onChanged();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : '';
      setActionError(
        msg || (isRtl ? 'فشل تنفيذ قرار تكليف مسؤول الجودة.' : 'Failed to submit Quality Officer appointment.')
      );
    } finally {
      setSubmittingAppoint(false);
    }
  };

  const openHistoryModal = async (unit: QualityOfficerItem) => {
    setHistoryUnit(unit);
    setHistoryItems([]);
    setHistoryError(null);
    setLoadingHistory(true);
    try {
      const rows = await fetchAppointmentHistory(unit.organizationalUnitId);
      setHistoryItems(rows);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : '';
      setHistoryError(
        msg ||
          (isRtl ? 'تعذر تحميل سجل التكليفات التاريخي للوحدة.' : 'Failed to load Quality Officer appointment history.')
      );
    } finally {
      setLoadingHistory(false);
    }
  };

  const renderHistoryBadge = (status: string) => {
    if (status === 'Active') {
      return (
        <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-emerald-100 text-emerald-800 border border-emerald-200">
          {isRtl ? 'نشط (Active)' : 'Active'}
        </span>
      );
    }
    if (status === 'Superceded') {
      return (
        <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-amber-100 text-amber-800 border border-amber-200">
          {isRtl ? 'مستبدل (Replaced)' : 'Replaced (Superceded)'}
        </span>
      );
    }
    if (status === 'Terminated') {
      return (
        <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-rose-100 text-rose-800 border border-rose-200">
          {isRtl ? 'منهى / مسحوب (Revoked)' : 'Revoked (Terminated)'}
        </span>
      );
    }
    return (
      <span className="px-2.5 py-0.5 rounded-full text-[11px] font-semibold bg-slate-100 text-slate-700 border border-slate-200">
        {status}
      </span>
    );
  };

  return (
    <section
      data-testid="qo-management-section"
      className="bg-white rounded-xl border border-zu-border shadow-xs overflow-hidden"
    >
      {/* Header */}
      <div className="p-5 bg-gradient-to-l from-indigo-50/70 via-white to-white border-b border-zu-border flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-start gap-3">
          <div className="w-10 h-10 rounded-xl bg-zu-primary text-white flex items-center justify-center shrink-0">
            <ShieldCheck className="w-5 h-5" />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-base font-bold text-zu-text">
                {isRtl ? 'مسؤولو الجودة والتكليف' : 'Quality Officers Governance & Appointments'}
              </h2>
              <span className="text-[11px] font-semibold px-2 py-0.5 rounded-full bg-indigo-100 text-indigo-800 border border-indigo-200">
                {isRtl ? 'صلاحية حصرية لمدير الجودة V1' : 'Exclusive Quality Manager Governance'}
              </span>
            </div>
            <p className="text-xs text-zu-text-muted mt-1">
              {isRtl
                ? 'تكليف مسؤولي الجودة في الوحدات التنظيمية، استبدالهم، إنهاء تكليفهم بمبرر رسمي، ومراجعة السجل التاريخي دون المساس بدور مدير الجودة كمشغل وحيد في V1.'
                : 'Appoint, replace, and revoke unit Quality Officers with mandatory justification and full appointment history while preserving Quality Manager exclusive operational V1 control.'}
            </p>
          </div>
        </div>

        <button
          type="button"
          data-testid="qo-refresh-btn"
          onClick={() => loadOfficers()}
          disabled={loading}
          className="px-3.5 py-2 rounded-lg border border-zu-border bg-white text-xs font-semibold text-zu-text hover:bg-zu-subtle transition-colors flex items-center gap-1.5 disabled:opacity-50"
        >
          <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
          <span>{isRtl ? 'تحديث القائمة' : 'Refresh'}</span>
        </button>
      </div>

      <div className="p-5 space-y-4">
        {/* Feedback & Errors */}
        {feedbackBanner && (
          <div
            data-testid="qo-feedback-banner"
            className="p-3.5 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-900 text-xs flex items-center justify-between gap-3"
          >
            <div className="flex items-center gap-2 font-semibold">
              <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0" />
              <span>{feedbackBanner}</span>
            </div>
            <button
              type="button"
              onClick={() => setFeedbackBanner(null)}
              className="text-emerald-700 hover:text-emerald-900 p-1"
              aria-label={isRtl ? 'إغلاق التنبيه' : 'Dismiss'}
            >
              <X className="w-3.5 h-3.5" />
            </button>
          </div>
        )}

        {loadError && (
          <div
            data-testid="qo-error-banner"
            className="p-3.5 rounded-xl bg-rose-50 border border-rose-200 text-rose-900 text-xs flex items-center gap-2"
          >
            <AlertCircle className="w-4 h-4 text-rose-600 shrink-0" />
            <span className="font-semibold">{loadError}</span>
          </div>
        )}

        {/* Overview Grid */}
        {loading && officers.length === 0 ? (
          <div className="py-12 text-center text-xs text-zu-text-muted">
            <RefreshCw className="w-6 h-6 animate-spin mx-auto mb-2 text-zu-primary" />
            {isRtl ? 'جارٍ تحميل تكليفات مسؤولي الجودة...' : 'Loading Quality Officer appointments...'}
          </div>
        ) : officers.length === 0 ? (
          <div className="py-10 text-center text-xs text-zu-text-muted border border-dashed border-zu-border rounded-xl">
            {isRtl ? 'لا توجد وحدات تنظيمية نشطة متاحة.' : 'No active organizational units found.'}
          </div>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            {officers.map((item) => {
              const isActive = item.appointmentStatus === 'Active' && item.officerUserId !== EMPTY_GUID;
              return (
                <div
                  key={item.organizationalUnitId}
                  data-testid={`qo-unit-card-${item.organizationalUnitCode}`}
                  className={`p-4 rounded-xl border transition-colors flex flex-col justify-between gap-4 ${
                    isActive
                      ? 'bg-white border-zu-border shadow-2xs'
                      : 'bg-slate-50/70 border-slate-200'
                  }`}
                >
                  <div className="space-y-3">
                    <div className="flex items-start justify-between gap-2">
                      <div className="flex items-center gap-2.5">
                        <div className="w-8 h-8 rounded-lg bg-zu-subtle border border-zu-border flex items-center justify-center shrink-0">
                          <Building2 className="w-4 h-4 text-zu-primary" />
                        </div>
                        <div>
                          <h3 className="text-sm font-bold text-zu-text">
                            {isRtl ? item.organizationalUnitNameAr : item.organizationalUnitNameEn || item.organizationalUnitNameAr}
                          </h3>
                          <div className="flex items-center gap-1.5 text-[11px] text-zu-text-muted">
                            <span className="font-mono font-semibold text-zu-primary" dir="ltr">
                              {item.organizationalUnitCode}
                            </span>
                            <span>•</span>
                            <span>{item.unitType}</span>
                          </div>
                        </div>
                      </div>

                      <span
                        data-testid={`qo-status-badge-${item.organizationalUnitCode}`}
                        className={`px-2.5 py-0.5 rounded-full text-[11px] font-bold border ${
                          isActive
                            ? 'bg-emerald-100 text-emerald-800 border-emerald-200'
                            : 'bg-slate-100 text-slate-700 border-slate-300'
                        }`}
                      >
                        {isActive
                          ? isRtl
                            ? 'معين ونشط (Active)'
                            : 'Active'
                          : isRtl
                            ? 'غير مكلّف (Unassigned)'
                            : 'Unassigned'}
                      </span>
                    </div>

                    <div
                      data-testid={`qo-current-officer-${item.organizationalUnitCode}`}
                      className="p-3 rounded-lg bg-zu-subtle/50 border border-zu-border/60 text-xs space-y-1.5"
                    >
                      {isActive ? (
                        <>
                          <div className="flex flex-wrap items-center justify-between gap-2">
                            <div className="flex items-center gap-1.5 font-bold text-zu-text">
                              <UserCheck className="w-3.5 h-3.5 text-emerald-700" />
                              <span>{isRtl ? item.officerFullNameAr : item.officerFullNameEn || item.officerFullNameAr}</span>
                            </div>
                            {item.officerEmployeeNumber && (
                              <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-white border border-zu-border text-zu-text-muted" dir="ltr">
                                #{item.officerEmployeeNumber}
                              </span>
                            )}
                          </div>
                          {item.officerEmail && (
                            <div className="text-[11px] text-zu-text-muted font-mono" dir="ltr">
                              {item.officerEmail}
                            </div>
                          )}
                          <div className="flex items-center gap-1 text-[11px] text-zu-text-muted">
                            <Clock className="w-3 h-3 shrink-0" />
                            <span>
                              {isRtl ? 'تاريخ السريان:' : 'Effective:'} {formatUtcDate(item.effectiveFromUtc, isRtl)}
                            </span>
                          </div>
                          {item.reason && (
                            <p className="text-[11px] text-zu-text/80 leading-relaxed pt-1 border-t border-zu-border/40">
                              <span className="font-semibold">{isRtl ? 'مبرر التكليف: ' : 'Reason: '}</span>
                              {item.reason}
                            </p>
                          )}
                        </>
                      ) : (
                        <div className="text-zu-text-muted flex items-center gap-1.5 py-1">
                          <AlertCircle className="w-3.5 h-3.5 text-slate-400 shrink-0" />
                          <span>{isRtl ? 'غير مكلّف حالياً — لا يوجد مسؤول جودة نشط لهذه الوحدة.' : 'Unassigned — No active Quality Officer appointed for this unit.'}</span>
                        </div>
                      )}
                    </div>
                  </div>

                  {/* Actions */}
                  <div className="flex flex-wrap items-center justify-between gap-2 pt-2 border-t border-zu-border/60">
                    <div className="flex flex-wrap items-center gap-2">
                      {!isActive ? (
                        <button
                          type="button"
                          data-testid={`qo-appoint-btn-${item.organizationalUnitCode}`}
                          onClick={() => openAppointOrReplaceModal(item)}
                          className="px-3 py-1.5 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors flex items-center gap-1.5 shadow-2xs"
                        >
                          <UserPlus className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'تكليف مسؤول جودة' : 'Appoint Quality Officer'}</span>
                        </button>
                      ) : (
                        <>
                          <button
                            type="button"
                            data-testid={`qo-replace-btn-${item.organizationalUnitCode}`}
                            onClick={() => openAppointOrReplaceModal(item)}
                            className="px-3 py-1.5 rounded-lg border border-blue-300 bg-blue-50 text-blue-800 text-xs font-semibold hover:bg-blue-100 transition-colors flex items-center gap-1.5"
                          >
                            <RefreshCw className="w-3.5 h-3.5" />
                            <span>{isRtl ? 'استبدال وتسليم المهام' : 'Replace Officer'}</span>
                          </button>

                          <button
                            type="button"
                            data-testid={`qo-remove-btn-${item.organizationalUnitCode}`}
                            onClick={() => setUnitToRemove(item)}
                            className="px-3 py-1.5 rounded-lg border border-rose-300 bg-rose-50 text-rose-700 text-xs font-semibold hover:bg-rose-100 transition-colors flex items-center gap-1.5"
                          >
                            <UserX className="w-3.5 h-3.5" />
                            <span>{isRtl ? 'إزالة مسؤول الجودة' : 'Remove Officer'}</span>
                          </button>
                        </>
                      )}
                    </div>

                    <button
                      type="button"
                      data-testid={`qo-history-btn-${item.organizationalUnitCode}`}
                      onClick={() => openHistoryModal(item)}
                      className="px-3 py-1.5 rounded-lg border border-zu-border bg-white text-zu-text text-xs font-semibold hover:bg-zu-subtle transition-colors flex items-center gap-1.5"
                    >
                      <History className="w-3.5 h-3.5 text-zu-text-muted" />
                      <span>{isRtl ? 'سجل التكليفات' : 'History'}</span>
                    </button>
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </div>

      {/* Appoint / Replace Modal */}
      {targetUnit && (
        <div
          data-testid="qo-appoint-modal"
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4"
          dir={isRtl ? 'rtl' : 'ltr'}
        >
          <div
            className="bg-white rounded-2xl border border-zu-border shadow-2xl w-full max-w-lg overflow-hidden flex flex-col max-h-[90vh]"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between p-5 border-b border-zu-border bg-zu-subtle/50">
              <div className="flex items-center gap-2.5">
                <div className="w-9 h-9 rounded-xl bg-zu-primary text-white flex items-center justify-center shrink-0">
                  {targetUnit.appointmentStatus === 'Active' ? <RefreshCw className="w-4 h-4" /> : <UserPlus className="w-4 h-4" />}
                </div>
                <div>
                  <h3 className="text-sm font-bold text-zu-text">
                    {isRtl ? 'معالج تكليف مسؤول الجودة ونقل المهام' : 'Quality Officer Appointment & Replacement'}
                  </h3>
                  <p className="text-xs text-zu-text-muted">
                    {isRtl ? targetUnit.organizationalUnitNameAr : targetUnit.organizationalUnitNameEn} ({targetUnit.organizationalUnitCode})
                  </p>
                </div>
              </div>

              <button
                type="button"
                onClick={closeAppointModal}
                disabled={submittingAppoint}
                className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-slate-100"
                aria-label={isRtl ? 'إغلاق' : 'Close'}
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <form onSubmit={handleAppointSubmit} className="p-6 overflow-y-auto space-y-4 text-xs flex-1">
              {targetUnit.appointmentStatus === 'Active' && (
                <div
                  data-testid="qo-outgoing-officer-box"
                  className="p-3.5 rounded-xl border border-amber-200 bg-amber-50/80 text-amber-950 space-y-1"
                >
                  <div className="font-bold text-amber-900">
                    {isRtl ? 'المسؤول الحالي المستبدل:' : 'Outgoing Active Quality Officer:'}
                  </div>
                  <div className="font-semibold">
                    {targetUnit.officerFullNameAr}
                    {targetUnit.officerEmployeeNumber ? ` (#${targetUnit.officerEmployeeNumber})` : ''}
                  </div>
                  <p className="text-[11px] text-amber-900/90">
                    {isRtl
                      ? 'سيُغلق التكليف النشط السابق تلقائياً بحالة «مستبدل (Superceded)» مع حفظ كامل سجله التاريخي ضمن عملية ذرية واحدة.'
                      : 'The incumbent appointment will automatically transition to Superceded with preserved history in a single atomic operation.'}
                  </p>
                </div>
              )}

              {actionError && (
                <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-900 flex items-start gap-2">
                  <AlertTriangle className="w-4 h-4 text-rose-600 shrink-0 mt-0.5" />
                  <span className="font-semibold">{actionError}</span>
                </div>
              )}

              <div className="space-y-1.5">
                <label htmlFor="qo-candidate-select" className="block font-bold text-zu-text">
                  {isRtl ? 'اختر المرشح المؤهل:' : 'Select Eligible Candidate:'}
                  <span className="text-rose-600 ms-1">*</span>
                </label>
                {loadingCandidates ? (
                  <div className="p-3 rounded-lg border border-zu-border bg-zu-subtle/40 text-zu-text-muted flex items-center gap-2">
                    <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                    <span>{isRtl ? 'جارٍ جلب قائمة المرشحين المؤهلين...' : 'Loading eligible candidates...'}</span>
                  </div>
                ) : (
                  <select
                    id="qo-candidate-select"
                    data-testid="qo-candidate-select"
                    value={selectedCandidateId}
                    onChange={(e) => setSelectedCandidateId(e.target.value)}
                    disabled={submittingAppoint}
                    className="w-full p-2.5 rounded-xl border border-zu-border bg-white text-xs font-semibold text-zu-text focus:outline-zu-primary"
                  >
                    <option value="">
                      {isRtl ? '— اختر موظفاً مؤهلاً —' : '— Select an eligible employee —'}
                    </option>
                    {candidates.map((cand) => (
                      <option key={cand.id} value={cand.id}>
                        {isRtl ? cand.fullNameAr : cand.fullNameEn || cand.fullNameAr}
                        {cand.employeeNumber ? ` (#${cand.employeeNumber})` : ''} — {cand.username}
                      </option>
                    ))}
                  </select>
                )}
              </div>

              <div className="space-y-1.5">
                <div className="flex items-center justify-between">
                  <label htmlFor="qo-reason-input" className="font-bold text-zu-text">
                    {isRtl ? 'المبرر الرسمي لقرار التكليف / الاستبدال:' : 'Official Appointment Justification:'}
                    <span className="text-rose-600 ms-1">*</span>
                  </label>
                  <span className={`text-[11px] font-mono ${trimmedAppointReason.length >= 5 ? 'text-emerald-700 font-semibold' : 'text-zu-text-muted'}`}>
                    {trimmedAppointReason.length} / 5 {isRtl ? 'أحرف كحد أدنى' : 'chars min'}
                  </span>
                </div>
                <textarea
                  id="qo-reason-input"
                  data-testid="qo-reason-input"
                  rows={3}
                  value={appointReason}
                  onChange={(e) => setAppointReason(e.target.value)}
                  disabled={submittingAppoint}
                  placeholder={
                    isRtl
                      ? 'أدخل القرار الإداري أو مبرر التكليف الرسمي (5 أحرف على الأقل)...'
                      : 'Enter official administrative justification (minimum 5 characters)...'
                  }
                  className="w-full p-3 rounded-xl border border-zu-border bg-white text-xs text-zu-text focus:outline-zu-primary"
                />
              </div>

              <div className="pt-3 border-t border-zu-border flex items-center justify-end gap-2">
                <button
                  type="button"
                  onClick={closeAppointModal}
                  disabled={submittingAppoint}
                  className="px-4 py-2 rounded-xl border border-zu-border bg-white text-xs font-semibold text-zu-text hover:bg-zu-subtle"
                >
                  {isRtl ? 'إلغاء' : 'Cancel'}
                </button>
                <button
                  type="submit"
                  data-testid="qo-submit-appoint-btn"
                  disabled={!isAppointFormValid || submittingAppoint || loadingCandidates}
                  className="px-5 py-2 rounded-xl bg-zu-primary text-white text-xs font-bold hover:bg-zu-primary-dark disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-1.5"
                >
                  {submittingAppoint ? (
                    <>
                      <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                      <span>{isRtl ? 'جارٍ الاعتماد...' : 'Submitting...'}</span>
                    </>
                  ) : (
                    <span>
                      {targetUnit.appointmentStatus === 'Active'
                        ? isRtl
                          ? 'اعتماد قرار الاستبدال'
                          : 'Confirm Replacement'
                        : isRtl
                          ? 'اعتماد قرار التكليف'
                          : 'Confirm Appointment'}
                    </span>
                  )}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Removal Modal (Reuse existing 2-step RemoveOfficerModal) */}
      {unitToRemove && (
        <RemoveOfficerModal
          key={unitToRemove.organizationalUnitId}
          isOpen={true}
          unit={unitToRemove}
          onClose={() => setUnitToRemove(null)}
          onSuccess={async () => {
            setFeedbackBanner(
              isRtl
                ? `تم إنهاء تكليف مسؤول الجودة لوحدة "${unitToRemove.organizationalUnitNameAr}" وحفظ السجل التاريخي.`
                : `Terminated Quality Officer appointment for "${unitToRemove.organizationalUnitNameEn}" and preserved history.`
            );
            await loadOfficers();
            if (onChanged) await onChanged();
          }}
          isRtl={isRtl}
        />
      )}

      {/* Historical Lineage Modal */}
      {historyUnit && (
        <div
          data-testid="qo-history-modal"
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4"
          dir={isRtl ? 'rtl' : 'ltr'}
        >
          <div
            className="bg-white rounded-2xl border border-zu-border shadow-2xl w-full max-w-2xl overflow-hidden flex flex-col max-h-[88vh]"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between p-5 border-b border-zu-border bg-zu-subtle/50">
              <div className="flex items-center gap-2.5">
                <div className="w-9 h-9 rounded-xl bg-indigo-100 text-indigo-700 flex items-center justify-center shrink-0">
                  <History className="w-4 h-4" />
                </div>
                <div>
                  <h3 className="text-sm font-bold text-zu-text">
                    {isRtl ? 'السجل التاريخي لتكليفات مسؤولي الجودة' : 'Quality Officer Appointment History'}
                  </h3>
                  <p className="text-xs text-zu-text-muted">
                    {isRtl ? historyUnit.organizationalUnitNameAr : historyUnit.organizationalUnitNameEn} ({historyUnit.organizationalUnitCode})
                  </p>
                </div>
              </div>

              <button
                type="button"
                data-testid="qo-close-history-btn"
                onClick={() => setHistoryUnit(null)}
                className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-slate-100"
                aria-label={isRtl ? 'إغلاق' : 'Close'}
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-5 overflow-y-auto flex-1 space-y-3 text-xs">
              {loadingHistory ? (
                <div className="py-10 text-center text-zu-text-muted">
                  <RefreshCw className="w-5 h-5 animate-spin mx-auto mb-2" />
                  {isRtl ? 'جارٍ تحميل السجل التاريخي...' : 'Loading appointment history...'}
                </div>
              ) : historyError ? (
                <div className="p-3.5 rounded-xl bg-rose-50 border border-rose-200 text-rose-900 font-semibold">
                  {historyError}
                </div>
              ) : historyItems.length === 0 ? (
                <div className="py-10 text-center text-zu-text-muted border border-dashed border-zu-border rounded-xl">
                  {isRtl ? 'لا توجد تكليفات سابقة أو حالية مسجلة لهذه الوحدة.' : 'No appointment history recorded for this unit yet.'}
                </div>
              ) : (
                historyItems.map((h) => (
                  <div
                    key={h.id}
                    data-testid={`qo-history-item-${h.appointmentStatus}`}
                    className="p-4 rounded-xl border border-zu-border bg-white space-y-2 shadow-2xs"
                  >
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-bold text-zu-text">{h.newOfficerNameAr}</span>
                        {h.newOfficerEmployeeNumber && (
                          <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-zu-subtle border border-zu-border text-zu-text-muted" dir="ltr">
                            #{h.newOfficerEmployeeNumber}
                          </span>
                        )}
                      </div>
                      {renderHistoryBadge(h.appointmentStatus)}
                    </div>

                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-1.5 text-[11px] text-zu-text-muted">
                      <div>
                        <span className="font-semibold">{isRtl ? 'تاريخ التكليف:' : 'Effective From:'} </span>
                        {formatUtcDate(h.effectiveFromUtc, isRtl)}
                      </div>
                      <div>
                        <span className="font-semibold">{isRtl ? 'تاريخ الانتهاء:' : 'Effective To:'} </span>
                        {h.effectiveToUtc ? formatUtcDate(h.effectiveToUtc, isRtl) : isRtl ? 'مستمر حتى الآن' : 'Ongoing'}
                      </div>
                      <div>
                        <span className="font-semibold">{isRtl ? 'بواسطة:' : 'Appointed By:'} </span>
                        {h.appointedByNameAr}
                      </div>
                      {h.previousOfficerNameAr && (
                        <div>
                          <span className="font-semibold">{isRtl ? 'خلفاً لـ:' : 'Succeeded:'} </span>
                          {h.previousOfficerNameAr}
                          {h.previousOfficerEmployeeNumber ? ` (#${h.previousOfficerEmployeeNumber})` : ''}
                        </div>
                      )}
                    </div>

                    {h.reason && (
                      <div className="p-2.5 rounded-lg bg-zu-subtle/60 border border-zu-border/60 text-[11px] text-zu-text">
                        <span className="font-bold">{isRtl ? 'سبب التكليف:' : 'Appointment Reason:'} </span>
                        {h.reason}
                      </div>
                    )}

                    {h.terminationReason && (
                      <div className="p-2.5 rounded-lg bg-rose-50/80 border border-rose-200 text-[11px] text-rose-900">
                        <span className="font-bold">{isRtl ? 'سبب إنهاء التكليف:' : 'Termination Reason:'} </span>
                        {h.terminationReason}
                      </div>
                    )}
                  </div>
                ))
              )}
            </div>

            <div className="p-4 border-t border-zu-border bg-zu-subtle/40 flex justify-end">
              <button
                type="button"
                onClick={() => setHistoryUnit(null)}
                className="px-4 py-2 rounded-xl border border-zu-border bg-white text-xs font-semibold text-zu-text hover:bg-zu-subtle"
              >
                {isRtl ? 'إغلاق' : 'Close'}
              </button>
            </div>
          </div>
        </div>
      )}
    </section>
  );
};
