import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import App from './App';
import * as api from './services/api';
import type { AuditDetail, DashboardMetrics } from './types/api';

vi.mock('./services/api', async () => {
  const actual = await vi.importActual('./services/api');
  return {
    ...actual,
    fetchHealth: vi.fn(),
    fetchDashboardMetrics: vi.fn(),
    fetchOrganizationalUnits: vi.fn(),
    fetchQualityOfficers: vi.fn(),
    fetchCandidateUsers: vi.fn(),
    fetchStandards: vi.fn(),
    fetchAudits: vi.fn(),
    fetchAuditCycles: vi.fn(),
    fetchAuditById: vi.fn(),
    getAuthToken: vi.fn(),
    getCurrentUser: vi.fn(),
  };
});

describe('REM-05-D — Urgent Review UI Action Targets Correct Audit Review Item', () => {
  const auditUrgent1: AuditDetail = {
    id: 'audit-urgent-1',
    auditCycleId: 'cycle-1',
    auditCycleCode: 'CYCLE-2026',
    organizationalUnitId: 'unit-hc',
    organizationalUnitCode: 'HEALTH_CENTER',
    organizationalUnitNameAr: 'المركز الصحي الجامعي',
    organizationalUnitNameEn: 'University Health Center',
    unitType: 'Center',
    isoStandardId: 'std-1',
    standardCode: 'ISO_9001_2015',
    standardTitleAr: 'نظام إدارة الجودة',
    currentStatus: 'QualityReview',
    startDate: '2026-10-01',
    endDate: '2026-10-30',
    leadAuditorUserId: 'la-1',
    leadAuditorNameAr: 'أ. سارة القضاة',
    leadAuditorEmail: 'lead@zu.edu.jo',
    createdAtUtc: '2026-10-01T00:00:00Z',
    transitions: [],
  };

  const auditUrgent2: AuditDetail = {
    ...auditUrgent1,
    id: 'audit-urgent-2',
    currentStatus: 'ReadyForClosure',
    endDate: '2026-11-15',
  };

  const baseMetrics: DashboardMetrics = {
    activeAudits: 2,
    completedAudits: 0,
    verifiedEvidence: 4,
    openCars: 1,
    urgentActions: 2,
    institutionalComplianceRate: 0,
    auditsByStatus: {
      draft: 0,
      ready: 0,
      evidenceCollection: 0,
      assessment: 0,
      qualityReview: 1,
      correctiveActions: 0,
      capPlanRequired: 0,
      readyForClosure: 1,
      closed: 0,
    },
    recentAudits: [],
    urgentActionItems: [
      {
        auditId: 'audit-urgent-1',
        unitNameAr: 'المركز الصحي الجامعي',
        actionType: 'ReviewSubmission',
        descriptionAr: 'تقرير تدقيق بانتظار مراجعة وقبول مدير الجودة',
        dueDate: '2026-10-30',
        severity: 'High',
      },
      {
        auditId: 'audit-urgent-2',
        unitNameAr: 'المركز الصحي الجامعي',
        actionType: 'PendingClosure',
        descriptionAr: 'اكتمال مسار التدقيق ومراجعة الإغلاق النهائي مطلوبة',
        dueDate: '2026-11-15',
        severity: 'High',
      },
    ],
  };

  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(api.getAuthToken).mockReturnValue('mock-jwt-token');
    vi.mocked(api.getCurrentUser).mockReturnValue({
      id: 'qm-user-id',
      username: 'qm.dev',
      fullNameAr: 'د. أحمد الزعبي',
      fullNameEn: 'Dr. Ahmad Zoubi',
      email: 'qm@zu.edu.jo',
      roles: ['ROLE_QUALITY_MANAGER'],
    });
    vi.mocked(api.fetchHealth).mockResolvedValue({
      status: 'Healthy',
      database: 'Connected',
      serverTimeUtc: '2026-11-15T12:00:00Z',
      system: 'ZU-ISO',
    });
    vi.mocked(api.fetchDashboardMetrics).mockResolvedValue(baseMetrics);
    vi.mocked(api.fetchOrganizationalUnits).mockResolvedValue([]);
    vi.mocked(api.fetchQualityOfficers).mockResolvedValue([]);
    vi.mocked(api.fetchCandidateUsers).mockResolvedValue([]);
    vi.mocked(api.fetchStandards).mockResolvedValue([]);
    vi.mocked(api.fetchAudits).mockResolvedValue([auditUrgent1, auditUrgent2]);
    vi.mocked(api.fetchAuditCycles).mockResolvedValue([]);
  });

  it('18. Clicking Urgent Review opens actionable comprehensive audit review target for that exact audit ID', async () => {
    vi.mocked(api.fetchAuditById).mockResolvedValueOnce(auditUrgent1);

    render(<App />);

    const reviewBtn = await screen.findByTestId('urgent-review-btn-audit-urgent-1');
    fireEvent.click(reviewBtn);

    await waitFor(() => {
      expect(api.fetchAuditById).toHaveBeenCalledTimes(1);
      expect(api.fetchAuditById).toHaveBeenCalledWith('audit-urgent-1');
    });

    expect(await screen.findByText('audit-urgent-1')).toBeInTheDocument();
    expect(screen.getByText('تفاصيل عملية التدقيق الإداري')).toBeInTheDocument();
    expect(screen.getByTestId('audit-details-transition-btn')).toHaveTextContent('اعتماد الجاهزية للإغلاق');
  });

  it('19. Switching between urgent items targets each exact audit ID cleanly with zero stale selection', async () => {
    vi.mocked(api.fetchAuditById)
      .mockResolvedValueOnce(auditUrgent1)
      .mockResolvedValueOnce(auditUrgent2);

    render(<App />);

    fireEvent.click(await screen.findByTestId('urgent-review-btn-audit-urgent-1'));
    expect(await screen.findByText('audit-urgent-1')).toBeInTheDocument();

    fireEvent.click(screen.getAllByRole('button', { name: 'إغلاق' })[0]);
    await waitFor(() => {
      expect(screen.queryByText('audit-urgent-1')).not.toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('urgent-review-btn-audit-urgent-2'));
    await waitFor(() => {
      expect(api.fetchAuditById).toHaveBeenLastCalledWith('audit-urgent-2');
    });

    expect(await screen.findByText('audit-urgent-2')).toBeInTheDocument();
    expect(screen.queryByText('audit-urgent-1')).not.toBeInTheDocument();

    // Direct workflow review transition button operates on audit-urgent-2 (ReadyForClosure -> T-10)
    const transitionBtn = screen.getByTestId('audit-details-transition-btn');
    expect(transitionBtn).toHaveTextContent('إغلاق التدقيق نهائياً');
  });

  it('20. Urgent Review enforces concurrency guard on rapid clicks and never shows stale audit on fetch failure', async () => {
    let resolveDeferred: (val: AuditDetail) => void = () => {};
    const deferred = new Promise<AuditDetail>((res) => {
      resolveDeferred = res;
    });
    const alertSpy = vi.spyOn(window, 'alert').mockImplementation(() => {});

    vi.mocked(api.fetchAuditById)
      .mockReturnValueOnce(deferred)
      .mockRejectedValueOnce(new Error('Network error'));

    render(<App />);

    const btn1 = await screen.findByTestId('urgent-review-btn-audit-urgent-1');
    const btn2 = await screen.findByTestId('urgent-review-btn-audit-urgent-2');

    // Rapid double click triggers single fetch and disables urgent buttons while loading
    fireEvent.click(btn1);
    fireEvent.click(btn2);
    expect(btn2).toBeDisabled();
    expect(api.fetchAuditById).toHaveBeenCalledTimes(1);

    resolveDeferred(auditUrgent1);
    expect(await screen.findByText('audit-urgent-1')).toBeInTheDocument();

    // Close and trigger failing fetch for audit-urgent-2 -> stale audit-urgent-1 must NOT reopen
    fireEvent.click(screen.getAllByRole('button', { name: 'إغلاق' })[0]);
    fireEvent.click(screen.getByTestId('urgent-review-btn-audit-urgent-2'));

    await waitFor(() => {
      expect(alertSpy).toHaveBeenCalledTimes(1);
    });
    expect(screen.queryByText('audit-urgent-1')).not.toBeInTheDocument();
    expect(screen.queryByText('audit-urgent-2')).not.toBeInTheDocument();

    alertSpy.mockRestore();
  });
});
