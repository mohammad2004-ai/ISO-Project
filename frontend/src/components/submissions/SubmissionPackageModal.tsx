import React, { useEffect, useState } from 'react';
import {
  X,
  Upload,
  Trash2,
  Save,
  Send,
  AlertCircle,
  RotateCcw,
  Lock,
  CheckCircle2,
  FileUp,
} from 'lucide-react';
import type { SubmissionAttachmentDto, SubmissionRequestDetailDto } from '../../types/api';
import {
  downloadSubmissionAttachmentBlob,
  getSubmissionDetail,
  removeSubmissionAttachment,
  saveSubmissionDraft,
  submitSubmissionPackage,
  uploadSubmissionAttachment,
} from '../../services/api';
import { SubmissionStatusBadge } from './SubmissionStatusBadge';
import { SubmissionRevisionTimeline } from './SubmissionRevisionTimeline';
import { mapSafeApiError } from '../../utils/safeApiError';

interface SubmissionPackageModalProps {
  requestId: string | null;
  isOpen: boolean;
  isRtl: boolean;
  onClose: () => void;
  onUpdated: () => Promise<void> | void;
}

const MAX_ATTACHMENT_BYTES = 25 * 1024 * 1024;
const ALLOWED_EXTENSIONS = ['.pdf', '.docx', '.xlsx', '.png', '.jpg', '.jpeg'];

function isEditableStatus(status: string): boolean {
  return (
    status === 'Requested' ||
    status === 'DraftInProgress' ||
    status === 'ReturnedForCorrection'
  );
}

export const SubmissionPackageModal: React.FC<SubmissionPackageModalProps> = ({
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

  const [executiveSummary, setExecutiveSummary] = useState('');
  const [activitiesCompleted, setActivitiesCompleted] = useState('');
  const [challengesAndRisks, setChallengesAndRisks] = useState('');
  const [correctiveActionsSummary, setCorrectiveActionsSummary] = useState('');
  const [additionalNotes, setAdditionalNotes] = useState('');
  const [structuredResponses, setStructuredResponses] = useState<Record<string, string>>({});

  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [fileDescription, setFileDescription] = useState('');
  const [uploading, setUploading] = useState(false);
  const [removingId, setRemovingId] = useState<string | null>(null);
  const [savingDraft, setSavingDraft] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [confirmSubmit, setConfirmSubmit] = useState(false);
  const [downloadingId, setDownloadingId] = useState<string | null>(null);

  const syncFormFromDetail = (data: SubmissionRequestDetailDto) => {
    setDetail(data);
    const activeDraft =
      data.revisions.find((r) => r.status === 'Draft') ??
      data.revisions[data.revisions.length - 1];
    if (activeDraft) {
      setExecutiveSummary(activeDraft.executiveSummary ?? '');
      setActivitiesCompleted(activeDraft.activitiesCompleted ?? '');
      setChallengesAndRisks(activeDraft.challengesAndRisks ?? '');
      setCorrectiveActionsSummary(activeDraft.correctiveActionsSummary ?? '');
      setAdditionalNotes(activeDraft.additionalNotes ?? '');
      const nextStructured: Record<string, string> = {};
      for (const field of data.request.requiredReportFields ?? []) {
        nextStructured[field] = activeDraft.structuredResponses?.[field] ?? '';
      }
      setStructuredResponses({ ...activeDraft.structuredResponses, ...nextStructured });
    } else {
      setExecutiveSummary('');
      setActivitiesCompleted('');
      setChallengesAndRisks('');
      setCorrectiveActionsSummary('');
      setAdditionalNotes('');
      const initialStructured: Record<string, string> = {};
      for (const field of data.request.requiredReportFields ?? []) {
        initialStructured[field] = '';
      }
      setStructuredResponses(initialStructured);
    }
  };

  const loadDetail = async () => {
    if (!requestId) return;
    setLoading(true);
    setError(null);
    try {
      const data = await getSubmissionDetail(requestId);
      syncFormFromDetail(data);
    } catch (err: unknown) {
      setError(mapSafeApiError(err, isRtl).message);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isOpen && requestId) {
      setActionError(null);
      setSuccessMsg(null);
      setConfirmSubmit(false);
      setSelectedFile(null);
      setFileDescription('');
      loadDetail();
    }
  }, [isOpen, requestId]);

  if (!isOpen || !requestId) return null;

  const canEdit = detail ? isEditableStatus(detail.request.status) : false;
  const activeDraft = detail?.revisions.find((r) => r.status === 'Draft');
  const draftAttachments = (activeDraft?.attachments ?? []).filter((a) => !a.isRemoved);
  const isResubmission = detail
    ? detail.request.status === 'ReturnedForCorrection' ||
      detail.revisions.some((r) => r.status !== 'Draft')
    : false;

  const hasNarrativeContent = Boolean(
    executiveSummary.trim() ||
      activitiesCompleted.trim() ||
      challengesAndRisks.trim() ||
      correctiveActionsSummary.trim() ||
      additionalNotes.trim() ||
      Object.values(structuredResponses).some((v) => v.trim())
  );

  const handleUploadFile = async () => {
    if (!selectedFile || !detail) return;
    setActionError(null);
    setSuccessMsg(null);

    const lower = selectedFile.name.toLowerCase();
    const hasAllowedExt = ALLOWED_EXTENSIONS.some((ext) => lower.endsWith(ext));
    if (!hasAllowedExt) {
      setActionError(
        isRtl
          ? 'صيغة الملف غير مدعومة. الصيغ المسموح بها: PDF, DOCX, XLSX, PNG, JPG'
          : 'Unsupported file format. Allowed: PDF, DOCX, XLSX, PNG, JPG'
      );
      return;
    }

    if (selectedFile.size <= 0 || selectedFile.size > MAX_ATTACHMENT_BYTES) {
      setActionError(
        isRtl
          ? 'حجم الملف غير صالح أو يتجاوز الحد الأقصى المسموح به (25 ميجابايت).'
          : 'Invalid file size or exceeds the 25 MB limit.'
      );
      return;
    }

    setUploading(true);
    try {
      await uploadSubmissionAttachment(detail.request.id, selectedFile, fileDescription);
      setSelectedFile(null);
      setFileDescription('');
      setSuccessMsg(
        isRtl
          ? 'تم رفع الملف في المسودة بنجاح — لإيصاله إلى مدير الجودة اضغط زر «إرسال الحزمة لمدير الجودة» أدناه.'
          : 'Attachment uploaded to draft — click "Submit Package to Quality Manager" below to deliver it.'
      );
      await loadDetail();
      await onUpdated();
    } catch (err: unknown) {
      setActionError(mapSafeApiError(err, isRtl).message);
    } finally {
      setUploading(false);
    }
  };

  const handleRemoveAttachment = async (attachmentId: string) => {
    if (!detail) return;
    setActionError(null);
    setRemovingId(attachmentId);
    try {
      const updated = await removeSubmissionAttachment(detail.request.id, attachmentId);
      syncFormFromDetail(updated);
      setSuccessMsg(isRtl ? 'تمت إزالة المرفق من المسودة.' : 'Attachment removed from draft.');
      await onUpdated();
    } catch (err: unknown) {
      setActionError(mapSafeApiError(err, isRtl).message);
    } finally {
      setRemovingId(null);
    }
  };

  const handleSaveDraft = async () => {
    if (!detail) return;
    setActionError(null);
    setSuccessMsg(null);
    setSavingDraft(true);
    try {
      const updated = await saveSubmissionDraft(detail.request.id, {
        executiveSummary,
        activitiesCompleted,
        challengesAndRisks,
        correctiveActionsSummary,
        additionalNotes,
        structuredResponses,
        expectedVersionToken: detail.request.versionToken,
      });
      syncFormFromDetail(updated);
      setSuccessMsg(isRtl ? 'تم حفظ المسودة بنجاح.' : 'Draft saved successfully.');
      await onUpdated();
    } catch (err: unknown) {
      setActionError(mapSafeApiError(err, isRtl).message);
    } finally {
      setSavingDraft(false);
    }
  };

  const handleSubmitPackage = async () => {
    if (!detail) return;
    setActionError(null);
    setSuccessMsg(null);

    if (!hasNarrativeContent && draftAttachments.length === 0) {
      setActionError(
        isRtl
          ? 'لا يمكن تقديم حزمة فارغة؛ يُشترط إدخال محتوى التقرير أو إرفاق ملف واحد على الأقل.'
          : 'Cannot submit an empty package; enter report content or attach at least one file.'
      );
      return;
    }

    const missingRequired = (detail.request.requiredReportFields ?? []).filter(
      (f) => !(structuredResponses[f] ?? '').trim()
    );
    if (missingRequired.length > 0 && !executiveSummary.trim()) {
      setActionError(
        isRtl
          ? `يرجى استكمال الحقول المطلوبة أو الملخص التنفيذي: ${missingRequired.join('، ')}`
          : `Please complete required fields or executive summary: ${missingRequired.join(', ')}`
      );
      return;
    }

    setSubmitting(true);
    try {
      const idempotencyKey =
        typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
          ? crypto.randomUUID()
          : `hc-sub-${Date.now()}`;

      const updated = await submitSubmissionPackage(detail.request.id, {
        executiveSummary,
        activitiesCompleted,
        challengesAndRisks,
        correctiveActionsSummary,
        additionalNotes,
        structuredResponses,
        expectedVersionToken: detail.request.versionToken,
        idempotencyKey,
      });
      syncFormFromDetail(updated);
      setConfirmSubmit(false);
      setSuccessMsg(
        isResubmission
          ? isRtl
            ? 'تمت إعادة تقديم الحزمة المصححة لمدير الجودة بنجاح.'
            : 'Corrected package resubmitted to Quality Manager.'
          : isRtl
            ? 'تم تقديم الحزمة للمراجعة بنجاح.'
            : 'Submission package submitted for Quality Manager review.'
      );
      await onUpdated();
    } catch (err: unknown) {
      setActionError(mapSafeApiError(err, isRtl).message);
    } finally {
      setSubmitting(false);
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
    } catch (err: unknown) {
      setActionError(mapSafeApiError(err, isRtl).message);
    } finally {
      setDownloadingId(null);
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
                {detail?.request.title || (isRtl ? 'تفاصيل طلب التسليم' : 'Submission Package')}
              </h3>
              {detail && <SubmissionStatusBadge status={detail.request.status} isRtl={isRtl} />}
            </div>
            <p className="text-[11px] text-zu-text-muted mt-0.5">
              {isRtl
                ? `بوابة ${detail?.request.unitNameAr || detail?.request.unitCode || 'الجهة'} — إعداد وتقديم التقارير والملفات الداعمة`
                : `${detail?.request.unitNameEn || detail?.request.unitCode || 'Entity'} Portal — Prepare & Submit Report Package`}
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
              {isRtl ? 'جاري تحميل بيانات طلب التسليم...' : 'Loading submission details...'}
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

          {detail && (
            <>
              <div className="rounded-xl border border-zu-border bg-zu-subtle/30 p-4 space-y-2">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="font-bold text-zu-text">{detail.request.title}</div>
                  {detail.request.dueDate && (
                    <span className="text-[11px] text-amber-800 bg-amber-50 border border-amber-200 px-2 py-0.5 rounded-md font-semibold">
                      {isRtl ? 'الموعد المستهدف:' : 'Due Date:'}{' '}
                      {new Date(detail.request.dueDate).toLocaleDateString()}
                    </span>
                  )}
                </div>
                <p className="text-zu-text-muted leading-relaxed">{detail.request.description}</p>
                {detail.request.requiredEvidenceDescriptions.length > 0 && (
                  <div className="pt-2 border-t border-zu-border/70">
                    <div className="text-[11px] font-bold text-zu-text mb-1">
                      {isRtl ? 'الملفات والمستندات المطلوبة:' : 'Required Supporting Evidence:'}
                    </div>
                    <ul className="list-disc ps-5 space-y-0.5 text-zu-text-muted">
                      {detail.request.requiredEvidenceDescriptions.map((item, idx) => (
                        <li key={idx}>{item}</li>
                      ))}
                    </ul>
                  </div>
                )}
              </div>

              {detail.request.status === 'ReturnedForCorrection' && detail.request.latestReviewComment && (
                <div
                  data-testid="hc-return-comment-banner"
                  className="p-4 rounded-xl bg-rose-50 border border-rose-300 text-rose-900 flex items-start gap-2.5"
                >
                  <RotateCcw className="w-4 h-4 shrink-0 mt-0.5 text-rose-700" />
                  <div>
                    <div className="font-bold text-xs mb-1">
                      {isRtl
                        ? 'تمت إعادة الحزمة من مدير الجودة للتصحيح — الملاحظات المطلوبة:'
                        : 'Returned by Quality Manager for Correction — Required Feedback:'}
                    </div>
                    <p className="leading-relaxed">{detail.request.latestReviewComment}</p>
                  </div>
                </div>
              )}

              {!canEdit && (
                <div
                  data-testid="hc-submission-locked-banner"
                  className="p-3.5 rounded-xl bg-slate-100 border border-slate-300 text-slate-800 flex items-center gap-2.5"
                >
                  <Lock className="w-4 h-4 shrink-0 text-slate-600" />
                  <span>
                    {detail.request.status === 'AcceptedForAuditReview'
                      ? isRtl
                        ? 'تم اعتماد الحزمة لمراجعة التدقيق وهي مقفلة للقراءة فقط. لا يؤثر هذا الاعتماد على إغلاق التدقيق أو اعتماد التقرير الرسمي إلا عبر بوابات الجودة المختصة.'
                        : 'Package accepted for audit review and locked read-only.'
                      : isRtl
                        ? 'الحزمة مقدمة حالياً لدى مدير الجودة وهي مقفلة عن التعديل حتى اكتمال المراجعة.'
                        : 'Submission is currently submitted to Quality Manager and locked until review completes.'}
                  </span>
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

              {canEdit && (
                <div className="rounded-xl border border-sky-200 bg-white p-4 space-y-4">
                  <div className="flex items-center justify-between border-b border-zu-border pb-2.5">
                    <h4 className="text-xs font-bold text-zu-text">
                      {isResubmission
                        ? isRtl
                          ? 'إعداد النسخة المصححة لإعادة التقديم'
                          : 'Prepare Corrected Revision for Resubmission'
                        : isRtl
                          ? 'إعداد مسودة التقرير والمرفقات'
                          : 'Prepare Draft Report & Attachments'}
                    </h4>
                    <span className="text-[11px] text-zu-text-muted">
                      {isRtl
                        ? `الإصدار النشط #${activeDraft?.revisionNumber ?? detail.request.latestRevisionNumber + 1}`
                        : `Active Draft Rev #${activeDraft?.revisionNumber ?? detail.request.latestRevisionNumber + 1}`}
                    </span>
                  </div>

                  {detail.request.requiredReportFields.length > 0 && (
                    <div className="space-y-3 bg-sky-50/40 p-3 rounded-lg border border-sky-100">
                      <div className="text-[11px] font-bold text-sky-900">
                        {isRtl ? 'حقول التقرير المطلوبة' : 'Required Report Fields'}
                      </div>
                      {detail.request.requiredReportFields.map((field) => (
                        <div key={field}>
                          <label className="block text-[11px] font-semibold text-zu-text mb-1">
                            {field}
                          </label>
                          <textarea
                            rows={2}
                            value={structuredResponses[field] ?? ''}
                            onChange={(e) =>
                              setStructuredResponses((prev) => ({ ...prev, [field]: e.target.value }))
                            }
                            className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500/30"
                          />
                        </div>
                      ))}
                    </div>
                  )}

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                    <div>
                      <label className="block text-[11px] font-semibold text-zu-text mb-1">
                        {isRtl ? 'الملخص التنفيذي' : 'Executive Summary'}
                      </label>
                      <textarea
                        data-testid="hc-executive-summary-input"
                        rows={3}
                        value={executiveSummary}
                        onChange={(e) => setExecutiveSummary(e.target.value)}
                        placeholder={
                          isRtl
                            ? `أدخل ملخص التقرير التنفيذي لـ ${detail?.request.unitNameAr || 'الجهة'}...`
                            : `Enter ${detail?.request.unitNameEn || 'entity'} executive summary...`
                        }
                        className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500/30"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-zu-text mb-1">
                        {isRtl ? 'الأنشطة والإجراءات المنفذة' : 'Activities Completed'}
                      </label>
                      <textarea
                        rows={3}
                        value={activitiesCompleted}
                        onChange={(e) => setActivitiesCompleted(e.target.value)}
                        className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500/30"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-zu-text mb-1">
                        {isRtl ? 'التحديات والمخاطر' : 'Challenges & Risks'}
                      </label>
                      <textarea
                        rows={2}
                        value={challengesAndRisks}
                        onChange={(e) => setChallengesAndRisks(e.target.value)}
                        className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500/30"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-zu-text mb-1">
                        {isRtl ? 'الإجراءات التصحيحية المنفذة' : 'Corrective Actions Summary'}
                      </label>
                      <textarea
                        rows={2}
                        value={correctiveActionsSummary}
                        onChange={(e) => setCorrectiveActionsSummary(e.target.value)}
                        className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500/30"
                      />
                    </div>
                  </div>

                  <div>
                    <label className="block text-[11px] font-semibold text-zu-text mb-1">
                      {isRtl ? 'ملاحظات إضافية' : 'Additional Notes'}
                    </label>
                    <textarea
                      rows={2}
                      value={additionalNotes}
                      onChange={(e) => setAdditionalNotes(e.target.value)}
                      className="w-full rounded-lg border border-zu-border px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500/30"
                    />
                  </div>

                  <div className="rounded-lg border border-dashed border-sky-300 bg-sky-50/30 p-3.5 space-y-3">
                    <div className="flex items-center gap-2 font-bold text-xs text-zu-text">
                      <FileUp className="w-4 h-4 text-sky-700" />
                      <span>
                        {isRtl ? 'المرفقات الداعمة (تُحفظ أولاً بحالة بانتظار الفحص الأمني)' : 'Supporting Attachments (Stored as PendingScan)'}
                      </span>
                    </div>

                    <div className="flex flex-wrap items-center gap-2">
                      <input
                        data-testid="hc-attachment-file-input"
                        type="file"
                        accept=".pdf,.docx,.xlsx,.png,.jpg,.jpeg"
                        onChange={(e) => setSelectedFile(e.target.files?.[0] ?? null)}
                        className="text-xs file:me-3 file:py-1.5 file:px-3 file:rounded-lg file:border-0 file:bg-sky-700 file:text-white file:text-xs file:font-semibold hover:file:bg-sky-800"
                      />
                      <input
                        type="text"
                        value={fileDescription}
                        onChange={(e) => setFileDescription(e.target.value)}
                        placeholder={isRtl ? 'وصف مختصر للملف (اختياري)' : 'Short file description (optional)'}
                        className="flex-1 min-w-[180px] rounded-lg border border-zu-border px-3 py-1.5 text-xs bg-white"
                      />
                      <button
                        type="button"
                        data-testid="hc-upload-attachment-btn"
                        onClick={handleUploadFile}
                        disabled={!selectedFile || uploading}
                        className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-sky-700 hover:bg-sky-800 text-white text-xs font-semibold disabled:opacity-50"
                      >
                        <Upload className="w-3.5 h-3.5" />
                        {uploading ? (isRtl ? 'جاري الرفع...' : 'Uploading...') : isRtl ? 'رفع المرفق' : 'Upload File'}
                      </button>
                    </div>

                    {draftAttachments.length > 0 && (
                      <div className="space-y-1.5">
                        {draftAttachments.map((att) => (
                          <div
                            key={att.id}
                            className="flex items-center justify-between gap-2 px-3 py-2 rounded-lg bg-white border border-zu-border"
                          >
                            <div className="min-w-0 truncate">
                              <span className="font-semibold text-zu-text">{att.sanitizedFileName}</span>
                              {att.description && (
                                <span className="text-zu-text-muted ms-2">({att.description})</span>
                              )}
                            </div>
                            <button
                              type="button"
                              onClick={() => handleRemoveAttachment(att.id)}
                              disabled={removingId === att.id}
                              className="inline-flex items-center gap-1 text-red-700 hover:text-red-900 text-[11px] font-semibold disabled:opacity-50 shrink-0"
                            >
                              <Trash2 className="w-3.5 h-3.5" />
                              {removingId === att.id ? (isRtl ? 'جاري الحذف...' : 'Removing...') : isRtl ? 'إزالة' : 'Remove'}
                            </button>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>

                  {confirmSubmit ? (
                    <div className="p-3.5 rounded-xl bg-amber-50 border border-amber-300 flex flex-wrap items-center justify-between gap-3">
                      <div className="text-xs text-amber-950 font-semibold">
                        {isRtl
                          ? 'تأكيد الإرسال: بعد التقديم ستُقفل لقطة هذا الإصدار وتُحال لمدير الجودة ولن يمكن تعديلها إلا إذا أعيدت للتصحيح.'
                          : 'Confirm Submission: Once submitted, this revision snapshot is locked and routed to the Quality Manager.'}
                      </div>
                      <div className="flex items-center gap-2">
                        <button
                          type="button"
                          onClick={() => setConfirmSubmit(false)}
                          disabled={submitting}
                          className="px-3 py-1.5 rounded-lg border border-zu-border bg-white text-xs font-semibold"
                        >
                          {isRtl ? 'تراجع' : 'Cancel'}
                        </button>
                        <button
                          type="button"
                          data-testid="hc-confirm-submit-btn"
                          onClick={handleSubmitPackage}
                          disabled={submitting}
                          className="inline-flex items-center gap-1.5 px-4 py-1.5 rounded-lg bg-emerald-700 hover:bg-emerald-800 text-white text-xs font-bold disabled:opacity-50"
                        >
                          <Send className="w-3.5 h-3.5" />
                          {submitting
                            ? isRtl
                              ? 'جاري التقديم...'
                              : 'Submitting...'
                            : isResubmission
                              ? isRtl
                                ? 'تأكيد إعادة التقديم'
                                : 'Confirm Resubmit'
                              : isRtl
                                ? 'تأكيد التقديم النهائي'
                                : 'Confirm Submit'}
                        </button>
                      </div>
                    </div>
                  ) : (
                    <div className="flex flex-wrap items-center justify-end gap-2 pt-2 border-t border-zu-border">
                      <button
                        type="button"
                        data-testid="hc-save-draft-btn"
                        onClick={handleSaveDraft}
                        disabled={savingDraft || submitting}
                        className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-zu-text text-xs font-semibold disabled:opacity-50"
                      >
                        <Save className="w-3.5 h-3.5" />
                        {savingDraft ? (isRtl ? 'جاري الحفظ...' : 'Saving...') : isRtl ? 'حفظ كمسودة' : 'Save Draft'}
                      </button>
                      <button
                        type="button"
                        data-testid="hc-open-submit-confirm-btn"
                        onClick={() => setConfirmSubmit(true)}
                        disabled={savingDraft || submitting}
                        className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-sky-700 hover:bg-sky-800 text-white text-xs font-bold disabled:opacity-50"
                      >
                        <Send className="w-3.5 h-3.5" />
                        {isResubmission
                          ? isRtl
                            ? 'إعادة التقديم لمدير الجودة'
                            : 'Resubmit Package'
                          : isRtl
                            ? 'تقديم الحزمة لمدير الجودة'
                            : 'Submit Package'}
                      </button>
                    </div>
                  )}
                </div>
              )}

              <SubmissionRevisionTimeline
                requestId={detail.request.id}
                requestStatus={detail.request.status}
                revisions={detail.revisions}
                events={detail.events}
                isRtl={isRtl}
                downloadingAttachmentId={downloadingId}
                onDownloadAttachment={handleDownloadAttachment}
              />
            </>
          )}
        </div>
      </div>
    </div>
  );
};

