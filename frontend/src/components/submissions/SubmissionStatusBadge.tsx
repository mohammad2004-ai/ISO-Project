import React from 'react';
import {
  CheckCircle2,
  Clock,
  FileEdit,
  Send,
  SearchCheck,
  RotateCcw,
  RefreshCw,
  ShieldCheck,
  ShieldAlert,
  ShieldQuestion,
} from 'lucide-react';

interface StatusBadgeProps {
  status: string;
  isRtl: boolean;
}

const SUBMISSION_STATUS_CONFIG: Record<
  string,
  { ar: string; en: string; classes: string; Icon: React.FC<{ className?: string }> }
> = {
  Requested: {
    ar: 'مطلوب من المركز',
    en: 'Requested',
    classes: 'bg-sky-50 text-sky-800 border-sky-200',
    Icon: Clock,
  },
  DraftInProgress: {
    ar: 'مسودة قيد الإعداد',
    en: 'Draft in Progress',
    classes: 'bg-slate-100 text-slate-700 border-slate-300',
    Icon: FileEdit,
  },
  Submitted: {
    ar: 'مقدّم للمراجعة',
    en: 'Submitted',
    classes: 'bg-indigo-50 text-indigo-800 border-indigo-200',
    Icon: Send,
  },
  UnderReview: {
    ar: 'قيد مراجعة الجودة',
    en: 'Under Review',
    classes: 'bg-amber-50 text-amber-800 border-amber-200',
    Icon: SearchCheck,
  },
  ReturnedForCorrection: {
    ar: 'معاد للتصحيح',
    en: 'Returned for Correction',
    classes: 'bg-rose-50 text-rose-800 border-rose-200',
    Icon: RotateCcw,
  },
  Resubmitted: {
    ar: 'معاد تقديمه',
    en: 'Resubmitted',
    classes: 'bg-violet-50 text-violet-800 border-violet-200',
    Icon: RefreshCw,
  },
  AcceptedForAuditReview: {
    ar: 'معتمد لمراجعة التدقيق',
    en: 'Accepted for Audit Review',
    classes: 'bg-emerald-50 text-emerald-800 border-emerald-200',
    Icon: CheckCircle2,
  },
};

export const SubmissionStatusBadge: React.FC<StatusBadgeProps> = ({ status, isRtl }) => {
  const cfg = SUBMISSION_STATUS_CONFIG[status] ?? {
    ar: status,
    en: status,
    classes: 'bg-slate-100 text-slate-700 border-slate-300',
    Icon: Clock,
  };
  const Icon = cfg.Icon;
  return (
    <span
      className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11px] font-semibold border ${cfg.classes}`}
      data-testid={`submission-status-badge-${status}`}
    >
      <Icon className="w-3.5 h-3.5 shrink-0" />
      <span>{isRtl ? cfg.ar : cfg.en}</span>
    </span>
  );
};

const SCAN_STATUS_CONFIG: Record<
  string,
  { ar: string; en: string; classes: string; Icon: React.FC<{ className?: string }> }
> = {
  PendingScan: {
    ar: 'بانتظار الفحص الأمني',
    en: 'Pending Scan',
    classes: 'bg-amber-50 text-amber-800 border-amber-200',
    Icon: ShieldQuestion,
  },
  Passed: {
    ar: 'اجتاز الفحص الأمني',
    en: 'Scan Passed',
    classes: 'bg-emerald-50 text-emerald-800 border-emerald-200',
    Icon: ShieldCheck,
  },
  Failed: {
    ar: 'فشل الفحص الأمني',
    en: 'Scan Failed',
    classes: 'bg-red-50 text-red-800 border-red-200',
    Icon: ShieldAlert,
  },
  Quarantined: {
    ar: 'محجور أمنياً',
    en: 'Quarantined',
    classes: 'bg-red-100 text-red-900 border-red-300',
    Icon: ShieldAlert,
  },
};

export const AttachmentScanBadge: React.FC<StatusBadgeProps> = ({ status, isRtl }) => {
  const cfg = SCAN_STATUS_CONFIG[status] ?? SCAN_STATUS_CONFIG.PendingScan;
  const Icon = cfg.Icon;
  return (
    <span
      className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold border ${cfg.classes}`}
    >
      <Icon className="w-3 h-3 shrink-0" />
      <span>{isRtl ? cfg.ar : cfg.en}</span>
    </span>
  );
};

const EVENT_LABELS: Record<string, { ar: string; en: string }> = {
  RequestCreated: { ar: 'إنشاء طلب تسليم', en: 'Request Created' },
  DraftSaved: { ar: 'حفظ مسودة', en: 'Draft Saved' },
  AttachmentUploaded: { ar: 'رفع مرفق', en: 'Attachment Uploaded' },
  AttachmentRemoved: { ar: 'إزالة مرفق', en: 'Attachment Removed' },
  AttachmentSecurityScanned: { ar: 'نتيجة الفحص الأمني للمرفق', en: 'Attachment Security Scanned' },
  Submitted: { ar: 'تقديم الحزمة للمراجعة', en: 'Package Submitted' },
  ReviewStarted: { ar: 'بدء مراجعة مدير الجودة', en: 'QM Review Started' },
  ReturnedForCorrection: { ar: 'إعادة الحزمة للتصحيح', en: 'Returned for Correction' },
  Resubmitted: { ar: 'إعادة تقديم الحزمة المصححة', en: 'Resubmitted Package' },
  AcceptedForAuditReview: { ar: 'اعتماد الحزمة لمراجعة التدقيق', en: 'Accepted for Audit Review' },
  PromotedToEvidence: { ar: 'ترحيل مرفق إلى مستودع الأدلة', en: 'Promoted to Official Evidence' },
};

export function formatSubmissionEventLabel(eventType: string, isRtl: boolean): string {
  const entry = EVENT_LABELS[eventType];
  if (!entry) return eventType;
  return isRtl ? entry.ar : entry.en;
}

