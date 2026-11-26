import React from 'react';
import { AlertCircle, CheckCircle2, Lock, RefreshCw } from 'lucide-react';
import type { DomainLoadStatus } from '../registry/entityWorkspaceTypes';

interface DomainStatusBannerProps {
  status: DomainLoadStatus;
  isRtl: boolean;
  onRetry?: () => void;
  emptyTextAr?: string;
  emptyTextEn?: string;
  unsupportedTextAr?: string;
  unsupportedTextEn?: string;
}

export const DomainStatusBanner: React.FC<DomainStatusBannerProps> = ({
  status,
  isRtl,
  onRetry,
  emptyTextAr = 'لا توجد سجلات لهذه الجهة حالياً.',
  emptyTextEn = 'No records are currently available for this entity.',
  unsupportedTextAr = 'هذا القسم غير مفعّل لصلاحيات الحساب الحالي.',
  unsupportedTextEn = 'This capability is not enabled for the current account scope.'
}) => {
  if (status === 'loading' || status === 'idle') {
    return (
      <div
        data-testid="domain-state-loading"
        className="p-6 rounded-xl bg-slate-50 border border-slate-200 text-center text-xs text-slate-500"
      >
        {isRtl ? 'جاري تحميل البيانات من الخادم...' : 'Loading data from server...'}
      </div>
    );
  }

  if (status === 'forbidden') {
    return (
      <div
        data-testid="domain-state-forbidden"
        className="p-4 rounded-xl bg-amber-50 border border-amber-200 text-amber-900 text-xs flex items-center gap-2.5"
      >
        <Lock className="w-4 h-4 shrink-0" />
        <span>
          {isRtl
            ? 'لا تملك الصلاحية للوصول إلى هذه البيانات.'
            : 'You are not authorized to access this data.'}
        </span>
      </div>
    );
  }

  if (status === 'error') {
    return (
      <div
        data-testid="domain-state-error"
        className="p-4 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center justify-between gap-3"
      >
        <span className="flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0" />
          <span>
            {isRtl
              ? 'تعذر تحميل البيانات من الخادم. يرجى المحاولة مرة أخرى.'
              : 'Unable to load data from the server. Please retry.'}
          </span>
        </span>
        {onRetry && (
          <button
            type="button"
            data-testid="domain-retry-btn"
            onClick={onRetry}
            className="px-3 py-1 rounded bg-white border border-rose-200 font-semibold inline-flex items-center gap-1"
          >
            <RefreshCw className="w-3 h-3" />
            <span>{isRtl ? 'إعادة المحاولة' : 'Retry'}</span>
          </button>
        )}
      </div>
    );
  }

  if (status === 'unsupported') {
    return (
      <div
        data-testid="domain-state-unsupported"
        className="p-6 rounded-xl bg-white border border-slate-200 text-xs text-slate-600"
      >
        {isRtl ? unsupportedTextAr : unsupportedTextEn}
      </div>
    );
  }

  return (
    <div
      data-testid="domain-state-empty"
      className="p-6 rounded-xl bg-slate-50 border border-dashed border-slate-300 text-center text-xs text-slate-500 flex flex-col items-center gap-1.5"
    >
      <CheckCircle2 className="w-5 h-5 text-slate-400" />
      <span>{isRtl ? emptyTextAr : emptyTextEn}</span>
    </div>
  );
};
