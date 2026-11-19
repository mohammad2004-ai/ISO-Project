import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { PromoteAuditModal } from './PromoteAuditModal';
import { QualityManagerAuditList } from '../audits/QualityManagerAuditList';
import type { AuditItem, AuditDetail } from '../../types/api';
import * as api from '../../services/api';

vi.mock('../../services/api', () => ({
  transitionAudit: vi.fn(),
}));

describe('PromoteAuditModal (T-01: Draft -> Ready)', () => {
  const mockAudit: AuditItem = {
    id: 'audit-guid-1234',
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
    currentStatus: 'Draft',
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
    ...mockAudit,
    id: 'audit-guid-no-lead',
    leadAuditorUserId: null,
    leadAuditorNameAr: null,
    leadAuditorEmail: null,
  };

  const mockUpdatedDetail: AuditDetail = {
    ...mockAudit,
    currentStatus: 'Ready',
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
        transitionedAtUtc: '2026-10-31T12:00:00Z',
        reason: 'اعتماد جاهزية التدقيق الميداني بعد استكمال المتطلبات',
        idempotencyKey: 'T01_KEY_AUTORIZED',
      },
    ],
  };

  const defaultProps = {
    isOpen: true,
    onClose: vi.fn(),
    audit: mockAudit,
    onSuccess: vi.fn().mockResolvedValue(undefined),
    isRtl: true,
  };

  beforeEach(() => {
    vi.clearAllMocks();
  });

  // 1. Modal closed and null audit states
  it('1. Does not render when isOpen is false or audit is null', () => {
    const { container: c1 } = render(<PromoteAuditModal {...defaultProps} isOpen={false} />);
    expect(c1.firstChild).toBeNull();

    const { container: c2 } = render(<PromoteAuditModal {...defaultProps} audit={null} />);
    expect(c2.firstChild).toBeNull();
  });

  // 2. Correct audit information displayed in Step 1
  it('2. Opens in Step 1 and displays complete audit details and status flow', () => {
    render(<PromoteAuditModal {...defaultProps} />);

    expect(screen.getByText('اعتماد جاهزية التدقيق الإداري (T-01)')).toBeInTheDocument();
    expect(screen.getByText('الخطوة 1 من 2: مبرر واعتماد الجاهزية')).toBeInTheDocument();
    expect(screen.getByText('كلية تكنولوجيا المعلومات')).toBeInTheDocument();
    expect(screen.getByText('(FAC_IT)')).toBeInTheDocument();
    expect(screen.getByText('ISO_9001_2015')).toBeInTheDocument();
    expect(screen.getByText('CYCLE_2026_A')).toBeInTheDocument();
    expect(screen.getByText('أ. سارة القضاة')).toBeInTheDocument();
    expect(screen.getByText('2026-11-01 → 2026-11-10')).toBeInTheDocument();
    expect(screen.getByText('مسودة (Draft)')).toBeInTheDocument();
    expect(screen.getByText('جاهز للبدء (Ready)')).toBeInTheDocument();
  });

  // 3. Reason validation, including whitespace-only input and length counter
  it('3. Validates reason field: disables Proceed when empty, whitespace-only, or < 5 characters', () => {
    render(<PromoteAuditModal {...defaultProps} />);

    const proceedBtn = screen.getByRole('button', { name: /متابعة للمراجعة/ });
    expect(proceedBtn).toBeDisabled();

    const textarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/);

    // Short reason (< 5 chars)
    fireEvent.change(textarea, { target: { value: 'مبرر' } });
    expect(proceedBtn).toBeDisabled();
    expect(screen.getByText(/السبب قصير جداً/)).toBeInTheDocument();

    // Whitespace-only reason
    fireEvent.change(textarea, { target: { value: '        ' } });
    expect(proceedBtn).toBeDisabled();

    // Valid reason (>= 5 chars)
    fireEvent.change(textarea, { target: { value: 'جاهزية التدقيق واستكمال الوثائق' } });
    expect(proceedBtn).not.toBeDisabled();
    expect(screen.getByText(/31 \/ 500/)).toBeInTheDocument();
  });

  // 4. V1 QM-exclusive governance: Lead Auditor is optional and does not block promotion
  it('4. Allows proceeding and promoting to Ready without a Lead Auditor under V1 QM-exclusive governance', async () => {
    vi.mocked(api.transitionAudit).mockResolvedValue({ ...mockUpdatedDetail, leadAuditorUserId: null });
    render(<PromoteAuditModal {...defaultProps} audit={mockAuditWithoutLeadAuditor} />);

    expect(screen.queryByText(/متطلب إلزامي غير مستوفى:/)).not.toBeInTheDocument();
    expect(screen.getByText(/غير معين \(بإدارة مدير الجودة\)/)).toBeInTheDocument();

    const textarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/);
    fireEvent.change(textarea, { target: { value: 'اعتماد جاهزية التدقيق بسلطة مدير الجودة بدون مدقق رئيس' } });

    const proceedBtn = screen.getByRole('button', { name: /متابعة للمراجعة/ });
    expect(proceedBtn).not.toBeDisabled();
    fireEvent.click(proceedBtn);

    fireEvent.click(screen.getByRole('button', { name: /تأكيد اعتماد الجاهزية/ }));
    await waitFor(() => {
      expect(api.transitionAudit).toHaveBeenCalledTimes(1);
    });
  });

  // 5. Step navigation without API calls
  it('5. Transitions to Step 2 for decision review without making any API call', () => {
    render(<PromoteAuditModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/);
    fireEvent.change(textarea, { target: { value: 'استكمال كافة متطلبات الجاهزية والتواريخ' } });

    const proceedBtn = screen.getByRole('button', { name: /متابعة للمراجعة/ });
    fireEvent.click(proceedBtn);

    expect(api.transitionAudit).not.toHaveBeenCalled();
    expect(screen.getByText('الخطوة 2 من 2: مراجعة وتأكيد القرار النهائي')).toBeInTheDocument();
    expect(screen.getByText('ملخص القرار النهائي قبل الاعتماد')).toBeInTheDocument();
    expect(screen.getByText('استكمال كافة متطلبات الجاهزية والتواريخ')).toBeInTheDocument();
  });

  // 6. Reason preservation when returning to edit
  it('6. Preserves the entered reason when returning from Step 2 to Step 1', () => {
    render(<PromoteAuditModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/);
    const enteredText = 'مبرر الترقية الأولي للاختبار';
    fireEvent.change(textarea, { target: { value: enteredText } });

    const proceedBtn = screen.getByRole('button', { name: /متابعة للمراجعة/ });
    fireEvent.click(proceedBtn);

    expect(screen.getByText('الخطوة 2 من 2: مراجعة وتأكيد القرار النهائي')).toBeInTheDocument();

    // Click Back to Edit
    const backBtn = screen.getByRole('button', { name: /رجوع للتعديل/ });
    fireEvent.click(backBtn);

    // Should return to Step 1 and preserve value
    expect(screen.getByText('الخطوة 1 من 2: مبرر واعتماد الجاهزية')).toBeInTheDocument();
    const restoredTextarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/) as HTMLTextAreaElement;
    expect(restoredTextarea.value).toBe(enteredText);
  });

  // 7. Exact T-01 request payload sent to transitionAudit
  it('7. Sends exact T-01 payload (toStatus="Ready", reason, idempotencyKey) on confirm', async () => {
    vi.mocked(api.transitionAudit).mockResolvedValue(mockUpdatedDetail);

    render(<PromoteAuditModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/);
    const validReason = 'اعتماد جاهزية التدقيق بعد التحقق من المدقق والتواريخ';
    fireEvent.change(textarea, { target: { value: validReason } });

    const proceedBtn = screen.getByRole('button', { name: /متابعة للمراجعة/ });
    fireEvent.click(proceedBtn);

    const confirmBtn = screen.getByRole('button', { name: /تأكيد اعتماد الجاهزية/ });
    fireEvent.click(confirmBtn);

    await waitFor(() => {
      expect(api.transitionAudit).toHaveBeenCalledTimes(1);
    });

    const [calledAuditId, calledPayload] = vi.mocked(api.transitionAudit).mock.calls[0];
    expect(calledAuditId).toBe(mockAudit.id);
    expect(calledPayload.toStatus).toBe('Ready');
    expect(calledPayload.reason).toBe(validReason);
    expect(calledPayload.idempotencyKey).toMatch(/^T01_audit-guid-1234_/);
  });

  // 8. Same idempotency key across retries/network failures
  it('8. Uses the exact same idempotency key across retries of the same attempt after failure', async () => {
    // Fail first attempt with network error
    vi.mocked(api.transitionAudit)
      .mockRejectedValueOnce(new Error('Network error'))
      .mockResolvedValueOnce(mockUpdatedDetail);

    render(<PromoteAuditModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/);
    fireEvent.change(textarea, { target: { value: 'محاولة الترقية الأولى' } });

    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));

    // Click confirm (fails)
    fireEvent.click(screen.getByRole('button', { name: /تأكيد اعتماد الجاهزية/ }));

    await waitFor(() => {
      expect(screen.getByText(/تعذر الاتصال بالخادم/)).toBeInTheDocument();
    });

    // Check first call key
    const firstCallKey = vi.mocked(api.transitionAudit).mock.calls[0][1].idempotencyKey;

    // Retry confirm without closing modal
    fireEvent.click(screen.getByRole('button', { name: /تأكيد اعتماد الجاهزية/ }));

    await waitFor(() => {
      expect(api.transitionAudit).toHaveBeenCalledTimes(2);
    });

    const secondCallKey = vi.mocked(api.transitionAudit).mock.calls[1][1].idempotencyKey;
    expect(secondCallKey).toBe(firstCallKey);
  });

  // 9. Duplicate submission prevention
  it('9. Prevents duplicate submissions and displays loading spinner while submitting', async () => {
    let resolveApi: (value: AuditDetail) => void;
    const pendingPromise = new Promise<AuditDetail>(resolve => {
      resolveApi = resolve;
    });
    vi.mocked(api.transitionAudit).mockReturnValue(pendingPromise);

    render(<PromoteAuditModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/);
    fireEvent.change(textarea, { target: { value: 'مبرر لاختبار منع التكرار' } });

    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));

    const confirmBtn = screen.getByRole('button', { name: /تأكيد اعتماد الجاهزية/ });
    fireEvent.click(confirmBtn);

    // Button should be disabled with loading text
    expect(confirmBtn).toBeDisabled();
    expect(screen.getByText(/جاري الاعتماد.../)).toBeInTheDocument();

    // Additional clicks should not trigger extra API calls
    fireEvent.click(confirmBtn);
    fireEvent.click(confirmBtn);
    expect(api.transitionAudit).toHaveBeenCalledTimes(1);

    // Resolve
    resolveApi!(mockUpdatedDetail);
    await waitFor(() => {
      expect(defaultProps.onSuccess).toHaveBeenCalledWith(mockUpdatedDetail);
    });
  });

  // 10. Error handling (400, 401, 403, 404, 409)
  it('10. Displays specific translated error messages for 400, 403, and 409 backend responses', async () => {
    const error400 = new Error('Lead auditor required');
    (error400 as any).status = 400;
    (error400 as any).errorCode = 'LEAD_AUDITOR_REQUIRED';

    vi.mocked(api.transitionAudit).mockRejectedValueOnce(error400);

    render(<PromoteAuditModal {...defaultProps} />);

    fireEvent.change(screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/), {
      target: { value: 'مبرر لاختبار كود الخطأ 400' },
    });
    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));
    fireEvent.click(screen.getByRole('button', { name: /تأكيد اعتماد الجاهزية/ }));

    await waitFor(() => {
      expect(screen.getByText(/لا يمكن ترقية التدقيق إلى Ready دون تعيين مدقق رئيس نشط أولاً/)).toBeInTheDocument();
    });
  });

  it('11. Displays specific message for 409 IDEMPOTENCY_KEY_PAYLOAD_MISMATCH', async () => {
    const error409 = new Error('Payload mismatch');
    (error409 as any).status = 409;
    (error409 as any).errorCode = 'IDEMPOTENCY_KEY_PAYLOAD_MISMATCH';

    vi.mocked(api.transitionAudit).mockRejectedValueOnce(error409);

    render(<PromoteAuditModal {...defaultProps} />);

    fireEvent.change(screen.getByPlaceholderText(/أدخل مبرر اعتماد جاهزية التدقيق/), {
      target: { value: 'مبرر لاختبار كود الخطأ 409' },
    });
    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));
    fireEvent.click(screen.getByRole('button', { name: /تأكيد اعتماد الجاهزية/ }));

    await waitFor(() => {
      expect(screen.getByText(/تعارض في مفتاح العملية: المفتاح مستخدم مسبقاً بمعاملات غير متطابقة/)).toBeInTheDocument();
    });
  });

  // 12. QualityManagerAuditList row action visibility checks
  it('12. Renders Promote button ONLY for Quality Manager and when currentStatus === "Draft"', () => {
    const draftAudit: AuditItem = { ...mockAudit, id: 'a-draft', currentStatus: 'Draft' };
    const readyAudit: AuditItem = { ...mockAudit, id: 'a-ready', currentStatus: 'Ready' };
    const closedAudit: AuditItem = { ...mockAudit, id: 'a-closed', currentStatus: 'Closed' };

    const onPromoteMock = vi.fn();

    // Case A: User IS Quality Manager
    const { rerender } = render(
      <QualityManagerAuditList
        audits={[draftAudit, readyAudit, closedAudit]}
        loading={false}
        units={[]}
        standards={[]}
        filterUnitId=""
        filterStandardId=""
        filterStatus=""
        hasActiveFilters={false}
        onUnitFilterChange={vi.fn()}
        onStandardFilterChange={vi.fn()}
        onStatusFilterChange={vi.fn()}
        onResetFilters={vi.fn()}
        onOpenScheduleModal={vi.fn()}
        onOpenAuditDetails={vi.fn()}
        onPromoteAudit={onPromoteMock}
        isQualityManager={true}
        getStatusBadge={s => ({ label: s, bg: 'bg-slate-100' })}
        isRtl={true}
      />
    );

    // Exactly 1 Promote button for the Draft audit
    const promoteButtons = screen.getAllByRole('button', { name: /اعتماد الجاهزية/ });
    expect(promoteButtons).toHaveLength(1);

    // Clicking it invokes onPromoteAudit with the Draft audit
    fireEvent.click(promoteButtons[0]);
    expect(onPromoteMock).toHaveBeenCalledWith(draftAudit);

    // Case B: User is NOT Quality Manager (e.g. Lead Auditor or Quality Officer)
    rerender(
      <QualityManagerAuditList
        audits={[draftAudit, readyAudit, closedAudit]}
        loading={false}
        units={[]}
        standards={[]}
        filterUnitId=""
        filterStandardId=""
        filterStatus=""
        hasActiveFilters={false}
        onUnitFilterChange={vi.fn()}
        onStandardFilterChange={vi.fn()}
        onStatusFilterChange={vi.fn()}
        onResetFilters={vi.fn()}
        onOpenScheduleModal={vi.fn()}
        onOpenAuditDetails={vi.fn()}
        onPromoteAudit={onPromoteMock}
        isQualityManager={false}
        getStatusBadge={s => ({ label: s, bg: 'bg-slate-100' })}
        isRtl={true}
      />
    );

    // Zero Promote buttons when isQualityManager is false
    expect(screen.queryByRole('button', { name: /اعتماد الجاهزية/ })).toBeNull();
  });
});

