import React, { useCallback, useEffect, useState } from 'react';
import {
  AlertCircle,
  BookOpen,
  Building2,
  CheckCircle2,
  Clock,
  FileCheck2,
  FolderOpen,
  Inbox,
  Lock,
  RefreshCw,
  RotateCcw
} from 'lucide-react';
import type {
  DashboardSubmissionSummary,
  OrganizationalUnit,
  SubmissionRequestSummaryDto,
  UserProfile
} from '../../types/api';
import { fetchSubmissionSummary, listSubmissions } from '../../services/api';
import { mapSafeApiError } from '../../utils/safeApiError';
import { SubmissionPackageModal } from './SubmissionPackageModal';
import { SubmissionStatusBadge } from './SubmissionStatusBadge';

export interface UnitSubmissionsWorkspaceProps {
  unit: OrganizationalUnit;
  currentUser: UserProfile;
  isRtl: boolean;
  onNavigateToGuide?: () => void;
  compatibilityTestId?: string;
  portalTitleOverrideAr?: string;
  portalTitleOverrideEn?: string;
}

type LoadStatus = 'idle' | 'loading' | 'success' | 'forbidden' | 'error';

export const UnitSubmissionsWorkspace: React.FC<UnitSubmissionsWorkspaceProps> = ({
  unit,
  currentUser,
  isRtl,
  onNavigateToGuide,
  compatibilityTestId,
  portalTitleOverrideAr,
  portalTitleOverrideEn
}) => {
  const [requests, setRequests] = useState<SubmissionRequestSummaryDto[]>([]);
  const [summary, setSummary] = useState<DashboardSubmissionSummary | null>(null);
  const [loadStatus, setLoadStatus] = useState<LoadStatus>('loading');
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [filterMode, setFilterMode] = useState<'all' | 'action' | 'review' | 'accepted'>('all');
  const [activeRequestId, setActiveRequestId] = useState<string | null>(null);

  const unitDisplayName = isRtl
    ? unit.nameAr || unit.code
    : unit.nameEn || unit.nameAr || unit.code;

  const loadRequests = useCallback(async (silent = false) => {
    if (!unit?.id || !unit?.code) {
      setLoadStatus('error');
      setErrorMessage(
        isRtl
          ? 'تعذر تحديد هوية الجهة التنظيمية للوصول إلى التسليمات.'
          : 'Unable to resolve authoritative entity identity for submissions.'
      );
      return;
    }

    if (!silent) {
      setLoadStatus('loading');
      setErrorMessage(null);
      setRequests([]);
      setSummary(null);
    }

    try {
      const [data, summaryData] = await Promise.all([
        listSubmissions({ unitId: unit.id }),
        fetchSubmissionSummary(unit.id)
      ]);
      setRequests(
        data.filter(
          (r) =>
            r.organizationalUnitId === unit.id ||
            r.unitCode?.toUpperCase() === unit.code.toUpperCase()
        )
      );
      setSummary(summaryData ?? null);
      setLoadStatus('success');
    } catch (err: unknown) {
      if (silent) return;
      const mapped = mapSafeApiError(err, isRtl);
      if (mapped.category === 'forbidden' || mapped.category === 'auth') {
        setLoadStatus('forbidden');
        setErrorMessage(mapped.message);
      } else {
        setLoadStatus('error');
        setErrorMessage(mapped.message);
      }
    }
  }, [unit.id, unit.code, isRtl]);

  useEffect(() => {
    loadRequests(false);
    const intervalId = window.setInterval(() => {
      void loadRequests(true);
    }, 5000);
    const handleFocus = () => {
      void loadRequests(true);
    };
    window.addEventListener('focus', handleFocus);
    return () => {
      window.clearInterval(intervalId);
      window.removeEventListener('focus', handleFocus);
    };
  }, [loadRequests]);

  const isLoaded = loadStatus === 'success';
  const totalCount = isLoaded ? summary?.totalRequests ?? requests.length : null;
  const actionCount = isLoaded
    ? summary
      ? summary.pendingUnitAction + summary.returnedForCorrection
      : requests.filter((r) =>
          ['Requested', 'DraftInProgress', 'ReturnedForCorrection'].includes(r.status)
        ).length
    : null;
  const reviewCount = isLoaded
    ? summary
      ? summary.incomingSubmittedForReview + summary.underReview
      : requests.filter((r) =>
          ['Submitted', 'UnderReview', 'Resubmitted'].includes(r.status)
        ).length
    : null;
  const acceptedCount = isLoaded
    ? summary?.acceptedForAuditReview ??
      requests.filter((r) => r.status === 'AcceptedForAuditReview').length
    : null;

  const filteredRequests = requests.filter((r) => {
    if (filterMode === 'action') {
      return ['Requested', 'DraftInProgress', 'ReturnedForCorrection'].includes(r.status);
    }
    if (filterMode === 'review') {
      return ['Submitted', 'UnderReview', 'Resubmitted'].includes(r.status);
    }
    if (filterMode === 'accepted') {
      return r.status === 'AcceptedForAuditReview';
    }
    return true;
  });

  const isHealthCenter = unit.code.toUpperCase() === 'HEALTH_CENTER';
  const portalTitle = isRtl
    ? portalTitleOverrideAr || `${unitDisplayName} — بوابة التسليمات`
    : portalTitleOverrideEn || `${unitDisplayName} Submission Workspace`;

  return (
    <div
      className="space-y-6"
      data-testid={compatibilityTestId || `unit-submissions-workspace-${unit.code}`}
    >
      <div
        className={`rounded-xl border p-5 flex flex-wrap items-center justify-between gap-4 ${
          isHealthCenter
            ? 'border-sky-200 bg-gradient-to-l from-sky-50 via-white to-white'
            : 'border-indigo-200 bg-gradient-to-l from-indigo-50/70 via-white to-white'
        }`}
      >
        <div className="flex items-start gap-3">
          <div
            className={`w-10 h-10 rounded-xl text-white flex items-center justify-center shrink-0 ${
              isHealthCenter ? 'bg-sky-700' : 'bg-indigo-700'
            }`}
          >
            <Building2 className="w-5 h-5" />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-base font-bold text-zu-text">{portalTitle}</h2>
              <span
                data-testid="unit-submissions-code-badge"
                className={`px-2 py-0.5 rounded-md text-[11px] font-bold font-mono ${
                  isHealthCenter ? 'bg-sky-100 text-sky-900' : 'bg-indigo-100 text-indigo-900'
                }`}
              >
                {unit.code}
              </span>
            </div>
            <p className="text-xs text-zu-text-muted mt-1">
              {isRtl
                ? `مرحباً ${currentUser.fullNameAr} — هذه المساحة مخصصة حصراً لطلبات التسليم والتقارير والمرفقات الداعمة الخاصة بـ ${unitDisplayName} (${unit.code}).`
                : `Welcome ${currentUser.fullNameEn} — Scoped strictly to ${unitDisplayName} (${unit.code}) submission requests, drafts, and supporting attachments.`}
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {onNavigateToGuide && (
            <button
              type="button"
              onClick={onNavigateToGuide}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-xs font-semibold text-zu-text"
            >
              <BookOpen className="w-3.5 h-3.5" />
              {isRtl ? 'دليل المتطلبات والأدلة' : 'Requirements Guide'}
            </button>
          )}
          <button
            type="button"
            data-testid="unit-submissions-refresh-btn"
            onClick={() => void loadRequests(false)}
            disabled={loadStatus === 'loading'}
            className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-xs font-semibold text-zu-text disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loadStatus === 'loading' ? 'animate-spin' : ''}`} />
            {isRtl ? 'تحديث القائمة' : 'Refresh'}
          </button>
        </div>
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 text-xs">
        <button
          type="button"
          onClick={() => setFilterMode('all')}
          className={`p-4 rounded-xl border text-start transition-colors ${
            filterMode === 'all' ? 'border-sky-600 bg-sky-50/70' : 'border-zu-border bg-white hover:bg-slate-50'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'إجمالي الطلبات المسندة' : 'Total Assigned Requests'}</span>
            <Inbox className="w-4 h-4 text-sky-700" />
          </div>
          <div className="text-2xl font-bold text-zu-text" data-testid="hc-summary-total">
            {totalCount === null ? '—' : totalCount}
          </div>
        </button>

        <button
          type="button"
          onClick={() => setFilterMode('action')}
          className={`p-4 rounded-xl border text-start transition-colors ${
            filterMode === 'action' ? 'border-rose-600 bg-rose-50/70' : 'border-zu-border bg-white hover:bg-slate-50'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'تتطلب إجراء / إعادة تصحيح' : 'Action / Correction Required'}</span>
            <RotateCcw className="w-4 h-4 text-rose-700" />
          </div>
          <div className="text-2xl font-bold text-rose-700" data-testid="hc-summary-action">
            {actionCount === null ? '—' : actionCount}
          </div>
        </button>

        <button
          type="button"
          onClick={() => setFilterMode('review')}
          className={`p-4 rounded-xl border text-start transition-colors ${
            filterMode === 'review' ? 'border-amber-600 bg-amber-50/70' : 'border-zu-border bg-white hover:bg-slate-50'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'بانتظار مراجعة الجودة' : 'Pending QM Review'}</span>
            <Clock className="w-4 h-4 text-amber-700" />
          </div>
          <div className="text-2xl font-bold text-amber-700" data-testid="hc-summary-review">
            {reviewCount === null ? '—' : reviewCount}
          </div>
        </button>

        <button
          type="button"
          onClick={() => setFilterMode('accepted')}
          className={`p-4 rounded-xl border text-start transition-colors ${
            filterMode === 'accepted' ? 'border-emerald-600 bg-emerald-50/70' : 'border-zu-border bg-white hover:bg-slate-50'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'معتمدة لمراجعة التدقيق' : 'Accepted for Audit Review'}</span>
            <CheckCircle2 className="w-4 h-4 text-emerald-700" />
          </div>
          <div className="text-2xl font-bold text-emerald-700" data-testid="hc-summary-accepted">
            {acceptedCount === null ? '—' : acceptedCount}
          </div>
        </button>
      </div>

      {loadStatus === 'forbidden' && (
        <div
          data-testid="unit-submissions-forbidden"
          className="p-4 rounded-xl bg-amber-50 border border-amber-200 text-amber-900 text-xs flex items-center gap-3"
        >
          <Lock className="w-4 h-4 shrink-0" />
          <span>{errorMessage}</span>
        </div>
      )}

      {loadStatus === 'error' && (
        <div
          data-testid="unit-submissions-error"
          className="p-4 rounded-xl bg-red-50 border border-red-200 text-red-800 text-xs flex items-center justify-between gap-3"
        >
          <span className="flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            {errorMessage}
          </span>
          <button
            type="button"
            data-testid="unit-submissions-retry-btn"
            onClick={() => void loadRequests(false)}
            className="px-3 py-1 rounded bg-white border border-red-200 font-semibold"
          >
            {isRtl ? 'إعادة المحاولة' : 'Retry'}
          </button>
        </div>
      )}

      {loadStatus !== 'error' && loadStatus !== 'forbidden' && (
        <div className="bg-white rounded-xl border border-zu-border overflow-hidden">
          {loadStatus === 'loading' ? (
            <div className="p-10 text-center text-xs text-zu-text-muted" data-testid="unit-submissions-loading">
              {isRtl ? 'جاري تحميل طلبات التسليم...' : 'Loading assigned submission requests...'}
            </div>
          ) : filteredRequests.length === 0 ? (
            <div className="p-10 text-center space-y-2" data-testid="unit-submissions-empty">
              <FileCheck2 className="w-8 h-8 text-slate-300 mx-auto" />
              <div className="text-xs font-semibold text-zu-text">
                {isRtl ? 'لا توجد سجلات لهذه الجهة حالياً.' : 'No records are currently available for this entity.'}
              </div>
              <p className="text-[11px] text-zu-text-muted">
                {isRtl
                  ? `عند قيام مدير الجودة بإنشاء طلب تسليم لـ ${unitDisplayName} سيظهر هنا فوراً.`
                  : `Submission requests assigned by the Quality Manager to ${unitDisplayName} will appear here.`}
              </p>
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-xs text-start">
                <thead className="bg-zu-subtle/50 border-b border-zu-border text-zu-text-muted">
                  <tr>
                    <th className="p-3 font-bold text-start">{isRtl ? 'عنوان الطلب' : 'Request Title'}</th>
                    <th className="p-3 font-bold text-start">{isRtl ? 'التدقيق / المعيار' : 'Audit / Standard'}</th>
                    <th className="p-3 font-bold text-start">{isRtl ? 'الحالة' : 'Status'}</th>
                    <th className="p-3 font-bold text-start">{isRtl ? 'الإصدار والمرفقات' : 'Rev & Files'}</th>
                    <th className="p-3 font-bold text-start">{isRtl ? 'ملاحظات المراجعة' : 'Review Notes'}</th>
                    <th className="p-3 font-bold text-end">{isRtl ? 'الإجراء' : 'Action'}</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-zu-border/70">
                  {filteredRequests.map((req) => {
                    const needsAction = ['Requested', 'DraftInProgress', 'ReturnedForCorrection'].includes(req.status);
                    return (
                      <tr
                        key={req.id}
                        data-testid={`hc-submission-row-${req.id}`}
                        className="hover:bg-slate-50/60 transition-colors"
                      >
                        <td className="p-3">
                          <div className="font-bold text-zu-text">{req.title}</div>
                          <div className="text-[11px] text-zu-text-muted line-clamp-1">{req.description}</div>
                        </td>
                        <td className="p-3 text-zu-text-muted">
                          <div className="font-semibold text-zu-text">{req.isoStandardCode || 'ISO'}</div>
                          <div className="text-[10px]">{req.auditCycleCode || req.auditStatus}</div>
                        </td>
                        <td className="p-3">
                          <SubmissionStatusBadge status={req.status} isRtl={isRtl} />
                        </td>
                        <td className="p-3 text-zu-text-muted">
                          <span>
                            {req.latestRevisionNumber > 0
                              ? isRtl
                                ? `إصدار #${req.latestRevisionNumber}`
                                : `Rev #${req.latestRevisionNumber}`
                              : isRtl
                                ? 'بدون مسودة'
                                : 'No Draft'}
                          </span>
                          <span className="ms-2 text-[10px] bg-slate-100 px-1.5 py-0.5 rounded">
                            {req.activeAttachmentsCount} {isRtl ? 'ملف' : 'files'}
                          </span>
                        </td>
                        <td className="p-3 max-w-xs">
                          {req.latestReviewComment ? (
                            <span className="text-[11px] text-rose-800 line-clamp-2">{req.latestReviewComment}</span>
                          ) : (
                            <span className="text-[11px] text-zu-text-muted">—</span>
                          )}
                        </td>
                        <td className="p-3 text-end">
                          <button
                            type="button"
                            data-testid={`hc-open-package-btn-${req.id}`}
                            onClick={() => setActiveRequestId(req.id)}
                            className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-[11px] font-bold ${
                              needsAction
                                ? 'bg-sky-700 hover:bg-sky-800 text-white'
                                : 'border border-zu-border bg-white hover:bg-slate-50 text-zu-text'
                            }`}
                          >
                            <FolderOpen className="w-3.5 h-3.5" />
                            {needsAction
                              ? req.status === 'ReturnedForCorrection'
                                ? isRtl
                                  ? 'تصحيح وإعادة الإرسال'
                                  : 'Fix & Resubmit'
                                : isRtl
                                  ? 'إعداد وتقديم'
                                  : 'Prepare & Submit'
                              : isRtl
                                ? 'عرض الحزمة'
                                : 'View Package'}
                          </button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      <SubmissionPackageModal
        requestId={activeRequestId}
        isOpen={Boolean(activeRequestId)}
        isRtl={isRtl}
        onClose={() => setActiveRequestId(null)}
        onUpdated={loadRequests}
      />
    </div>
  );
};
