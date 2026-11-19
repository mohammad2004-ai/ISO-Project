import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { RemoveOfficerModal } from './RemoveOfficerModal';
import type { QualityOfficerItem } from '../../types/api';
import * as api from '../../services/api';

vi.mock('../../services/api', () => ({
  removeQualityOfficer: vi.fn(),
}));

describe('RemoveOfficerModal Component', () => {
  const mockUnit: QualityOfficerItem = {
    appointmentId: 'appt-123',
    organizationalUnitId: 'unit-456',
    organizationalUnitCode: 'FAC_IT',
    organizationalUnitNameAr: 'كلية تكنولوجيا المعلومات',
    organizationalUnitNameEn: 'Faculty of Information Technology',
    unitType: 'Faculty',
    officerUserId: 'user-789',
    officerFullNameAr: 'م. عمر العبادي',
    officerFullNameEn: 'Omar Abbadi',
    officerEmail: 'omar@zu.edu.jo',
    effectiveFromUtc: '2026-01-01T00:00:00Z',
    appointmentStatus: 'Active',
    reason: 'تكليف سابق معتمد',
  };

  const defaultProps = {
    isOpen: true,
    onClose: vi.fn(),
    unit: mockUnit,
    onSuccess: vi.fn().mockResolvedValue(undefined),
    isRtl: true,
  };

  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('1. Does not render when isOpen is false or unit is null', () => {
    const { container: c1 } = render(<RemoveOfficerModal {...defaultProps} isOpen={false} />);
    expect(c1.firstChild).toBeNull();

    const { container: c2 } = render(<RemoveOfficerModal {...defaultProps} unit={null} />);
    expect(c2.firstChild).toBeNull();
  });

  it('2. Opens correctly and displays officer and unit details in Step 1', () => {
    render(<RemoveOfficerModal {...defaultProps} />);

    expect(screen.getByText('إنهاء تكليف وإزالة مسؤول الجودة')).toBeInTheDocument();
    expect(screen.getByText('الخطوة 1 من 2: مبرر وتفاصيل الإزالة')).toBeInTheDocument();
    expect(screen.getByText('كلية تكنولوجيا المعلومات')).toBeInTheDocument();
    expect(screen.getByText('م. عمر العبادي')).toBeInTheDocument();
    expect(screen.getByText(/سيؤدي تنفيذ هذا القرار إلى إنهاء تكليف مسؤول الجودة/)).toBeInTheDocument();
  });

  it('3. Closes when Close (X) or Cancel button is clicked', () => {
    const onCloseMock = vi.fn();
    render(<RemoveOfficerModal {...defaultProps} onClose={onCloseMock} />);

    const cancelBtn = screen.getByRole('button', { name: 'إلغاء' });
    fireEvent.click(cancelBtn);
    expect(onCloseMock).toHaveBeenCalledTimes(1);

    const closeBtn = screen.getByLabelText(/إغلاق|Close/);
    fireEvent.click(closeBtn);
    expect(onCloseMock).toHaveBeenCalledTimes(2);
  });

  it('4. Validates reason: disables Proceed button when reason is empty, short (<5), or whitespace-only', () => {
    render(<RemoveOfficerModal {...defaultProps} />);

    const proceedBtn = screen.getByRole('button', { name: /متابعة للمراجعة/ });
    expect(proceedBtn).toBeDisabled();

    const textarea = screen.getByPlaceholderText(/أدخل مبرر أو قرار إنهاء التكليف/);

    // Short input (< 5 chars)
    fireEvent.change(textarea, { target: { value: 'قصير' } });
    expect(proceedBtn).toBeDisabled();
    expect(screen.getByText(/السبب قصير جداً/)).toBeInTheDocument();

    // Whitespace-only input (5 spaces)
    fireEvent.change(textarea, { target: { value: '     ' } });
    expect(proceedBtn).toBeDisabled();

    // Valid input (>= 5 characters)
    fireEvent.change(textarea, { target: { value: 'إعادة هيكلة إدارية شاملة' } });
    expect(proceedBtn).not.toBeDisabled();
  });

  it('5. Transitions to Step 2 for decision review WITHOUT calling API', () => {
    render(<RemoveOfficerModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر أو قرار إنهاء التكليف/);
    fireEvent.change(textarea, { target: { value: 'إعادة هيكلة إدارية شاملة للكلية' } });

    const proceedBtn = screen.getByRole('button', { name: /متابعة للمراجعة/ });
    fireEvent.click(proceedBtn);

    // API must NOT have been called
    expect(api.removeQualityOfficer).not.toHaveBeenCalled();

    // Step 2 review screen is now shown
    expect(screen.getByText('الخطوة 2 من 2: مراجعة القرار النهائي')).toBeInTheDocument();
    expect(screen.getByText('مراجعة القرار قبل الاعتماد:')).toBeInTheDocument();
    expect(screen.getByText('إعادة هيكلة إدارية شاملة للكلية')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /تأكيد إنهاء التكليف والإزالة/ })).toBeInTheDocument();
  });

  it('6. Allows returning from Step 2 back to Step 1 via Back button', () => {
    render(<RemoveOfficerModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر أو قرار إنهاء التكليف/);
    fireEvent.change(textarea, { target: { value: 'مبرر معتمد ومفصل' } });

    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));
    expect(screen.getByText('الخطوة 2 من 2: مراجعة القرار النهائي')).toBeInTheDocument();

    // Click Back to Edit
    const backBtn = screen.getByRole('button', { name: /رجوع للتعديل/ });
    fireEvent.click(backBtn);

    // Back in Step 1 with reason preserved
    expect(screen.getByText('الخطوة 1 من 2: مبرر وتفاصيل الإزالة')).toBeInTheDocument();
    expect(screen.getByDisplayValue('مبرر معتمد ومفصل')).toBeInTheDocument();
  });

  it('7. Submits removal in Step 2: calls API, shows loading state, and prevents multiple clicks', async () => {
    let resolveApi: (value: any) => void;
    const apiPromise = new Promise((resolve) => {
      resolveApi = resolve;
    });
    vi.mocked(api.removeQualityOfficer).mockReturnValue(apiPromise as any);

    render(<RemoveOfficerModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر أو قرار إنهاء التكليف/);
    fireEvent.change(textarea, { target: { value: 'سبب إنهاء التكليف الرسمي والمعتمد' } });
    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));

    const confirmBtn = screen.getByRole('button', { name: /تأكيد إنهاء التكليف والإزالة/ });
    fireEvent.click(confirmBtn);

    // During submission: button disabled, loading text shown
    expect(confirmBtn).toBeDisabled();
    expect(screen.getByText(/جاري تنفيذ الإزالة/)).toBeInTheDocument();
    expect(api.removeQualityOfficer).toHaveBeenCalledTimes(1);
    expect(api.removeQualityOfficer).toHaveBeenCalledWith('unit-456', 'سبب إنهاء التكليف الرسمي والمعتمد');

    // Resolve API
    resolveApi!({
      id: 'appt-123',
      appointmentStatus: 'Terminated',
      terminationReason: 'سبب إنهاء التكليف الرسمي والمعتمد',
    });

    await waitFor(() => {
      expect(defaultProps.onSuccess).toHaveBeenCalledTimes(1);
      expect(screen.getByText(/تم إنهاء تكليف مسؤول الجودة/)).toBeInTheDocument();
    });
  });

  it('8. Handles 409 Conflict: shows friendly error message and triggers data sync', async () => {
    const conflictErr = new Error('Conflict');
    (conflictErr as any).status = 409;
    vi.mocked(api.removeQualityOfficer).mockRejectedValue(conflictErr);

    render(<RemoveOfficerModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر أو قرار إنهاء التكليف/);
    fireEvent.change(textarea, { target: { value: 'سبب رسمي لإنهاء التكليف' } });
    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));

    fireEvent.click(screen.getByRole('button', { name: /تأكيد إنهاء التكليف والإزالة/ }));

    await waitFor(() => {
      expect(screen.getByText(/تعارض في البيانات: تم إنهاء التكليف مسبقاً/)).toBeInTheDocument();
      // On 409, onSuccess is called to refresh state
      expect(defaultProps.onSuccess).toHaveBeenCalledTimes(1);
    });
  });

  it('9. Handles 403 Forbidden: shows access denied message for non-quality managers', async () => {
    const forbiddenErr = new Error('Forbidden');
    (forbiddenErr as any).status = 403;
    vi.mocked(api.removeQualityOfficer).mockRejectedValue(forbiddenErr);

    render(<RemoveOfficerModal {...defaultProps} />);

    const textarea = screen.getByPlaceholderText(/أدخل مبرر أو قرار إنهاء التكليف/);
    fireEvent.change(textarea, { target: { value: 'سبب إنهاء بدون صلاحية' } });
    fireEvent.click(screen.getByRole('button', { name: /متابعة للمراجعة/ }));

    fireEvent.click(screen.getByRole('button', { name: /تأكيد إنهاء التكليف والإزالة/ }));

    await waitFor(() => {
      expect(screen.getByText(/ليس لديك الصلاحية لتنفيذ هذا الإجراء/)).toBeInTheDocument();
    });
  });

  it('10. Handles LTR (English) mode properly', () => {
    render(<RemoveOfficerModal {...defaultProps} isRtl={false} />);

    expect(screen.getByText('Remove Quality Officer')).toBeInTheDocument();
    expect(screen.getByText('Step 1 of 2: Details & Reason')).toBeInTheDocument();
    expect(screen.getByText('Faculty of Information Technology')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Cancel/ })).toBeInTheDocument();
  });
});
