import React, { useEffect, useState } from 'react';
import {
  Plus,
  RefreshCw,
  AlertCircle,
  Inbox,
  SearchCheck,
  CheckCircle2,
  RotateCcw,
  Clock,
  FileSearch,
} from 'lucide-react';
import type { SubmissionRequestSummaryDto } from '../../types/api';
import { listSubmissions } from '../../services/api';
import { mapSafeApiError } from '../../utils/safeApiError';
import { SubmissionStatusBadge } from './SubmissionStatusBadge';
import { CreateSubmissionRequestModal } from './CreateSubmissionRequestModal';
import { SubmissionReviewModal } from './SubmissionReviewModal';

interface QmIncomingSubmissionsViewProps {
  isRtl: boolean;
  onSubmissionsChanged?: () => Promise<void> | void;
}

export const QmIncomingSubmissionsView: React.FC<QmIncomingSubmissionsViewProps> = ({
  isRtl,
  onSubmissionsChanged,
}) => {
  const [requests, setRequests] = useState<SubmissionRequestSummaryDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [statusFilter, setStatusFilter] = useState<string>('ALL');
  const [unitCodeFilter, setUnitCodeFilter] = useState<string>('ALL');
  const [createOpen, setCreateOpen] = useState(false);
  const [reviewRequestId, setReviewRequestId] = useState<string | null>(null);

  const loadRequests = async (silent = false) => {
    if (!silent) {
      setLoading(true);
      setError(null);
    }
    try {
      const data = await listSubmissions();
      setRequests(data);
    } catch (err: unknown) {
      if (!silent) {
        setError(mapSafeApiError(err, isRtl).message);
      }
    } finally {
      if (!silent) {
        setLoading(false);
      }
    }
  };

  useEffect(() => {
    void loadRequests(false);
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
  }, []);

  const handleUpdated = async () => {
    await loadRequests();
    if (onSubmissionsChanged) {
      await onSubmissionsChanged();
    }
  };

  const incomingCount = requests.filter(
    (r) => r.status === 'Submitted' || r.status === 'Resubmitted'
  ).length;
  const underReviewCount = requests.filter((r) => r.status === 'UnderReview').length;
  const returnedCount = requests.filter((r) => r.status === 'ReturnedForCorrection').length;
  const acceptedCount = requests.filter((r) => r.status === 'AcceptedForAuditReview').length;

  const filteredRequests = requests.filter((r) => {
    if (unitCodeFilter !== 'ALL' && r.unitCode !== unitCodeFilter) return false;
    if (statusFilter === 'ALL') return true;
    if (statusFilter === 'INCOMING') return r.status === 'Submitted' || r.status === 'Resubmitted';
    return r.status === statusFilter;
  });

  const uniqueUnitCodes = Array.from(new Set(requests.map((r) => r.unitCode).filter(Boolean))).sort();

  return (
    <div className="space-y-6" data-testid="qm-submissions-view">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-lg font-bold text-zu-text">
            {isRtl ? 'تسليمات الجهات المؤسسية ومراجعة مدير الجودة' : 'Institutional Submissions & QM Review'}
          </h2>
          <p className="text-xs text-zu-text-muted">
            {isRtl
              ? 'إصدار طلبات التسليم للكليات والوحدات، مراجعة الحزم الواردة، إعادتها للتصحيح أو اعتمادها وترحيل ملفاتها المفحوصة للأدلة الرسمية'
              : 'Issue submission requests across colleges and entities, review submitted packages, return for correction, or accept & promote scanned attachments'}
          </p>
        </div>

        <div className="flex items-center gap-2">
          {uniqueUnitCodes.length > 0 && (
            <select
              value={unitCodeFilter}
              onChange={(e) => setUnitCodeFilter(e.target.value)}
              className="px-3 py-2 rounded-lg border border-zu-border bg-white text-xs font-semibold text-zu-text"
            >
              <option value="ALL">{isRtl ? 'جميع الجهات' : 'All Entities'}</option>
              {uniqueUnitCodes.map((code) => (
                <option key={code} value={code}>
                  {code}
                </option>
              ))}
            </select>
          )}
          <button
            type="button"
            onClick={() => void loadRequests(false)}
            disabled={loading}
            className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-xs font-semibold text-zu-text disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            {isRtl ? 'تحديث' : 'Refresh'}
          </button>
          <button
            type="button"
            data-testid="qm-open-create-submission-btn"
            onClick={() => setCreateOpen(true)}
            className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-sky-700 hover:bg-sky-800 text-white text-xs font-bold"
          >
            <Plus className="w-4 h-4" />
            {isRtl ? 'إنشاء طلب تسليم جديد' : 'New Submission Request'}
          </button>
        </div>
      </div>

      <div className="grid grid-cols-2 lg:grid-cols-5 gap-3 text-xs">
        <button
          type="button"
          onClick={() => setStatusFilter('ALL')}
          className={`p-3.5 rounded-xl border text-start ${
            statusFilter === 'ALL' ? 'border-sky-600 bg-sky-50/70' : 'border-zu-border bg-white'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'الكل' : 'All Requests'}</span>
            <Inbox className="w-4 h-4 text-sky-700" />
          </div>
          <div className="text-xl font-bold text-zu-text">{requests.length}</div>
        </button>

        <button
          type="button"
          onClick={() => setStatusFilter('INCOMING')}
          className={`p-3.5 rounded-xl border text-start ${
            statusFilter === 'INCOMING' ? 'border-indigo-600 bg-indigo-50/70' : 'border-zu-border bg-white'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'واردة للمراجعة' : 'Incoming'}</span>
            <Clock className="w-4 h-4 text-indigo-700" />
          </div>
          <div className="text-xl font-bold text-indigo-700">{incomingCount}</div>
        </button>

        <button
          type="button"
          onClick={() => setStatusFilter('UnderReview')}
          className={`p-3.5 rounded-xl border text-start ${
            statusFilter === 'UnderReview' ? 'border-amber-600 bg-amber-50/70' : 'border-zu-border bg-white'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'قيد المراجعة' : 'Under Review'}</span>
            <SearchCheck className="w-4 h-4 text-amber-700" />
          </div>
          <div className="text-xl font-bold text-amber-700">{underReviewCount}</div>
        </button>

        <button
          type="button"
          onClick={() => setStatusFilter('ReturnedForCorrection')}
          className={`p-3.5 rounded-xl border text-start ${
            statusFilter === 'ReturnedForCorrection' ? 'border-rose-600 bg-rose-50/70' : 'border-zu-border bg-white'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'معادة للتصحيح' : 'Returned'}</span>
            <RotateCcw className="w-4 h-4 text-rose-700" />
          </div>
          <div className="text-xl font-bold text-rose-700">{returnedCount}</div>
        </button>

        <button
          type="button"
          onClick={() => setStatusFilter('AcceptedForAuditReview')}
          className={`p-3.5 rounded-xl border text-start ${
            statusFilter === 'AcceptedForAuditReview' ? 'border-emerald-600 bg-emerald-50/70' : 'border-zu-border bg-white'
          }`}
        >
          <div className="flex items-center justify-between text-zu-text-muted mb-1">
            <span>{isRtl ? 'معتمدة' : 'Accepted'}</span>
            <CheckCircle2 className="w-4 h-4 text-emerald-700" />
          </div>
          <div className="text-xl font-bold text-emerald-700">{acceptedCount}</div>
        </button>
      </div>

      {error && (
        <div className="p-4 rounded-xl bg-red-50 border border-red-200 text-red-800 text-xs flex items-center justify-between gap-2">
          <span className="flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            {error}
          </span>
          <button
            type="button"
            onClick={() => void loadRequests(false)}
            className="px-3 py-1 rounded bg-white border border-red-200 font-semibold"
          >
            {isRtl ? 'إعادة المحاولة' : 'Retry'}
          </button>
        </div>
      )}

      <div className="bg-white rounded-xl border border-zu-border overflow-hidden">
        {loading ? (
          <div className="p-10 text-center text-xs text-zu-text-muted">
            {isRtl ? 'جاري تحميل قائمة التسليمات...' : 'Loading Health Center submissions...'}
          </div>
        ) : filteredRequests.length === 0 ? (
          <div className="p-10 text-center space-y-2 text-xs text-zu-text-muted">
            <Inbox className="w-8 h-8 text-slate-300 mx-auto" />
            <div className="font-semibold text-zu-text">
              {isRtl ? 'لا توجد تسليمات ضمن هذا التصنيف' : 'No submissions in this filter'}
            </div>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-xs text-start">
              <thead className="bg-zu-subtle/50 border-b border-zu-border text-zu-text-muted">
                <tr>
                  <th className="p-3 font-bold text-start">{isRtl ? 'عنوان الطلب' : 'Title'}</th>
                  <th className="p-3 font-bold text-start">{isRtl ? 'التدقيق / المعيار' : 'Audit / ISO'}</th>
                  <th className="p-3 font-bold text-start">{isRtl ? 'الحالة' : 'Status'}</th>
                  <th className="p-3 font-bold text-start">{isRtl ? 'الإصدار والمرفقات' : 'Rev & Files'}</th>
                  <th className="p-3 font-bold text-start">{isRtl ? 'آخر تحديث' : 'Last Update'}</th>
                  <th className="p-3 font-bold text-end">{isRtl ? 'المراجعة' : 'Review'}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-zu-border/70">
                {filteredRequests.map((req) => (
                  <tr
                    key={req.id}
                    data-testid={`qm-submission-row-${req.id}`}
                    className="hover:bg-slate-50/60"
                  >
                    <td className="p-3">
                      <div className="font-bold text-zu-text">{req.title}</div>
                      <div className="text-[11px] text-zu-text-muted line-clamp-1">{req.description}</div>
                    </td>
                    <td className="p-3 text-zu-text-muted">
                      <div className="font-semibold text-zu-text">{req.isoStandardCode || 'ISO'}</div>
                      <div className="text-[10px]">{req.unitNameAr}</div>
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
                        {req.activeAttachmentsCount} {isRtl ? 'مرفق' : 'files'}
                      </span>
                    </td>
                    <td className="p-3 text-[11px] text-zu-text-muted">
                      {new Date(req.updatedAtUtc).toLocaleString()}
                    </td>
                    <td className="p-3 text-end">
                      <button
                        type="button"
                        data-testid={`qm-open-review-btn-${req.id}`}
                        onClick={() => setReviewRequestId(req.id)}
                        className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-900 text-white text-[11px] font-bold"
                      >
                        <FileSearch className="w-3.5 h-3.5" />
                        {isRtl ? 'فتح المراجعة' : 'Open Review'}
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <CreateSubmissionRequestModal
        isOpen={createOpen}
        isRtl={isRtl}
        onClose={() => setCreateOpen(false)}
        onCreated={handleUpdated}
      />

      <SubmissionReviewModal
        requestId={reviewRequestId}
        isOpen={Boolean(reviewRequestId)}
        isRtl={isRtl}
        onClose={() => setReviewRequestId(null)}
        onUpdated={handleUpdated}
      />
    </div>
  );
};

