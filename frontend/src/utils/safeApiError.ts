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
  errorCode?: string;
}

interface BilingualErrorEntry {
  category: SafeErrorCategory;
  ar: string;
  en: string;
}

/**
 * Strict allowlist of recognized backend error codes (from SubmissionErrorCodes and EvidenceErrorCodes).
 * Unknown error codes and raw server messages are NEVER rendered to users.
 */
const ALLOWLISTED_ERROR_CODES: Record<string, BilingualErrorEntry> = {
  // SubmissionErrorCodes
  SUBMISSION_FORBIDDEN_ROLE: {
    category: 'forbidden',
    ar: 'لا تملك الصلاحية لتنفيذ هذا الإجراء.',
    en: 'You are not authorized to perform this action.',
  },
  SUBMISSION_FORBIDDEN_UNIT_ACCESS: {
    category: 'forbidden',
    ar: 'لا تملك صلاحية الوصول إلى بيانات هذه الجهة.',
    en: 'You are not authorized to access this organizational unit.',
  },
  SUBMISSION_REQUEST_NOT_FOUND: {
    category: 'not_found',
    ar: 'طلب التسليم المطلوب غير موجود أو لم يعد متاحاً.',
    en: 'The requested submission was not found.',
  },
  SUBMISSION_REVISION_NOT_FOUND: {
    category: 'not_found',
    ar: 'إصدار التسليم المطلوب غير موجود.',
    en: 'The requested submission revision was not found.',
  },
  SUBMISSION_ATTACHMENT_NOT_FOUND: {
    category: 'not_found',
    ar: 'المرفق المطلوب غير موجود أو تم حذفه.',
    en: 'The requested attachment was not found.',
  },
  SUBMISSION_AUDIT_NOT_FOUND: {
    category: 'not_found',
    ar: 'عملية التدقيق المرتبطة غير موجودة.',
    en: 'The associated audit record was not found.',
  },
  SUBMISSION_FILE_NOT_FOUND: {
    category: 'not_found',
    ar: 'ملف المرفق غير متاح حالياً.',
    en: 'The attachment file is currently unavailable.',
  },
  SUBMISSION_UNIT_NOT_HEALTH_CENTER: {
    category: 'validation',
    ar: 'الجهة المحددة غير مؤهلة لهذا المسار من التسليمات.',
    en: 'The selected organizational unit is not eligible for this submission workflow.',
  },
  SUBMISSION_VALIDATION_FAILED: {
    category: 'validation',
    ar: 'البيانات المدخلة غير مكتملة أو غير صالحة.',
    en: 'The submitted data is incomplete or invalid.',
  },
  SUBMISSION_RETURN_COMMENT_REQUIRED: {
    category: 'validation',
    ar: 'يجب إدخال ملاحظات واضحة قبل إعادة الحزمة للتصحيح.',
    en: 'A clear review comment is required before returning the package for correction.',
  },
  SUBMISSION_EMPTY_PACKAGE: {
    category: 'validation',
    ar: 'يرجى إدخال الملخص التنفيذي أو إرفاق ملف واحد على الأقل قبل الإرسال.',
    en: 'Please provide an executive summary or attach at least one file before submitting.',
  },
  SUBMISSION_AUDIT_CLOSED: {
    category: 'conflict',
    ar: 'عملية التدقيق مغلقة ولا يمكن تعديل تسليماتها.',
    en: 'The associated audit is closed and no longer accepts submission changes.',
  },
  SUBMISSION_INVALID_STATE_TRANSITION: {
    category: 'conflict',
    ar: 'حالة الطلب الحالية لا تسمح بتنفيذ هذا الإجراء. يرجى تحديث البيانات والمحاولة مرة أخرى.',
    en: 'The current submission state does not allow this action. Please refresh and try again.',
  },
  SUBMISSION_REVISION_IMMUTABLE: {
    category: 'conflict',
    ar: 'تم إرسال هذا الإصدار مسبقاً ولا يمكن تعديله أو حذف مرفقاته.',
    en: 'This revision has already been submitted and cannot be modified.',
  },
  SUBMISSION_CONCURRENCY_CONFLICT: {
    category: 'conflict',
    ar: 'تم تحديث السجل من جلسة أخرى. يرجى تحديث البيانات والمحاولة مرة أخرى.',
    en: 'The record was modified concurrently. Please refresh and try again.',
  },
  SUBMISSION_IDEMPOTENCY_CONFLICT: {
    category: 'conflict',
    ar: 'تم رصد طلب مكرر متعارض. يرجى تحديث البيانات والتحقق من الحالة.',
    en: 'A conflicting duplicate request was detected. Please refresh and check the current state.',
  },
  SUBMISSION_ATTACHMENT_SCAN_REQUIRED: {
    category: 'conflict',
    ar: 'يجب اجتياز الفحص الأمني للمرفق قبل الترحيل إلى الأدلة الرسمية.',
    en: 'The attachment must pass security scanning before promotion to official evidence.',
  },
  SUBMISSION_ATTACHMENT_ALREADY_PROMOTED: {
    category: 'conflict',
    ar: 'تم ترحيل هذا المرفق مسبقاً إلى مستودع الأدلة الرسمي.',
    en: 'This attachment has already been promoted to the official evidence repository.',
  },
  SUBMISSION_ATTACHMENT_NOT_PROMOTABLE: {
    category: 'conflict',
    ar: 'لا يمكن ترحيل هذا المرفق في حالته الحالية.',
    en: 'This attachment cannot be promoted in its current state.',
  },
  SUBMISSION_STORAGE_WRITE_FAILED: {
    category: 'server',
    ar: 'تعذر حفظ البيانات على الخادم. يرجى المحاولة مرة أخرى.',
    en: 'Unable to save data on the server. Please retry.',
  },

  // EvidenceErrorCodes (attachment validation)
  EVIDENCE_FILE_EMPTY: {
    category: 'validation',
    ar: 'الملف المرفق فارغ. يرجى اختيار ملف صالح.',
    en: 'The selected file is empty. Please choose a valid file.',
  },
  EVIDENCE_FILE_SIZE_EXCEEDED: {
    category: 'rate_or_size',
    ar: 'حجم الملف يتجاوز الحد الأقصى المسموح به.',
    en: 'The file size exceeds the allowed limit.',
  },
  EVIDENCE_EXTENSION_NOT_ALLOWED: {
    category: 'validation',
    ar: 'امتداد الملف غير مسموح به.',
    en: 'This file extension is not allowed.',
  },
  EVIDENCE_DOUBLE_EXTENSION_NOT_ALLOWED: {
    category: 'validation',
    ar: 'الملفات ذات الامتدادات المزدوجة غير مسموح بها.',
    en: 'Files with double extensions are not allowed.',
  },
  EVIDENCE_INVALID_FILE_SIGNATURE: {
    category: 'validation',
    ar: 'تنسيق الملف الفعلي لا يطابق الامتداد المحدد.',
    en: 'The file content signature does not match its extension.',
  },
  EVIDENCE_MACRO_ENABLED_NOT_ALLOWED: {
    category: 'validation',
    ar: 'الملفات التي تحتوي على وحدات ماكرو غير مسموح بها.',
    en: 'Macro-enabled files are not allowed.',
  },
  EVIDENCE_EMBEDDED_EXECUTABLE_NOT_ALLOWED: {
    category: 'validation',
    ar: 'الملفات التي تحتوي على محتوى تنفيذي مدمج غير مسموح بها.',
    en: 'Files containing embedded executables are not allowed.',
  },
  EVIDENCE_MALICIOUS_ACTIVE_CONTENT: {
    category: 'validation',
    ar: 'تم رفض الملف لاحتوائه على محتوى نشط غير آمن.',
    en: 'The file was rejected because it contains unsafe active content.',
  },
};

function normalizeErrorCode(err: unknown): string | undefined {
  const candidate = (err as { errorCode?: unknown; code?: unknown })?.errorCode
    ?? (err as { code?: unknown })?.code;
  if (typeof candidate !== 'string') return undefined;
  const trimmed = candidate.trim().toUpperCase();
  return trimmed || undefined;
}

export function mapSafeApiError(err: unknown, isRtl: boolean): SafeErrorResult {
  const status = (err as { status?: unknown })?.status;
  const errorCode = normalizeErrorCode(err);

  if (errorCode && Object.prototype.hasOwnProperty.call(ALLOWLISTED_ERROR_CODES, errorCode)) {
    const entry = ALLOWLISTED_ERROR_CODES[errorCode];
    return {
      category: entry.category,
      errorCode,
      message: isRtl ? entry.ar : entry.en,
    };
  }

  if (status === 401) {
    return {
      category: 'auth',
      errorCode,
      message: isRtl
        ? 'انتهت جلسة العمل أو يلزم التحقق من الهوية. يرجى تسجيل الدخول مرة أخرى.'
        : 'Authentication required. Please sign in again.',
    };
  }

  if (status === 403) {
    return {
      category: 'forbidden',
      errorCode,
      message: isRtl
        ? 'لا تملك الصلاحية لتنفيذ هذا الإجراء.'
        : 'You are not authorized to perform this action.',
    };
  }

  if (status === 404) {
    return {
      category: 'not_found',
      errorCode,
      message: isRtl
        ? 'السجل المطلوب غير موجود أو لم يعد متاحاً.'
        : 'The requested record was not found.',
    };
  }

  if (status === 400 || status === 422) {
    return {
      category: 'validation',
      errorCode,
      message: isRtl
        ? 'البيانات المدخلة غير مكتملة أو غير صالحة.'
        : 'The submitted data is incomplete or invalid.',
    };
  }

  if (status === 409) {
    return {
      category: 'conflict',
      errorCode,
      message: isRtl
        ? 'تعارض في حالة السجل أو رقم الإصدار. يرجى تحديث البيانات والمحاولة مرة أخرى.'
        : 'A state or version conflict occurred. Please refresh and try again.',
    };
  }

  if (status === 413 || status === 429) {
    return {
      category: 'rate_or_size',
      errorCode,
      message: isRtl
        ? 'تم تجاوز الحد المسموح به لحجم الطلب أو معدل الطلبات.'
        : 'The request exceeded the allowed size or rate limit.',
    };
  }

  if (typeof status === 'number' && status >= 500) {
    return {
      category: 'server',
      errorCode,
      message: isRtl
        ? 'تعذر تحميل البيانات من الخادم. يرجى المحاولة مرة أخرى.'
        : 'Unable to load data from the server. Please retry.',
    };
  }

  const rawMessage = err instanceof Error ? err.message : undefined;
  if (
    err instanceof TypeError ||
    (typeof rawMessage === 'string' && /network|fetch|timeout|econnrefused|aborted/i.test(rawMessage))
  ) {
    return {
      category: 'network',
      errorCode,
      message: isRtl
        ? 'الخدمة غير متاحة حالياً. يرجى المحاولة لاحقاً.'
        : 'The service is currently unavailable. Please try again later.',
    };
  }

  return {
    category: 'unknown',
    errorCode,
    message: isRtl
      ? 'تعذر إتمام الطلب في الوقت الحالي. يرجى المحاولة مرة أخرى.'
      : 'Unable to complete the request right now. Please try again.',
  };
}
