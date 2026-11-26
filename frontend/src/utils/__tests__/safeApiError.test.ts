import { describe, it, expect } from 'vitest';
import { mapSafeApiError } from '../safeApiError';

function makeApiError(status: number, message: string, errorCode?: string): Error {
  const err = new Error(message) as Error & { status?: number; errorCode?: string };
  err.status = status;
  if (errorCode !== undefined) {
    err.errorCode = errorCode;
  }
  return err;
}

describe('mapSafeApiError strict allowlisted error mapping', () => {
  it('1 & 2. Maps known validation errorCode to authored bilingual Arabic and English messages', () => {
    const err = makeApiError(400, 'raw server message should be ignored', 'SUBMISSION_EMPTY_PACKAGE');
    const ar = mapSafeApiError(err, true);
    const en = mapSafeApiError(err, false);

    expect(ar.category).toBe('validation');
    expect(ar.errorCode).toBe('SUBMISSION_EMPTY_PACKAGE');
    expect(ar.message).toBe('يرجى إدخال الملخص التنفيذي أو إرفاق ملف واحد على الأقل قبل الإرسال.');
    expect(ar.message).not.toContain('raw server message');

    expect(en.category).toBe('validation');
    expect(en.errorCode).toBe('SUBMISSION_EMPTY_PACKAGE');
    expect(en.message).toBe('Please provide an executive summary or attach at least one file before submitting.');
    expect(en.message).not.toContain('raw server message');
  });

  it('3 & 4. Maps unknown 400 and 422 error codes to generic validation fallbacks without raw message', () => {
    const err400 = makeApiError(400, 'Unrecognized internal validation failure', 'UNKNOWN_400_CODE');
    const err422 = makeApiError(422, 'Unrecognized 422 detail from backend', 'UNKNOWN_422_CODE');

    const res400Ar = mapSafeApiError(err400, true);
    const res400En = mapSafeApiError(err400, false);
    const res422Ar = mapSafeApiError(err422, true);
    const res422En = mapSafeApiError(err422, false);

    expect(res400Ar).toEqual({
      category: 'validation',
      errorCode: 'UNKNOWN_400_CODE',
      message: 'البيانات المدخلة غير مكتملة أو غير صالحة.',
    });
    expect(res400En).toEqual({
      category: 'validation',
      errorCode: 'UNKNOWN_400_CODE',
      message: 'The submitted data is incomplete or invalid.',
    });
    expect(res422Ar.category).toBe('validation');
    expect(res422Ar.message).toBe('البيانات المدخلة غير مكتملة أو غير صالحة.');
    expect(res422En.category).toBe('validation');
    expect(res422En.message).toBe('The submitted data is incomplete or invalid.');
  });

  it('5. Maps known 409 conflict code to authored safe conflict message', () => {
    const err = makeApiError(409, 'VersionToken mismatch for row 99', 'SUBMISSION_CONCURRENCY_CONFLICT');
    const ar = mapSafeApiError(err, true);
    const en = mapSafeApiError(err, false);

    expect(ar.category).toBe('conflict');
    expect(ar.message).toBe('تم تحديث السجل من جلسة أخرى. يرجى تحديث البيانات والمحاولة مرة أخرى.');
    expect(en.category).toBe('conflict');
    expect(en.message).toBe('The record was modified concurrently. Please refresh and try again.');
  });

  it('6. Maps unknown 409 error code to generic conflict fallback', () => {
    const err = makeApiError(409, 'Some internal lock contention text', 'UNLISTED_CONFLICT');
    const ar = mapSafeApiError(err, true);
    const en = mapSafeApiError(err, false);

    expect(ar.category).toBe('conflict');
    expect(ar.message).toBe('تعارض في حالة السجل أو رقم الإصدار. يرجى تحديث البيانات والمحاولة مرة أخرى.');
    expect(en.category).toBe('conflict');
    expect(en.message).toBe('A state or version conflict occurred. Please refresh and try again.');
  });

  it('7, 8, 9 & 10. Never leaks hostile backend messages, stack traces, SQL, paths, tokens, or unfamiliar text', () => {
    const hostileMessages = [
      'System.NullReferenceException at SubmissionService.cs:402',
      'SQLite IO error at /var/data/private',
      'Npgsql.PostgresException: password=super-secret-value',
      'Bearer fake-token',
      'Internal storage path: /home/server/data',
      'An unfamiliar internal message that passes the old pattern filter',
    ];

    for (const status of [400, 422, 409, 500, 503]) {
      for (const hostile of hostileMessages) {
        for (const isRtl of [true, false]) {
          const res = mapSafeApiError(makeApiError(status, hostile, 'UNLISTED_CODE'), isRtl);
          expect(res.message).not.toContain(hostile);
          expect(res.message).not.toMatch(/NullReferenceException|SQLite|Npgsql|Bearer|\/var\/|\/home\/|unfamiliar/i);
        }
      }
    }
  });

  it('11. Maps network failures and TypeError to safe bilingual network message', () => {
    const typeErr = new TypeError('Failed to fetch');
    const timeoutErr = new Error('Network timeout while connecting');

    expect(mapSafeApiError(typeErr, true)).toEqual({
      category: 'network',
      errorCode: undefined,
      message: 'الخدمة غير متاحة حالياً. يرجى المحاولة لاحقاً.',
    });
    expect(mapSafeApiError(timeoutErr, false)).toEqual({
      category: 'network',
      errorCode: undefined,
      message: 'The service is currently unavailable. Please try again later.',
    });
  });

  it('13. Maps 401, 403, 404, and 413/429 to authored Arabic and English messages', () => {
    expect(mapSafeApiError(makeApiError(401, 'JWT expired'), true).category).toBe('auth');
    expect(mapSafeApiError(makeApiError(401, 'JWT expired'), false).message).toBe(
      'Authentication required. Please sign in again.'
    );

    expect(mapSafeApiError(makeApiError(403, 'Policy denied'), true).category).toBe('forbidden');
    expect(mapSafeApiError(makeApiError(403, 'Policy denied'), false).message).toBe(
      'You are not authorized to perform this action.'
    );

    expect(mapSafeApiError(makeApiError(404, 'Row 42 missing'), true).category).toBe('not_found');
    expect(mapSafeApiError(makeApiError(404, 'Row 42 missing'), false).message).toBe(
      'The requested record was not found.'
    );

    expect(mapSafeApiError(makeApiError(413, 'Payload too large'), true).category).toBe('rate_or_size');
  });
});
