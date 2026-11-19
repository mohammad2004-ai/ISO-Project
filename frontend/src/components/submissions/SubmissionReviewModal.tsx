import React, { useEffect, useState } from 'react';
import {
  X,
  AlertCircle,
  SearchCheck,
  RotateCcw,
  CheckCircle2,
  ShieldAlert,
} from 'lucide-react';
import type { SubmissionAttachmentDto, SubmissionRequestDetailDto } from '../../types/api';
import {
  acceptSubmissionForAuditReview,
  downloadSubmissionAttachmentBlob,
  getSubmissionDetail,
  promoteSubmissionAttachmentToEvidence,
  returnSubmissionForCorrection,
  startSubmissionReview,
} from '../../services/api';
import { SubmissionStatusBadge } from './SubmissionStatusBadge';
import { SubmissionRevisionTimeline } from './SubmissionRevisionTimeline';

interface SubmissionReviewModalProps {
  requestId: string | null;
  isOpen: boolean;
  isRtl: boolean;
  onClose: () => void;
  onUpdated: () => Promise<void> | void;
}

export const SubmissionReviewModal: React.FC<SubmissionReviewModalProps> = ({
  requestId,
  isOpen,
  isRtl,
  onClose,
  onUpdated,
}) => {
  const [detail, setDetail] = useState<SubmissionRequestDetailDto | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  const [returnComment, setReturnComment] = useState('');
  const [acceptComment, setAcceptComment] = useState('');
  const [busyAction, setBusyAction] = useState<string | null>(null);
  const [downloadingId, setDownloadingId] = useState<string | null>(null);
  const [promotingId, setPromotingId] = useState<string | null>(null);

  const loadDetail = async () => {
    if (!requestId) return;
    setLoading(true);
    setError(null);
    try {
      const data = await getSubmissionDetail(requestId);
      setDetail(data);
    } catch (err: any) {
      setError(err?.message || (isRtl ? 'تعذر تحميل تفاصيل المراجعة' : 'Failed to load review details'));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isOpen && requestId) {
      setActionError(null);
      setSuccessMsg(null);
      setReturnComment('');
      setAcceptComment('');
      loadDetail();
    }
  }, [isOpen, requestId]);

  if (!isOpen || !requestId) return null;

  const canStartReview =
    detail?.request.status === 'Submitted' || detail?.request.status === 'Resubmitted';
  const isUnderReview = detail?.request.status === 'UnderReview';
  const isAccepted = detail?.request.status === 'AcceptedForAuditReview';

  const handleStartReview = async () => {
    if (!detail) return;
    setActionError(null);
    setSuccessMsg(null);
    setBusyAction('start-review');
    try {
      const updated = await startSubmissionReview(detail.request.id, detail.request.versionToken);
      setDetail(updated);
      setSuccessMsg(isRtl ? 'بدأت مراجعة الحزمة من مدير الجودة.' : 'Quality Manager review started.');
      await onUpdated();
    } catch (err: any) {
      setActionError(err?.message || (isRtl ? 'تعذر بدء المراجعة' : 'Failed to start review'));
    } finally {
      setBusyAction(null);
    }
  };

  const handleReturn = async () => {
    if (!detail) return;
    setActionError(null);
    setSuccessMsg(null);

    if (!returnComment.trim()) {
      setActionError(
        isRtl
          ? 'يُشترط كتابة سبب واضح وملاحظات التصحيح قبل إعادة الحزمة للمركز الصحي.'
          : 'A non-empty return comment is required before returning the package for correction.'
      );
      return;
    }

    setBusyAction('return');
    try {
      const updated = await returnSubmissionForCorrection(detail.request.id, {
        reviewComment: returnComment.trim(),
        expectedVersionToken: detail.request.versionToken,
      });
      setDetail(updated);
      setReturnComment('');
      setSuccessMsg(
        isRtl
          ? 'تمت إعادة الحزمة إلى المركز الصحي للتصحيح مع توثيق الملاحظات.'
          : 'Submission returned to Health Center for correction.'
      );
      await onUpdated();
    } catch (err: any) {
      setActionError(err?.message || (isRtl ? 'تعذر إعادة الحزمة للتصحيح' : 'Failed to return package'));
    } finally {
      setBusyAction(null);
    }
  };

  const handleAccept = async () => {
    if (!detail) return;
    setActionError(null);
    setSuccessMsg(null);
    setBusyAction('accept');
    try {
      const updated = await acceptSubmissionForAuditReview(detail.request.id, {
        reviewComment: acceptComment.trim() || undefined,
        expectedVersionToken: detail.request.versionToken,
      });
      setDetail(updated);
      setAcceptComment('');
      setSuccessMsg(
        isRtl
          ? 'تم اعتماد الحزمة لمراجعة التدقيق. لم تتغير حالة التدقيق الرسمي أو التقرير النهائي.'
          : 'Submission accepted for audit review. Official audit and report states remain unchanged.'
      );
      await onUpdated();
    } catch (err: any) {
      setActionError(err?.message || (isRtl ? 'تعذر اعتماد الحزمة' : 'Failed to accept submission'));
    } finally {
      setBusyAction(null);
    }
  };

  const handleDownloadAttachment = async (att: SubmissionAttachmentDto) => {
    if (!detail) return;
    setDownloadingId(att.id);
    setActionError(null);
    try {
      const { blob, fileName } = await downloadSubmissionAttachmentBlob(detail.request.id, att.id);
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName || att.sanitizedFileName;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
    } catch (err: any) {
      setActionError(err?.message || (isRtl ? 'تعذر تنزيل المرفق' : 'Failed to download attachment'));
    } finally {
      setDownloadingId(null);
    }
  };

  const handlePromoteAttachment = async (att: SubmissionAttachmentDto) => {
    if (!detail) return;
    setPromotingId(att.id);
    setActionError(null);
    setSuccessMsg(null);
    try {
      await promoteSubmissionAttachmentToEvidence(detail.request.id, att.id, {
        documentTitle: att.description || att.sanitizedFileName,
        category: 'HealthCenterSubmission',
      });
      setSuccessMsg(
        isRtl
          ? 'تم ترحيل المرفق بنجاح إلى مستودع الأدلة الرسمي بحالة انتظار فحص الأدلة الرسمي.'
          : 'Attachment promoted to official evidence repository cleanly.'
      );
      await loadDetail();
      await onUpdated();
    } catch (err: any) {
      setActionError(
        err?.message || (isRtl ? 'تعذر ترحيل المرفق إلى الأدلة الرسمية' : 'Failed to promote attachment')
      );
    } finally {
      setPromotingId(null);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 bg-slate-900/45 backdrop-blur-xs flex items-center justify-center p-4"
      dir={isRtl ? 'rtl' : 'ltr'}
    >
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-4xl max-h-[90vh] flex flex-col overflow-hidden">
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between gap-3">
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <h3 className="text-sm font-bold text-zu-text truncate">
                {detail?.request.title || (isRtl ? 'مراجعة حزمة المركز الصحي' : 'Review Health Center Submission')}
              </h3>
              {detail && <SubmissionStatusBadge status={detail.request.status} isRtl={isRtl} />}
            </div>
            <p className="text-[11px] text-zu-text-muted mt-0.5">
              {isRtl
                ? 'صلاحية مراجعة مدير الجودة — الفحص، الإعادة للتصحيح، أو الاعتماد لمراجعة التدقيق'
                : 'Quality Manager Review — Inspect, Return for Correction, or Accept for Audit Review'}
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

        <div className="flex-1 overflow-y-auto p-5 space-y-5 text-xs">
          {loading && !detail && (
            <div className="p-8 text-center text-zu-text-muted">
              {isRtl ? 'جاري تحميل بيانات المراجعة...' : 'Loading review data...'}
            </div>
          )}

          {error && (
            <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-800 flex items-center justify-between gap-2">
              <span className="flex items-center gap-2">
                <AlertCircle className="w-4 h-4 shrink-0" />
                {error}
              </span>
              <button
                type="button"
                onClick={loadDetail}
                className="px-2.5 py-1 rounded bg-white border border-red-200 text-[11px] font-semibold"
              >
                {isRtl ? 'إعادة المحاولة' : 'Retry'}
              </button>
            </div>
          )}

          {actionError && (
            <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-800 flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{actionError}</span>
            </div>
          )}

          {successMsg && (
            <div className="p-3 rounded-lg bg-emerald-50 border border-emerald-200 text-emerald-800 flex items-center gap-2">
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>{successMsg}</span>
            </div>
          )}

          {detail && (
            <>
              <div className="rounded-xl border border-zu-border bg-zu-subtle/30 p-4 space-y-2">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="font-bold text-zu-text">{detail.request.title}</span>
                  <span className="text-[11px] text-zu-text-muted">
                    {detail.request.isoStandardCode} — {detail.request.auditStatus}
                  </span>
                </div>
                <p className="text-zu-text-muted">{detail.request.description}</p>
              </div>

              {canStartReview && (
                <div className="p-4 rounded-xl border border-indigo-200 bg-indigo-50/60 flex flex-wrap items-center justify-between gap-3">
                  <div>
                    <div className="font-bold text-indigo-950">
                      {isRtl ? 'الحزمة جاهزة لبدء مراجعة مدير الجودة' : 'Submission Package Ready for Review'}
                    </div>
                    <p className="text-[11px] text-indigo-800 mt-0.5">
                      {isRtl
                        ? 'ابدأ المراجعة لتتمكن من إعادة الحزمة للتصحيح أو اعتمادها لمراجعة التدقيق.'
                        : 'Start review to enable Returning for Correction or Accepting for Audit Review.'}
                    </p>
                  </div>
                  <button
                    type="button"
                    data-testid="qm-start-review-btn"
                    onClick={handleStartReview}
                    disabled={busyAction !== null}
                    className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-indigo-700 hover:bg-indigo-800 text-white font-bold disabled:opacity-50"
                  >
                    <SearchCheck className="w-4 h-4" />
                    {busyAction === 'start-review'
                      ? isRtl
                        ? 'جاري بدء المراجعة...'
                        : 'Starting...'
                      : isRtl
                        ? 'بدء المراجعة'
                        : 'Start Review'}
                  </button>
                </div>
              )}

              {isUnderReview && (
                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <div className="rounded-xl border border-rose-200 bg-rose-50/40 p-4 space-y-3">
                    <div className="font-bold text-rose-900 flex items-center gap-1.5">
                      <RotateCcw className="w-4 h-4" />
                      <span>{isRtl ? 'إعادة الحزمة للتصحيح' : 'Return for Correction'}</span>
                    </div>
                    <textarea
                      data-testid="qm-return-comment-input"
                      rows={3}
                      value={returnComment}
                      onChange={(e) => setReturnComment(e.target.value)}
                      placeholder={
                        isRtl
                          ? 'اكتب أسباب الإعادة والمطلوب تصحيحه بوضوح (إلزامي)...'
                          : 'Enter mandatory return reason and correction instructions...'
                      }
                      className="w-full rounded-lg border border-rose-200 bg-white px-3 py-2 text-xs"
                    />
                    <button
                      type="button"
                      data-testid="qm-return-submit-btn"
                      onClick={handleReturn}
                      disabled={busyAction !== null}
                      className="w-full inline-flex items-center justify-center gap-1.5 px-4 py-2 rounded-lg bg-rose-700 hover:bg-rose-800 text-white font-bold disabled:opacity-50"
                    >
                      <RotateCcw className="w-3.5 h-3.5" />
                      {busyAction === 'return'
                        ? isRtl
                          ? 'جاري الإعادة...'
                          : 'Returning...'
                        : isRtl
                          ? 'إعادة للمركز الصحي للتصحيح'
                          : 'Return for Correction'}
                    </button>
                  </div>

                  <div className="rounded-xl border border-emerald-200 bg-emerald-50/40 p-4 space-y-3">
                    <div className="font-bold text-emerald-900 flex items-center gap-1.5">
                      <CheckCircle2 className="w-4 h-4" />
                      <span>{isRtl ? 'اعتماد لمراجعة التدقيق' : 'Accept for Audit Review'}</span>
                    </div>
                    <p className="text-[11px] text-emerald-900/80 leading-relaxed">
                      {isRtl
                        ? 'ملاحظة حوكمة: الاعتماد يفتح ترحيل المرفقات المفحوصة فقط ولا يُغلق التدقيق ولا يُعتمد التقرير الرسمي تلقائياً.'
                        : 'Governance Guard: Accepting unlocks scanned evidence promotion only and does NOT close the audit or finalize official reports.'}
                    </p>
                    <textarea
                      data-testid="qm-accept-comment-input"
                      rows={2}
                      value={acceptComment}
                      onChange={(e) => setAcceptComment(e.target.value)}
                      placeholder={isRtl ? 'ملاحظة اعتماد اختيارية...' : 'Optional acceptance note...'}
                      className="w-full rounded-lg border border-emerald-200 bg-white px-3 py-2 text-xs"
                    />
                    <button
                      type="button"
                      data-testid="qm-accept-submit-btn"
                      onClick={handleAccept}
                      disabled={busyAction !== null}
                      className="w-full inline-flex items-center justify-center gap-1.5 px-4 py-2 rounded-lg bg-emerald-700 hover:bg-emerald-800 text-white font-bold disabled:opacity-50"
                    >
                      <CheckCircle2 className="w-3.5 h-3.5" />
                      {busyAction === 'accept'
                        ? isRtl
                          ? 'جاري الاعتماد...'
                          : 'Accepting...'
                        : isRtl
                          ? 'اعتماد الحزمة لمراجعة التدقيق'
                          : 'Accept for Audit Review'}
                    </button>
                  </div>
                </div>
              )}

              {isAccepted && (
                <div className="p-3.5 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-900 flex items-start gap-2.5">
                  <ShieldAlert className="w-4 h-4 shrink-0 mt-0.5 text-emerald-700" />
                  <div className="text-[11px] leading-relaxed">
                    <span className="font-bold">
                      {isRtl ? 'ضوابط الترحيل للأدلة الرسمية:' : 'Official Evidence Promotion Policy:'}{' '}
                    </span>
                    {isRtl
                      ? 'يُفعَّل زر "ترحيل للأدلة الرسمية" أدناه حصراً للمرفقات التي اجتازت الفحص الأمني (Scan Passed).'
                      : 'The "Promote to Evidence" button below is enabled strictly for attachments with Passed security scan status.'}
                  </div>
                </div>
              )}

              <SubmissionRevisionTimeline
                requestId={detail.request.id}
                requestStatus={detail.request.status}
                revisions={detail.revisions}
                events={detail.events}
                isRtl={isRtl}
                canPromoteToEvidence={isAccepted}
                promotingAttachmentId={promotingId}
                downloadingAttachmentId={downloadingId}
                onDownloadAttachment={handleDownloadAttachment}
                onPromoteAttachment={handlePromoteAttachment}
              />
            </>
          )}
        </div>
      </div>
    </div>
  );
};

