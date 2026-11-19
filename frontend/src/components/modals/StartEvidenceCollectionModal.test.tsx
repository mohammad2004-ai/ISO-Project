import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { StartEvidenceCollectionModal } from './StartEvidenceCollectionModal';
import type { AuditItem, AuditDetail } from '../../types/api';
import * as api from '../../services/api';

vi.mock('../../services/api', () => ({
  transitionAudit: vi.fn(),
}));

describe('StartEvidenceCollectionModal (T-02: Ready -> EvidenceCollection)', () => {
  const mockReadyAudit: AuditItem = {
    id: 'audit-guid-ready-1234',
    auditCycleId: 'cycle-5678',
    auditCycleCode: 'CYCLE_2026_A',
    organizationalUnitId: 'unit-it-1',
    organizationalUnitCode: 'FAC_IT',
    organizationalUnitNameAr: 'كلية تكنولوجيا المعلومات',
    organizationalUnitNameEn: 'Faculty of Information Technology',
    unitType: 'Faculty',
    isoStandardId: 'std-9001',
    standardCode: 'ISO_9001_2015',
    standardTitleAr: 'أنظمة إدارة الجودة — المتطلبات',
    currentStatus: 'Ready',
    startDate: '2026-11-01',
    endDate: '2026-11-10',
    leadAuditorUserId: 'auditor-lead-id',
    leadAuditorNameAr: 'أ. سارة القضاة',
    leadAuditorEmail: 'auditor@zu.edu.jo',
    closureSummary: null,
    finalComplianceRating: null,
    closedAtUtc: null,
    createdAtUtc: '2026-10-30T10:00:00Z',
  };

  const mockAuditWithoutLeadAuditor: AuditItem = {
    ...mockReadyAudit,
    id: 'audit-guid-no-lead',
    leadAuditorUserId: null,
    leadAuditorNameAr: null,
    leadAuditorEmail: null,
  };

  const mockUpdatedDetail: AuditDetail = {
    ...mockReadyAudit,
    currentStatus: 'EvidenceCollection',
    transitions: [
      {
        id: 'trans-init',
        fromStatus: 'None',
        toStatus: 'Draft',
        triggeredByNameAr: 'د. أحمد الزعبي',
        transitionedAtUtc: '2026-10-30T10:00:00Z',
        reason: 'إنشاء مسودة التدقيق',
        idempotencyKey: 'KEY_INIT',
      },
      {
        id: 'trans-t01',
        fromStatus: 'Draft',
        toStatus: 'Ready',
        triggeredByNameAr: 'د. أحمد الزعبي',
        transitionedAtUtc: '2026-10-31T11:00:00Z',
        reason: 'اعتماد جاهزية التدقيق',
        idempotencyKey: 'T01_KEY',
      },
      {
        id: 'trans-t02',
        fromStatus: 'Ready',
        toStatus: 'EvidenceCollection',
        triggeredByNameAr: 'د. أحمد الزعبي',
        transitionedAtUtc: '2026-10-31T12:00:00Z',
        reason: 'إطلاق مرحلة جمع الأدلة الميدانية رسمياً',
        idempotencyKey: 'T02_KEY',
      },
    ],
  };

  const defaultProps = {
    isOpen: true,
    onClose: vi.fn(),
    audit: mockReadyAudit,
    onSuccess: vi.fn().mockResolvedValue(undefined),
    isRtl: true,
  };

  beforeEach(() => {
    vi.clearAllMocks();
  });

  // 1. Modal closed and null audit states
  it('1. Does not render when isOpen is false or audit is null', () => {
    const { container: c1 } = render(<StartEvidenceCollectionModal {...defaultProps} isOpen={false} />);
    expect(c1.firstChild).toBeNull();

    const { container: c2 } = render(<StartEvidenceCollectionModal {...defaultProps} audit={null} />);
    expect(c2.firstChild).toBeNull();
  });

  // 2. Correct audit information displayed in Step 1
  it('2. Opens in Step 1 and displays complete audit details and status flow', () => {
    render(<StartEvidenceCollectionModal {...defaultProps} />);

    expect(screen.getByText('بدء جمع الأدلة الميدانية (T-02)')).toBeInTheDocument();
    expect(screen.getByText('الخطوة 1 من 2: مبرر الإطلاق ومتطلبات البدء')).toBeInTheDocument();
    expect(screen.getByText('كلية تكنولوجيا المعلومات')).toBeInTheDocument();
    expect(screen.getByText('(FAC_IT)')).toBeInTheDocument();
    expect(screen.getByText('ISO_9001_2015')).toBeInTheDocument();
    expect(screen.getByText('Ready')).toBeInTheDocument();
    expect(screen.getByText('EvidenceCollection')).toBeInTheDocument();
    expect(screen.getByText('أ. سارة القضاة')).toBeInTheDocument();
  });

  // 3. DEC-01 governance notice
  it('3. Prominently displays the DEC-01 governance notice in both Arabic and English', () => {
    const { rerender } = render(<StartEvidenceCollectionModal {...defaultProps} isRtl={true} />);
    expect(screen.getByText(/القرار DEC-01 .* هو قرار تصميم مشروع قيد الاعتماد المؤسسي الرسمي/i)).toBeInTheDocument();
    expect(screen.getByText(/وليس سياسة جامعية معتمدة بعد/i)).toBeInTheDocument();

    rerender(<StartEvidenceCollectionModal {...defaultProps} isRtl={false} />);
    expect(screen.getByText(/Decision DEC-01 .* is a project design decision pending formal institutional ratification/i)).toBeInTheDocument();
    expect(screen.getByText(/not yet approved university policy/i)).toBeInTheDocument();
  });

  // 4. V1 QM-exclusive governance: Lead Auditor is optional and does not block Evidence Collection
  it('4. Allows entering reason and proceeding without a Lead Auditor under V1 QM-exclusive governance', async () => {
    vi.mocked(api.transitionAudit).mockResolvedValue({
      ...mockUpdatedDetail,
      leadAuditorUserId: null,
    });
    render(<StartEvidenceCollectionModal {...defaultProps} audit={mockAuditWithoutLeadAuditor} />);

    expect(screen.queryByText(/شرط إلزامي مفقود/i)).not.toBeInTheDocument();
    expect(screen.getByText(/بإدارة مدير الجودة \(اختياري V1\)/)).toBeInTheDocument();

    const textarea = screen.getByPlaceholderText(/أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية/i);
    expect(textarea).not.toBeDisabled();
    fireEvent.change(textarea, { target: { value: 'إطلاق جمع الأدلة بسلطة مدير الجودة بدون مدقق رئيس' } });

    const nextBtn = screen.getByRole('button', { name: /التالي: مراجعة الطلب/i });
    expect(nextBtn).not.toBeDisabled();
    fireEvent.click(nextBtn);

    fireEvent.click(screen.getByRole('button', { name: /تأكيد وبدء جمع الأدلة/i }));
    await waitFor(() => {
      expect(api.transitionAudit).toHaveBeenCalledTimes(1);
    });
  });

  // 5. Validation on Reason (minimum 5 chars)
  it('5. Disables Next button until a valid reason (>= 5 chars) is entered', () => {
    render(<StartEvidenceCollectionModal {...defaultProps} />);

    const nextBtn = screen.getByRole('button', { name: /التالي: مراجعة الطلب/i });
    expect(nextBtn).toBeDisabled();

    const textarea = screen.getByPlaceholderText(/أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية/i);

    // Enter fewer than 5 non-whitespace chars
    fireEvent.change(textarea, { target: { value: '   abc  ' } });
    expect(nextBtn).toBeDisabled();

    // Enter valid 5+ chars
    fireEvent.change(textarea, { target: { value: 'بدء جمع الأدلة للتدقيق السنوي' } });
    expect(nextBtn).not.toBeDisabled();
  });

  // 6. Navigation between Step 1 and Step 2
  it('6. Navigates to Step 2, displays idempotency key, and allows returning to Step 1', () => {
    render(<StartEvidenceCollectionModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية/i);
    fireEvent.change(textarea, { target: { value: 'مبرر إطلاق جمع الأدلة الميدانية' } });

    const nextBtn = screen.getByRole('button', { name: /التالي: مراجعة الطلب/i });
    fireEvent.click(nextBtn);

    // Now in Step 2
    expect(screen.getByText('الخطوة 2 من 2: مراجعة الطلب وتأكيد مفتاح الأصالة')).toBeInTheDocument();
    expect(screen.getByText('Ready → EvidenceCollection (T-02)')).toBeInTheDocument();
    expect(screen.getByText('"مبرر إطلاق جمع الأدلة الميدانية"')).toBeInTheDocument();
    expect(screen.getByText(/مفتاح عدم التكرار/i)).toBeInTheDocument();

    // Idempotency key starts with T02_
    const keyContainer = screen.getByText(/^T02_/);
    expect(keyContainer).toBeInTheDocument();

    // Back to Step 1
    const backBtn = screen.getByRole('button', { name: /السابق/i });
    fireEvent.click(backBtn);

    expect(screen.getByText('الخطوة 1 من 2: مبرر الإطلاق ومتطلبات البدء')).toBeInTheDocument();
    expect(screen.getByDisplayValue('مبرر إطلاق جمع الأدلة الميدانية')).toBeInTheDocument();
  });

  // 7. Successful transition execution
  it('7. Submits transition request to backend and triggers onSuccess callback', async () => {
    vi.mocked(api.transitionAudit).mockResolvedValueOnce(mockUpdatedDetail);

    render(<StartEvidenceCollectionModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية/i);
    fireEvent.change(textarea, { target: { value: 'اعتماد جاهزية وبدء جمع الأدلة' } });

    const nextBtn = screen.getByRole('button', { name: /التالي: مراجعة الطلب/i });
    fireEvent.click(nextBtn);

    const confirmBtn = screen.getByRole('button', { name: /تأكيد وبدء جمع الأدلة/i });
    fireEvent.click(confirmBtn);

    await waitFor(() => {
      expect(api.transitionAudit).toHaveBeenCalledTimes(1);
    });

    expect(api.transitionAudit).toHaveBeenCalledWith(
      'audit-guid-ready-1234',
      expect.objectContaining({
        toStatus: 'EvidenceCollection',
        reason: 'اعتماد جاهزية وبدء جمع الأدلة',
        idempotencyKey: expect.stringMatching(/^T02_audit-guid-ready-1234_/),
      })
    );

    await waitFor(() => {
      expect(screen.getByText(/تم بدء مرحلة جمع الأدلة الميدانية بنجاح/i)).toBeInTheDocument();
      expect(defaultProps.onSuccess).toHaveBeenCalledWith(mockUpdatedDetail);
    });
  });

  // 8. Handles HTTP 403 Forbidden
  it('8. Displays forbidden message when user is not authorized', async () => {
    vi.mocked(api.transitionAudit).mockRejectedValueOnce({
      status: 403,
      errorCode: 'FORBIDDEN',
      message: 'Forbidden',
    });

    render(<StartEvidenceCollectionModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية/i);
    fireEvent.change(textarea, { target: { value: 'سبب بدء جمع الأدلة' } });

    fireEvent.click(screen.getByRole('button', { name: /التالي: مراجعة الطلب/i }));
    fireEvent.click(screen.getByRole('button', { name: /تأكيد وبدء جمع الأدلة/i }));

    await waitFor(() => {
      expect(screen.getByText(/ليس لديك الصلاحية لاعتماد هذا الإجراء؛ هذه العملية مخصصة لمدير الجودة حصرياً/i)).toBeInTheDocument();
    });
  });

  // 9. Handles HTTP 409 Conflict
  it('9. Displays conflict error message when audit status or idempotency key conflicts', async () => {
    vi.mocked(api.transitionAudit).mockRejectedValueOnce({
      status: 409,
      errorCode: 'INVALID_TRANSITION_SEQUENCE',
      message: 'Conflict',
    });

    render(<StartEvidenceCollectionModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية/i);
    fireEvent.change(textarea, { target: { value: 'سبب بدء جمع الأدلة' } });

    fireEvent.click(screen.getByRole('button', { name: /التالي: مراجعة الطلب/i }));
    fireEvent.click(screen.getByRole('button', { name: /تأكيد وبدء جمع الأدلة/i }));

    await waitFor(() => {
      expect(screen.getByText(/تسلسل الانتقال غير صالح؛ لا يمكن بدء جمع الأدلة إلا عندما تكون الحالة Ready/i)).toBeInTheDocument();
    });
  });

  // 10. Copy idempotency key
  it('10. Copies idempotency key to clipboard when copy button clicked', async () => {
    Object.assign(navigator, {
      clipboard: {
        writeText: vi.fn().mockImplementation(() => Promise.resolve()),
      },
    });

    render(<StartEvidenceCollectionModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل سبب وتفويض إطلاق مرحلة جمع الأدلة الميدانية/i);
    fireEvent.change(textarea, { target: { value: 'سبب تجربة نسخ المفتاح' } });

    fireEvent.click(screen.getByRole('button', { name: /التالي: مراجعة الطلب/i }));

    const copyBtn = screen.getByTitle('نسخ المفتاح');
    fireEvent.click(copyBtn);

    expect(navigator.clipboard.writeText).toHaveBeenCalledWith(expect.stringMatching(/^T02_/));
    expect(screen.getByText('تم النسخ')).toBeInTheDocument();
  });
});

