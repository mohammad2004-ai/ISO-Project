import React from 'react';
import { Download, ArrowUpRight, FileText, History, CheckCircle2, RotateCcw, Hash, Lock } from 'lucide-react';
import type {
  SubmissionAttachmentDto,
  SubmissionEventDto,
  SubmissionRevisionDto,
} from '../../types/api';
import { AttachmentScanBadge, formatSubmissionEventLabel } from './SubmissionStatusBadge';

interface SubmissionRevisionTimelineProps {
  requestId: string;
  requestStatus: string;
  revisions: SubmissionRevisionDto[];
  events: SubmissionEventDto[];
  isRtl: boolean;
  canPromoteToEvidence?: boolean;
  promotingAttachmentId?: string | null;
  downloadingAttachmentId?: string | null;
  onDownloadAttachment: (attachment: SubmissionAttachmentDto) => void;
  onPromoteAttachment?: (attachment: SubmissionAttachmentDto) => void;
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

export const SubmissionRevisionTimeline: React.FC<SubmissionRevisionTimelineProps> = ({
  requestStatus,
  revisions,
  events,
  isRtl,
  canPromoteToEvidence = false,
  promotingAttachmentId,
  downloadingAttachmentId,
  onDownloadAttachment,
  onPromoteAttachment,
}) => {
  const sortedRevisions = [...revisions].sort((a, b) => b.revisionNumber - a.revisionNumber);
  const sortedEvents = [...events].sort(
    (a, b) => new Date(b.createdAtUtc).getTime() - new Date(a.createdAtUtc).getTime()
  );

  return (
    <div className="space-y-6">
      <div>
        <div className="flex items-center gap-2 mb-3">
          <FileText className="w-4 h-4 text-sky-700 shrink-0" />
          <h4 className="text-xs font-bold text-zu-text">
            {isRtl ? 'سجل الإصدارات واللقطات المحفوظة' : 'Submission Revisions & Immutable Snapshots'}
          </h4>
        </div>

        {sortedRevisions.length === 0 ? (
          <div className="p-4 rounded-lg border border-zu-border bg-zu-subtle/30 text-xs text-zu-text-muted">
            {isRtl
              ? 'لم يتم إنشاء أي إصدار مسودة أو تسليم بعد.'
              : 'No draft or submitted revisions have been recorded yet.'}
          </div>
        ) : (
          <div className="space-y-3">
            {sortedRevisions.map((rev) => {
              const activeAttachments = rev.attachments.filter((a) => !a.isRemoved);
              const removedAttachments = rev.attachments.filter((a) => a.isRemoved);
              const isImmutable = rev.status !== 'Draft';

              return (
                <div
                  key={rev.id}
                  data-testid={`submission-revision-${rev.revisionNumber}`}
                  className="rounded-xl border border-zu-border bg-white p-4 space-y-3"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2 border-b border-zu-border pb-2.5">
                    <div className="flex items-center gap-2">
                      <span className="px-2 py-0.5 rounded-md bg-slate-100 text-slate-800 text-[11px] font-bold">
                        {isRtl ? `الإصدار #${rev.revisionNumber}` : `Revision #${rev.revisionNumber}`}
                      </span>
                      <span className="text-[11px] font-semibold text-zu-text-muted">{rev.status}</span>
                      {isImmutable && (
                        <span className="inline-flex items-center gap-1 text-[10px] text-slate-600 bg-slate-100 px-2 py-0.5 rounded">
                          <Lock className="w-3 h-3" />
                          {isRtl ? 'لقطة ثابتة غير قابلة للتعديل' : 'Immutable Snapshot'}
                        </span>
                      )}
                    </div>
                    <div className="text-[11px] text-zu-text-muted">
                      {rev.submittedAtUtc
                        ? `${isRtl ? 'تاريخ الإرسال:' : 'Submitted:'} ${new Date(rev.submittedAtUtc).toLocaleString()}`
                        : `${isRtl ? 'آخر حفظ:' : 'Updated:'} ${new Date(rev.updatedAtUtc).toLocaleString()}`}
                    </div>
                  </div>

                  {rev.packageSha256 && (
                    <div className="flex items-center gap-1.5 text-[10px] font-mono text-slate-600 bg-slate-50 px-2.5 py-1.5 rounded border border-slate-200 overflow-x-auto">
                      <Hash className="w-3 h-3 text-slate-500 shrink-0" />
                      <span className="font-semibold">Package SHA-256:</span>
                      <span>{rev.packageSha256}</span>
                    </div>
                  )}

                  {rev.reviewDecision && rev.reviewComment && (
                    <div
                      className={`p-3 rounded-lg border text-xs flex items-start gap-2 ${
                        rev.reviewDecision === 'ReturnedForCorrection'
                          ? 'bg-rose-50 border-rose-200 text-rose-900'
                          : 'bg-emerald-50 border-emerald-200 text-emerald-900'
                      }`}
                    >
                      {rev.reviewDecision === 'ReturnedForCorrection' ? (
                        <RotateCcw className="w-4 h-4 shrink-0 mt-0.5" />
                      ) : (
                        <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
                      )}
                      <div>
                        <div className="font-bold text-[11px] mb-0.5">
                          {rev.reviewDecision === 'ReturnedForCorrection'
                            ? isRtl
                              ? 'ملاحظات مدير الجودة عند الإعادة للتصحيح'
                              : 'Quality Manager Return Comment'
                            : isRtl
                              ? 'ملاحظات اعتماد مدير الجودة'
                              : 'Quality Manager Acceptance Note'}
                        </div>
                        <p className="leading-relaxed">{rev.reviewComment}</p>
                      </div>
                    </div>
                  )}

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-3 text-xs">
                    {rev.executiveSummary && (
                      <div className="bg-zu-subtle/30 p-2.5 rounded-lg border border-zu-border/70">
                        <div className="text-[10px] font-bold text-zu-text-muted mb-1">
                          {isRtl ? 'الملخص التنفيذي' : 'Executive Summary'}
                        </div>
                        <p className="text-zu-text whitespace-pre-wrap">{rev.executiveSummary}</p>
                      </div>
                    )}
                    {rev.activitiesCompleted && (
                      <div className="bg-zu-subtle/30 p-2.5 rounded-lg border border-zu-border/70">
                        <div className="text-[10px] font-bold text-zu-text-muted mb-1">
                          {isRtl ? 'الأنشطة والإجراءات المنفذة' : 'Activities Completed'}
                        </div>
                        <p className="text-zu-text whitespace-pre-wrap">{rev.activitiesCompleted}</p>
                      </div>
                    )}
                    {rev.challengesAndRisks && (
                      <div className="bg-zu-subtle/30 p-2.5 rounded-lg border border-zu-border/70">
                        <div className="text-[10px] font-bold text-zu-text-muted mb-1">
                          {isRtl ? 'التحديات والمخاطر' : 'Challenges & Risks'}
                        </div>
                        <p className="text-zu-text whitespace-pre-wrap">{rev.challengesAndRisks}</p>
                      </div>
                    )}
                    {rev.correctiveActionsSummary && (
                      <div className="bg-zu-subtle/30 p-2.5 rounded-lg border border-zu-border/70">
                        <div className="text-[10px] font-bold text-zu-text-muted mb-1">
                          {isRtl ? 'ملخص الإجراءات التصحيحية' : 'Corrective Actions Summary'}
                        </div>
                        <p className="text-zu-text whitespace-pre-wrap">{rev.correctiveActionsSummary}</p>
                      </div>
                    )}
                  </div>

                  {Object.keys(rev.structuredResponses ?? {}).length > 0 && (
                    <div className="bg-slate-50 p-3 rounded-lg border border-slate-200 space-y-1.5 text-xs">
                      <div className="text-[10px] font-bold text-slate-600">
                        {isRtl ? 'الحقول المطلوبة المهيكلة' : 'Structured Required Responses'}
                      </div>
                      {Object.entries(rev.structuredResponses).map(([key, val]) => (
                        <div key={key} className="flex flex-col sm:flex-row sm:gap-2">
                          <span className="font-semibold text-slate-700">{key}:</span>
                          <span className="text-slate-800">{val}</span>
                        </div>
                      ))}
                    </div>
                  )}

                  {activeAttachments.length > 0 && (
                    <div className="space-y-2">
                      <div className="text-[11px] font-bold text-zu-text-muted">
                        {isRtl ? `المرفقات (${activeAttachments.length})` : `Attachments (${activeAttachments.length})`}
                      </div>
                      {activeAttachments.map((att) => {
                        const isPromoted = Boolean(att.promotedEvidenceVersionId);
                        const scanPassed = att.fileSecurityScanStatus === 'Passed';
                        const canPromoteHere =
                          canPromoteToEvidence &&
                          requestStatus === 'AcceptedForAuditReview' &&
                          scanPassed &&
                          !isPromoted;

                        return (
                          <div
                            key={att.id}
                            className="flex flex-wrap items-center justify-between gap-2 p-2.5 rounded-lg border border-zu-border bg-zu-subtle/20 text-xs"
                          >
                            <div className="min-w-0 flex-1 space-y-1">
                              <div className="flex flex-wrap items-center gap-2">
                                <span className="font-semibold text-zu-text truncate">{att.sanitizedFileName}</span>
                                <span className="text-[10px] text-zu-text-muted">{formatBytes(att.fileSizeBytes)}</span>
                                <AttachmentScanBadge status={att.fileSecurityScanStatus} isRtl={isRtl} />
                                {isPromoted && (
                                  <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-900 text-[10px] font-bold">
                                    <CheckCircle2 className="w-3 h-3" />
                                    {isRtl ? 'مرحّل للأدلة الرسمية' : 'Promoted to Official Evidence'}
                                  </span>
                                )}
                              </div>
                              {att.description && (
                                <div className="text-[11px] text-zu-text-muted">{att.description}</div>
                              )}
                              <div className="text-[10px] font-mono text-slate-500 truncate">
                                SHA-256: {att.sha256Hash}
                              </div>
                            </div>

                            <div className="flex items-center gap-2 shrink-0">
                              <button
                                type="button"
                                onClick={() => onDownloadAttachment(att)}
                                disabled={downloadingAttachmentId === att.id}
                                className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-zu-text text-[11px] font-semibold disabled:opacity-50"
                              >
                                <Download className="w-3.5 h-3.5" />
                                {downloadingAttachmentId === att.id
                                  ? isRtl
                                    ? 'جاري التنزيل...'
                                    : 'Downloading...'
                                  : isRtl
                                    ? 'تنزيل'
                                    : 'Download'}
                              </button>

                              {canPromoteToEvidence && onPromoteAttachment && !isPromoted && (
                                <button
                                  type="button"
                                  onClick={() => onPromoteAttachment(att)}
                                  disabled={!canPromoteHere || promotingAttachmentId === att.id}
                                  title={
                                    requestStatus !== 'AcceptedForAuditReview'
                                      ? isRtl
                                        ? 'يُشترط اعتماد الحزمة أولاً'
                                        : 'Submission must be accepted first'
                                      : !scanPassed
                                        ? isRtl
                                          ? 'يتطلب اجتياز الفحص الأمني أولاً'
                                          : 'Requires Passed security scan status'
                                        : undefined
                                  }
                                  className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-emerald-700 hover:bg-emerald-800 text-white text-[11px] font-semibold disabled:opacity-40 disabled:cursor-not-allowed"
                                >
                                  <ArrowUpRight className="w-3.5 h-3.5" />
                                  {promotingAttachmentId === att.id
                                    ? isRtl
                                      ? 'جاري الترحيل...'
                                      : 'Promoting...'
                                    : isRtl
                                      ? 'ترحيل للأدلة الرسمية'
                                      : 'Promote to Evidence'}
                                </button>
                              )}
                            </div>
                          </div>
                        );
                      })}
                    </div>
                  )}

                  {removedAttachments.length > 0 && (
                    <div className="text-[10px] text-zu-text-muted">
                      {isRtl
                        ? `تمت إزالة ${removedAttachments.length} مرفق من هذه المسودة قبل الإرسال.`
                        : `${removedAttachments.length} draft attachment(s) removed prior to submission.`}
                    </div>
                  )}
                </div>
              );
            })}
          </div>
        )}
      </div>

      <div>
        <div className="flex items-center gap-2 mb-3">
          <History className="w-4 h-4 text-slate-600 shrink-0" />
          <h4 className="text-xs font-bold text-zu-text">
            {isRtl ? 'السجل التسلسلي للأحداث (غير قابل للتعديل)' : 'Append-Only Submission Audit Trail'}
          </h4>
        </div>

        <div className="rounded-xl border border-zu-border bg-white divide-y divide-zu-border/70">
          {sortedEvents.map((ev) => (
            <div key={ev.id} className="p-3 flex flex-wrap items-start justify-between gap-2 text-xs">
              <div className="space-y-0.5">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-bold text-zu-text">
                    {formatSubmissionEventLabel(ev.eventType, isRtl)}
                  </span>
                  {ev.revisionNumber && (
                    <span className="text-[10px] px-1.5 py-0.5 rounded bg-slate-100 text-slate-700 font-semibold">
                      {isRtl ? `إصدار #${ev.revisionNumber}` : `Rev #${ev.revisionNumber}`}
                    </span>
                  )}
                  {ev.toStatus && (
                    <span className="text-[10px] text-zu-text-muted">
                      {ev.fromStatus ? `${ev.fromStatus} -> ${ev.toStatus}` : ev.toStatus}
                    </span>
                  )}
                </div>
                <div className="text-[11px] text-zu-text-muted">
                  {(isRtl ? ev.actorNameAr : ev.actorNameEn) || ev.actorRole}
                </div>
                {ev.commentText && (
                  <div className="text-[11px] text-slate-700 bg-slate-50 px-2 py-1 rounded border border-slate-200 mt-1">
                    {ev.commentText}
                  </div>
                )}
              </div>
              <div className="text-[10px] text-zu-text-muted shrink-0">
                {new Date(ev.createdAtUtc).toLocaleString()}
              </div>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
};

