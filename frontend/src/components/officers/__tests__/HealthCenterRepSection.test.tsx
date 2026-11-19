import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { HealthCenterRepSection } from '../HealthCenterRepSection';
import * as api from '../../../services/api';
import type {
  HealthCenterRepCandidateDto,
  HealthCenterRepCurrentDto,
  HealthCenterRepHistoryItemDto
} from '../../../types/api';

vi.mock('../../../services/api', async () => {
  const actual = await vi.importActual('../../../services/api');
  return {
    ...actual,
    fetchHealthCenterRepCurrent: vi.fn(),
    fetchHealthCenterRepCandidates: vi.fn(),
    fetchHealthCenterRepHistory: vi.fn(),
    assignHealthCenterRep: vi.fn(),
    revokeHealthCenterRep: vi.fn(),
    replaceHealthCenterRep: vi.fn()
  };
});

describe('HealthCenterRepSection — QM Lifecycle Management UI (Arabic RTL & English LTR)', () => {
  const candidates: HealthCenterRepCandidateDto[] = [
    {
      id: 'emp-1',
      username: 'layan.ahmad',
      employeeNumber: '44521',
      fullNameAr: 'أ. ليان أحمد',
      fullNameEn: 'Layan Ahmad',
      email: 'layan@zu.edu.jo',
      isCurrentHealthCenterRep: false,
      hasQualityOfficerRole: false,
      hasQualityManagerRole: false
    },
    {
      id: 'emp-2',
      username: 'samer.khaled',
      employeeNumber: '48920',
      fullNameAr: 'د. سامر خالد',
      fullNameEn: 'Dr. Samer Khaled',
      email: 'samer@zu.edu.jo',
      isCurrentHealthCenterRep: false,
      hasQualityOfficerRole: true,
      hasQualityManagerRole: false
    }
  ];

  const unassignedCurrent: HealthCenterRepCurrentDto = {
    hasActiveRep: false,
    assignmentStatus: 'Unassigned',
    organizationalUnitId: 'hc-unit-id',
    unitCode: 'HEALTH_CENTER',
    unitNameAr: 'المركز الصحي الجامعي',
    unitNameEn: 'University Health Center'
  };

  const activeCurrent: HealthCenterRepCurrentDto = {
    hasActiveRep: true,
    assignmentStatus: 'Active',
    organizationalUnitId: 'hc-unit-id',
    unitCode: 'HEALTH_CENTER',
    unitNameAr: 'المركز الصحي الجامعي',
    unitNameEn: 'University Health Center',
    assignmentId: 'assign-1',
    userId: 'emp-1',
    username: 'layan.ahmad',
    employeeNumber: '44521',
    fullNameAr: 'أ. ليان أحمد',
    fullNameEn: 'Layan Ahmad',
    email: 'layan@zu.edu.jo',
    assignedByUserId: 'qm-1',
    assignedByNameAr: 'د. أحمد الزعبي',
    effectiveFromUtc: '2026-11-15T10:00:00Z',
    reason: 'تكليف رسمي لمتابعة طلبات المركز الصحي'
  };

  const sampleHistory: HealthCenterRepHistoryItemDto[] = [
    {
      id: 'h-2',
      organizationalUnitId: 'hc-unit-id',
      unitCode: 'HEALTH_CENTER',
      userId: 'emp-2',
      username: 'samer.khaled',
      employeeNumber: '48920',
      fullNameAr: 'د. سامر خالد',
      fullNameEn: 'Dr. Samer Khaled',
      email: 'samer@zu.edu.jo',
      previousRepUserId: 'emp-1',
      previousRepNameAr: 'أ. ليان أحمد',
      previousRepNameEn: 'Layan Ahmad',
      assignedByUserId: 'qm-1',
      assignedByNameAr: 'د. أحمد الزعبي',
      revokedByUserId: null,
      revokedByNameAr: null,
      assignmentStatus: 'Active',
      reason: 'نقل التكليف للدكتور سامر خالد',
      terminationReason: null,
      effectiveFromUtc: '2026-11-15T12:00:00Z',
      effectiveToUtc: null
    },
    {
      id: 'h-1',
      organizationalUnitId: 'hc-unit-id',
      unitCode: 'HEALTH_CENTER',
      userId: 'emp-1',
      username: 'layan.ahmad',
      employeeNumber: '44521',
      fullNameAr: 'أ. ليان أحمد',
      fullNameEn: 'Layan Ahmad',
      email: 'layan@zu.edu.jo',
      previousRepUserId: null,
      previousRepNameAr: null,
      previousRepNameEn: null,
      assignedByUserId: 'qm-1',
      assignedByNameAr: 'د. أحمد الزعبي',
      revokedByUserId: 'qm-1',
      revokedByNameAr: 'د. أحمد الزعبي',
      assignmentStatus: 'Replaced',
      reason: 'تكليف أولي لمتابعة المركز الصحي',
      terminationReason: 'إعادة توزيع مهام ممثلي الوحدات الإدارية',
      effectiveFromUtc: '2026-11-15T10:00:00Z',
      effectiveToUtc: '2026-11-15T12:00:00Z'
    }
  ];

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.fetchHealthCenterRepCurrent).mockResolvedValue(unassignedCurrent);
    vi.mocked(api.fetchHealthCenterRepCandidates).mockResolvedValue(candidates);
    vi.mocked(api.fetchHealthCenterRepHistory).mockResolvedValue([]);
    vi.mocked(api.assignHealthCenterRep).mockResolvedValue(sampleHistory[1]);
    vi.mocked(api.replaceHealthCenterRep).mockResolvedValue(sampleHistory[0]);
    vi.mocked(api.revokeHealthCenterRep).mockResolvedValue({ ...sampleHistory[1], assignmentStatus: 'Revoked' });
  });

  it('1. Renders unassigned state, validates short reason, and assigns employee cleanly (Arabic RTL)', async () => {
    render(<HealthCenterRepSection isRtl={true} />);

    await waitFor(() => {
      expect(screen.getByTestId('hc-rep-unassigned-state')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('hc-rep-assign-btn'));
    expect(screen.getByTestId('hc-rep-modal')).toBeInTheDocument();

    fireEvent.change(screen.getByTestId('hc-rep-candidate-select'), { target: { value: 'emp-1' } });
    fireEvent.change(screen.getByTestId('hc-rep-reason-input'), { target: { value: 'قصير' } });
    fireEvent.click(screen.getByTestId('hc-rep-submit-btn'));

    expect(screen.getByText(/يجب ألا يقل عن 5 أحرف/)).toBeInTheDocument();
    expect(api.assignHealthCenterRep).not.toHaveBeenCalled();

    vi.mocked(api.fetchHealthCenterRepCurrent).mockResolvedValueOnce(activeCurrent);
    fireEvent.change(screen.getByTestId('hc-rep-reason-input'), {
      target: { value: 'تكليف الموظفة ليان أحمد كممثلة للمركز الصحي' }
    });
    fireEvent.click(screen.getByTestId('hc-rep-submit-btn'));

    await waitFor(() => {
      expect(api.assignHealthCenterRep).toHaveBeenCalledWith({
        userId: 'emp-1',
        reason: 'تكليف الموظفة ليان أحمد كممثلة للمركز الصحي'
      });
    });

    await waitFor(() => {
      expect(screen.getByTestId('hc-rep-current-name')).toHaveTextContent('أ. ليان أحمد');
    });
  });

  it('2. Active state allows transactional replace excluding current rep and revoking via two-step confirmation (English LTR)', async () => {
    const activeCandidates = candidates.map((c) => ({
      ...c,
      isCurrentHealthCenterRep: c.id === 'emp-1'
    }));
    vi.mocked(api.fetchHealthCenterRepCurrent).mockResolvedValue(activeCurrent);
    vi.mocked(api.fetchHealthCenterRepCandidates).mockResolvedValue(activeCandidates);
    vi.mocked(api.fetchHealthCenterRepHistory).mockResolvedValue(sampleHistory);

    render(<HealthCenterRepSection isRtl={false} />);

    await waitFor(() => {
      expect(screen.getByTestId('hc-rep-current-name')).toHaveTextContent('Layan Ahmad');
    });

    // Replace modal excludes emp-1 and submits emp-2
    fireEvent.click(screen.getByTestId('hc-rep-replace-btn'));
    const select = screen.getByTestId('hc-rep-candidate-select') as HTMLSelectElement;
    const optionValues = Array.from(select.options).map((o) => o.value);
    expect(optionValues).not.toContain('emp-1');
    expect(optionValues).toContain('emp-2');

    fireEvent.change(select, { target: { value: 'emp-2' } });
    fireEvent.change(screen.getByTestId('hc-rep-reason-input'), {
      target: { value: 'Handover to Dr. Samer Khaled for Q1 cycle' }
    });
    fireEvent.click(screen.getByTestId('hc-rep-submit-btn'));

    await waitFor(() => {
      expect(api.replaceHealthCenterRep).toHaveBeenCalledWith({
        newUserId: 'emp-2',
        reason: 'Handover to Dr. Samer Khaled for Q1 cycle'
      });
    });

    // Revoke two-step confirmation
    fireEvent.click(screen.getByTestId('hc-rep-revoke-btn'));
    fireEvent.change(screen.getByTestId('hc-rep-reason-input'), {
      target: { value: 'Temporary suspension pending new appointment' }
    });
    fireEvent.click(screen.getByTestId('hc-rep-revoke-next-btn'));
    fireEvent.click(screen.getByTestId('hc-rep-revoke-confirm-btn'));

    await waitFor(() => {
      expect(api.revokeHealthCenterRep).toHaveBeenCalledWith({
        reason: 'Temporary suspension pending new appointment'
      });
    });
  });

  it('3. Displays preserved assignment history and surfaces API error safely', async () => {
    vi.mocked(api.fetchHealthCenterRepCurrent).mockResolvedValue(activeCurrent);
    vi.mocked(api.fetchHealthCenterRepHistory).mockResolvedValue(sampleHistory);

    render(<HealthCenterRepSection isRtl={true} />);

    await waitFor(() => {
      expect(screen.getByTestId('hc-rep-toggle-history-btn')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('hc-rep-toggle-history-btn'));

    await waitFor(() => {
      const panel = screen.getByTestId('hc-rep-history-panel');
      expect(panel).toBeInTheDocument();
      expect(panel).toHaveTextContent('نقل التكليف للدكتور سامر خالد');
      expect(panel).toHaveTextContent('إعادة توزيع مهام ممثلي الوحدات الإدارية');
      expect(panel).toHaveTextContent('مستبدل (Replaced)');
    });

    // Error handling check
    vi.mocked(api.fetchHealthCenterRepCurrent).mockRejectedValueOnce(new Error('403 Forbidden'));
    render(<HealthCenterRepSection isRtl={false} />);
    await waitFor(() => {
      expect(screen.getByRole('alert')).toHaveTextContent('403 Forbidden');
    });
  });
});

