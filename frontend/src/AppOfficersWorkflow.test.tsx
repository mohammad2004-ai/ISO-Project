import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import App from './App';
import * as api from './services/api';
import type { 
  AppointmentHistory,
  HealthCenterRepCandidateDto, 
  HealthCenterRepCurrentDto, 
  HealthCenterRepHistoryItemDto,
  OrganizationalUnit,
  QualityOfficerItem
} from './types/api';

vi.mock('./services/api', async () => {
  const actual = await vi.importActual('./services/api');
  return {
    ...actual,
    fetchHealth: vi.fn(),
    fetchDashboardMetrics: vi.fn(),
    fetchOrganizationalUnits: vi.fn(),
    fetchQualityOfficers: vi.fn(),
    fetchAppointmentHistory: vi.fn(),
    appointQualityOfficer: vi.fn(),
    removeQualityOfficer: vi.fn(),
    fetchCandidateUsers: vi.fn(),
    fetchStandards: vi.fn(),
    fetchAudits: vi.fn(),
    fetchAuditCycles: vi.fn(),
    getAuthToken: vi.fn(),
    getCurrentUser: vi.fn(),
    fetchHealthCenterRepCurrent: vi.fn(),
    fetchHealthCenterRepCandidates: vi.fn(),
    fetchHealthCenterRepHistory: vi.fn(),
    assignHealthCenterRep: vi.fn(),
    revokeHealthCenterRep: vi.fn(),
    replaceHealthCenterRep: vi.fn(),
    fetchSubmissionSummary: vi.fn(),
    fetchHealthCenterSubmissions: vi.fn()
  };
});

describe('REM-05.3 — V1 Operating Model & Role Alignment UI Tests', () => {
  const mockUnits: OrganizationalUnit[] = [
    {
      id: 'unit-hc',
      code: 'HEALTH_CENTER',
      nameAr: 'المركز الصحي الجامعي',
      nameEn: 'Health Center',
      unitType: 'Medical Center',
      parentUnitId: null,
      parentUnitNameAr: null,
      parentUnitNameEn: null,
      activeQualityOfficerNameAr: null,
      activeQualityOfficerEmail: null,
      subUnitCount: 0,
      activeAuditCount: 1
    },
    {
      id: 'unit-it',
      code: 'FAC_IT',
      nameAr: 'كلية تكنولوجيا المعلومات',
      nameEn: 'Faculty of Information Technology',
      unitType: 'Faculty',
      parentUnitId: null,
      parentUnitNameAr: null,
      parentUnitNameEn: null,
      activeQualityOfficerNameAr: null,
      activeQualityOfficerEmail: null,
      subUnitCount: 0,
      activeAuditCount: 0
    }
  ];

  const unassignedCurrentRep: HealthCenterRepCurrentDto = {
    organizationalUnitId: 'unit-hc',
    organizationalUnitCode: 'HEALTH_CENTER',
    organizationalUnitNameAr: 'المركز الصحي الجامعي',
    organizationalUnitNameEn: 'Health Center',
    currentRepUserId: null,
    currentRepFullNameAr: null,
    currentRepFullNameEn: null,
    currentRepEmail: null,
    effectiveFromUtc: null,
    appointmentReason: null,
    hasActiveAppointment: false
  };

  const repCandidates: HealthCenterRepCandidateDto[] = [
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
    }
  ];

  const repHistory: HealthCenterRepHistoryItemDto[] = [];

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.getAuthToken).mockReturnValue('mock-jwt-token');
    vi.mocked(api.getCurrentUser).mockReturnValue({
      id: 'qm-user-id',
      username: 'qm.dev',
      fullNameAr: 'د. أحمد الزعبي',
      fullNameEn: 'Dr. Ahmad Zoubi',
      email: 'qm@zu.edu.jo',
      roles: ['ROLE_QUALITY_MANAGER']
    });
    vi.mocked(api.fetchHealth).mockResolvedValue({
      status: 'Healthy',
      database: 'Connected',
      serverTimeUtc: new Date().toISOString(),
      system: 'ZU-ISO-System'
    });
    vi.mocked(api.fetchDashboardMetrics).mockResolvedValue({
      activeAudits: 1,
      completedAudits: 0,
      verifiedEvidence: 4,
      openCars: 1,
      urgentActions: 0,
      institutionalComplianceRate: 90,
      auditsByStatus: {} as any,
      recentAudits: [],
      urgentActionItems: [],
      submissions: {
        totalSubmissions: 3,
        incomingSubmittedForReview: 1,
        underCorrection: 1,
        acceptedFinal: 1,
        healthCenterUnitCode: 'HEALTH_CENTER',
        healthCenterUnitNameAr: 'المركز الصحي الجامعي',
        healthCenterUnitNameEn: 'Health Center'
      }
    });
    vi.mocked(api.fetchOrganizationalUnits).mockResolvedValue(mockUnits);
    vi.mocked(api.fetchQualityOfficers).mockResolvedValue([
      {
        appointmentId: '00000000-0000-0000-0000-000000000000',
        organizationalUnitId: 'unit-hc',
        organizationalUnitCode: 'HEALTH_CENTER',
        organizationalUnitNameAr: 'المركز الصحي الجامعي',
        organizationalUnitNameEn: 'Health Center',
        unitType: 'Medical Center',
        officerUserId: '00000000-0000-0000-0000-000000000000',
        officerEmployeeNumber: null,
        officerFullNameAr: 'غير مكلّف حالياً',
        officerFullNameEn: 'Unassigned',
        officerEmail: '',
        effectiveFromUtc: '0001-01-01T00:00:00Z',
        appointmentStatus: 'Unassigned',
        reason: ''
      }
    ]);
    vi.mocked(api.fetchAppointmentHistory).mockResolvedValue([]);
    vi.mocked(api.fetchCandidateUsers).mockResolvedValue([
      {
        id: 'cand-samer',
        username: 'samer.khaled',
        employeeNumber: '48920',
        fullNameAr: 'د. سامر خالد',
        fullNameEn: 'Dr. Samer Khaled',
        email: 'samer@zu.edu.jo'
      }
    ]);
    vi.mocked(api.fetchStandards).mockResolvedValue([]);
    vi.mocked(api.fetchAudits).mockResolvedValue([]);
    vi.mocked(api.fetchAuditCycles).mockResolvedValue([]);
    vi.mocked(api.fetchHealthCenterRepCurrent).mockResolvedValue(unassignedCurrentRep);
    vi.mocked(api.fetchHealthCenterRepCandidates).mockResolvedValue(repCandidates);
    vi.mocked(api.fetchHealthCenterRepHistory).mockResolvedValue(repHistory);
    vi.mocked(api.fetchSubmissionSummary).mockResolvedValue({
      totalAssignedRequests: 1,
      actionOrCorrectionRequired: 0,
      underReviewByQualityManager: 1,
      acceptedAndApproved: 0
    });
    vi.mocked(api.fetchHealthCenterSubmissions).mockResolvedValue([]);
  });

  it('1. Quality Manager sees separate tabs for HC Submission Officer and Quality Officers Governance and can appoint/replace/remove/view history', async () => {
    const activeHcItem: QualityOfficerItem = {
      appointmentId: 'appt-1',
      organizationalUnitId: 'unit-hc',
      organizationalUnitCode: 'HEALTH_CENTER',
      organizationalUnitNameAr: 'المركز الصحي الجامعي',
      organizationalUnitNameEn: 'Health Center',
      unitType: 'Medical Center',
      officerUserId: 'cand-samer',
      officerEmployeeNumber: '48920',
      officerFullNameAr: 'د. سامر خالد',
      officerFullNameEn: 'Dr. Samer Khaled',
      officerEmail: 'samer@zu.edu.jo',
      effectiveFromUtc: '2026-11-21T10:00:00Z',
      appointmentStatus: 'Active',
      reason: 'تكليف أولي لمتابعة شؤون الجودة'
    };

    const historyRows: AppointmentHistory[] = [
      {
        id: 'appt-2',
        organizationalUnitId: 'unit-hc',
        previousOfficerUserId: 'cand-samer',
        previousOfficerEmployeeNumber: '48920',
        previousOfficerNameAr: 'د. سامر خالد',
        newOfficerUserId: 'cand-tariq',
        newOfficerEmployeeNumber: '42015',
        newOfficerNameAr: 'د. طارق الحنيطي',
        appointedByNameAr: 'د. أحمد الزعبي',
        appointmentStatus: 'Terminated',
        effectiveFromUtc: '2026-11-21T10:05:00Z',
        effectiveToUtc: '2026-11-21T10:10:00Z',
        reason: 'استبدال إداري',
        terminationReason: 'إنهاء تكليف انتهاء المهمة'
      },
      {
        id: 'appt-1',
        organizationalUnitId: 'unit-hc',
        previousOfficerUserId: null,
        previousOfficerEmployeeNumber: null,
        previousOfficerNameAr: null,
        newOfficerUserId: 'cand-samer',
        newOfficerEmployeeNumber: '48920',
        newOfficerNameAr: 'د. سامر خالد',
        appointedByNameAr: 'د. أحمد الزعبي',
        appointmentStatus: 'Superceded',
        effectiveFromUtc: '2026-11-21T10:00:00Z',
        effectiveToUtc: '2026-11-21T10:05:00Z',
        reason: 'تكليف أولي لمتابعة شؤون الجودة',
        terminationReason: null
      }
    ];

    vi.mocked(api.appointQualityOfficer).mockResolvedValue({
      id: 'appt-1',
      organizationalUnitId: 'unit-hc',
      newOfficerNameAr: 'د. سامر خالد',
      appointedByNameAr: 'د. أحمد الزعبي',
      appointmentStatus: 'Active',
      effectiveFromUtc: '2026-11-21T10:00:00Z',
      reason: 'تكليف أولي لمتابعة شؤون الجودة'
    });
    vi.mocked(api.fetchAppointmentHistory).mockResolvedValue(historyRows);

    render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('nav-governance-tab')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTestId('nav-governance-tab'));

    await waitFor(() => {
      expect(screen.getByTestId('nav-submission-officer-tab')).toBeInTheDocument();
      expect(screen.getByTestId('nav-quality-officers-tab')).toBeInTheDocument();
    });

    // HC Submission Officer tab stays separate from Quality Officers tab
    fireEvent.click(screen.getByTestId('nav-submission-officer-tab'));
    await waitFor(() => {
      expect(screen.getByTestId('hc-rep-section')).toBeInTheDocument();
    });
    expect(screen.queryByTestId('qo-management-section')).toBeNull();

    // Open Quality Officers tab and appoint candidate
    fireEvent.click(screen.getByTestId('nav-quality-officers-tab'));
    await waitFor(() => {
      expect(screen.getByTestId('qo-management-section')).toBeInTheDocument();
      expect(screen.getByTestId('qo-unit-card-HEALTH_CENTER')).toBeInTheDocument();
    });

    vi.mocked(api.fetchQualityOfficers).mockResolvedValueOnce([activeHcItem]);
    fireEvent.click(screen.getByTestId('qo-appoint-btn-HEALTH_CENTER'));
    await waitFor(() => {
      expect(screen.getByTestId('qo-appoint-modal')).toBeInTheDocument();
      expect(screen.getByTestId('qo-candidate-select')).toBeInTheDocument();
    });

    fireEvent.change(screen.getByTestId('qo-candidate-select'), { target: { value: 'cand-samer' } });
    fireEvent.change(screen.getByTestId('qo-reason-input'), { target: { value: 'تكليف أولي لمتابعة شؤون الجودة' } });
    fireEvent.click(screen.getByTestId('qo-submit-appoint-btn'));

    await waitFor(() => {
      expect(api.appointQualityOfficer).toHaveBeenCalledWith({
        organizationalUnitId: 'unit-hc',
        newOfficerUserId: 'cand-samer',
        reason: 'تكليف أولي لمتابعة شؤون الجودة'
      });
      expect(screen.getByTestId('qo-replace-btn-HEALTH_CENTER')).toBeInTheDocument();
      expect(screen.getByTestId('qo-remove-btn-HEALTH_CENTER')).toBeInTheDocument();
    });

    // View preserved appointment history
    fireEvent.click(screen.getByTestId('qo-history-btn-HEALTH_CENTER'));
    await waitFor(() => {
      expect(screen.getByTestId('qo-history-modal')).toBeInTheDocument();
      expect(screen.getByTestId('qo-history-item-Terminated')).toBeInTheDocument();
      expect(screen.getByTestId('qo-history-item-Superceded')).toBeInTheDocument();
    });
  });

  it('2. Organizational Units tree and table do not expose operational QO assignment column', async () => {
    render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('nav-directory-tab')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTestId('nav-directory-tab'));
    await waitFor(() => {
      expect(screen.getByTestId('nav-units-hierarchy-tab')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTestId('nav-units-hierarchy-tab'));

    await waitFor(() => {
      expect(screen.getByText('المركز الصحي الجامعي')).toBeInTheDocument();
    });

    // In V1, QO is out of operational scope; column header and assignments are not displayed
    expect(screen.queryByText('مسؤول الجودة المعيّن')).toBeNull();
    expect(screen.queryByText('Assigned Quality Officer')).toBeNull();
  });

  it('3. Quality Officer-only account is rejected from operational UI with out-of-scope banner', async () => {
    vi.mocked(api.getCurrentUser).mockReturnValue({
      id: 'qo-user-id',
      username: 'qo.it',
      fullNameAr: 'م. عمر العبادي',
      fullNameEn: 'Omar Abbadi',
      email: 'omar@zu.edu.jo',
      roles: ['ROLE_QUALITY_OFFICER']
    });

    render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('non-operational-landing')).toBeInTheDocument();
    });

    expect(screen.getByText(/الحساب غير مفعّل للعمليات التشغيلية في V1/)).toBeInTheDocument();
    expect(screen.getByText(/ROLE_QUALITY_OFFICER/)).toBeInTheDocument();
    // Dashboard metrics and operational actions are not shown
    expect(screen.queryByText('عمليات التدقيق الجارية')).toBeNull();
  });

  it('4. Lead Auditor-only account is rejected from operational UI with out-of-scope banner', async () => {
    vi.mocked(api.getCurrentUser).mockReturnValue({
      id: 'la-user-id',
      username: 'la.user',
      fullNameAr: 'د. طارق الحنيطي',
      fullNameEn: 'Dr. Tareq Hneiti',
      email: 'tareq@zu.edu.jo',
      roles: ['ROLE_LEAD_AUDITOR']
    });

    render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('non-operational-landing')).toBeInTheDocument();
    });

    expect(screen.getByText(/الحساب غير مفعّل للعمليات التشغيلية في V1/)).toBeInTheDocument();
    expect(screen.getByText(/ROLE_LEAD_AUDITOR/)).toBeInTheDocument();
    expect(screen.queryByText('عمليات التدقيق الجارية')).toBeNull();
  });

  it('5. Pure Health Center Submission Officer lands on Health Center Submissions Workspace', async () => {
    vi.mocked(api.getCurrentUser).mockReturnValue({
      id: 'hc-rep-user-id',
      username: 'hc.rep',
      fullNameAr: 'أ. ليان أحمد',
      fullNameEn: 'Layan Ahmad',
      email: 'layan@zu.edu.jo',
      roles: ['ROLE_HEALTH_CENTER_REP']
    });

    render(<App />);

    await waitFor(() => {
      expect(screen.getByText(/بوابة المكلّف برفع تقارير المركز الصحي/)).toBeInTheDocument();
    });

    // QM dashboard and audit actions are not rendered for submission officer
    expect(screen.queryByText('لوحة تحكم مدير الجودة')).toBeNull();
    expect(screen.queryByText('جدولة أول تدقيق الآن')).toBeNull();
  });
});
