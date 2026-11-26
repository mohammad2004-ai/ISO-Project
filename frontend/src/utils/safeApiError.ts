export type SafeErrorCategory =
  | 'auth'
  | 'forbidden'
  | 'not_found'
  | 'validation'
  | 'conflict'
  | 'rate_or_size'
  | 'server'
  | 'network'
  | 'unknown';

export interface SafeErrorResult {
  category: SafeErrorCategory;
  message: string;
}

const UNSAFE_DIAGNOSTIC_PATTERNS = [
  /at\s+[A-Za-z0-9_.]+\s*\(/i,
  /Exception\b/i,
  /StackTrace/i,
  /SQLite|PostgreSQL|Npgsql|SQL\s+error|syntax\s+error/i,
  /[A-Za-z]:\\|\/var\/|\/tmp\/|\/home\/|appsettings/i,
  /Bearer\s+[A-Za-z0-9\-_.]+/i,
  /System\.\w+/i
];

function isSafeBusinessMessage(raw: unknown): raw is string {
  if (typeof raw !== 'string') return false;
  const trimmed = raw.trim();
  if (!trimmed || trimmed.length > 260) return false;
  if (/^Failed to .+: HTTP \d{3}$/i.test(trimmed)) return false;
  return !UNSAFE_DIAGNOSTIC_PATTERNS.some((pattern) => pattern.test(trimmed));
}

export function mapSafeApiError(err: unknown, isRtl: boolean): SafeErrorResult {
  const status = (err as { status?: number })?.status;
  const rawMessage = err instanceof Error ? err.message : undefined;

  if (status === 401) {
    return {
      category: 'auth',
      message: isRtl
        ? 'انتهت جلسة العمل أو يلزم التحقق من الهوية. يرجى تسجيل الدخول مرة أخرى.'
        : 'Authentication required. Please sign in again.'
    };
  }

  if (status === 403) {
    return {
      category: 'forbidden',
      message: isRtl
        ? 'لا تملك الصلاحية لتنفيذ هذا الإجراء.'
        : 'You are not authorized to perform this action.'
    };
  }

  if (status === 404) {
    return {
      category: 'not_found',
      message: isRtl
        ? 'السجل المطلوب غير موجود أو لم يعد متاحاً.'
        : 'The requested record was not found.'
    };
  }

  if (status === 400 || status === 422) {
    return {
      category: 'validation',
      message: isSafeBusinessMessage(rawMessage)
        ? rawMessage
        : isRtl
          ? 'البيانات المدخلة غير مكتملة أو غير صالحة.'
          : 'The submitted data is incomplete or invalid.'
    };
  }

  if (status === 409) {
    return {
      category: 'conflict',
      message: isSafeBusinessMessage(rawMessage)
        ? rawMessage
        : isRtl
          ? 'تعارض في حالة السجل أو رقم الإصدار. يرجى تحديث البيانات والمحاولة مرة أخرى.'
          : 'A state or version conflict occurred. Please refresh and try again.'
    };
  }

  if (status === 413 || status === 429) {
    return {
      category: 'rate_or_size',
      message: isRtl
        ? 'تم تجاوز الحد المسموح به لحجم الطلب أو معدل الطلبات.'
        : 'The request exceeded the allowed size or rate limit.'
    };
  }

  if (typeof status === 'number' && status >= 500) {
    return {
      category: 'server',
      message: isRtl
        ? 'تعذر تحميل البيانات من الخادم. يرجى المحاولة مرة أخرى.'
        : 'Unable to load data from the server. Please retry.'
    };
  }

  if (
    err instanceof TypeError ||
    (typeof rawMessage === 'string' && /network|fetch|timeout|econnrefused|aborted/i.test(rawMessage))
  ) {
    return {
      category: 'network',
      message: isRtl
        ? 'الخدمة غير متاحة حالياً. يرجى المحاولة لاحقاً.'
        : 'The service is currently unavailable. Please try again later.'
    };
  }

  return {
    category: 'unknown',
    message: isRtl
      ? 'تعذر إتمام العملية حالياً. يرجى المحاولة مرة أخرى.'
      : 'Unable to complete the operation right now. Please retry.'
  };
}
