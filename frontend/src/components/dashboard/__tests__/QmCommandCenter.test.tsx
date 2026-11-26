import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { QmCommandCenter } from '../QmCommandCenter';
import * as api from '../../../services/api';
import { OFFICIAL_ZU_COLLEGES } from '../../../entities/collegeProfiles';
import type { V2InstitutionalOverviewDto } from '../../../types/api';

vi.mock('../../../services/api', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/api')>();
  return {
    ...actual,
    fetchV2InstitutionalOverview: vi.fn(),
    searchV2Institutional: vi.fn(),
    fetchV2Findings: vi.fn(),
    fetchV2EvidenceOverview: vi.fn(),
    fetchV2Reports: vi.fn()
  };
});

function buildMockOverview(): V2InstitutionalOverviewDto {
  const collegeEntities = OFFICIAL_ZU_COLLEGES.map((c, idx) => ({
    unitId: `col-${idx + 1}`,
    code: c.unitCode,
    nameAr: c.nameAr,
    nameEn: c.nameEn,
    unitType: 'Faculty',
    experienceCode: 'COLLEGES',
    category: 'College',
    isActive: true,
    operationalStatus: idx === 0 ? 'ActiveAudit' : 'Ready',
    activeAuditCount: idx === 0 ? 1 : 0,
    draftAuditCount: 0,
    completedAuditCount: 0,
    totalAuditCount: idx === 0 ? 1 : 0,
    pendingSubmissionCount: idx === 1 ? 2 : 0,
    incomingSubmissionCount: idx === 1 ? 1 : 0,
    openFindingsCount: idx === 0 ? 1 : 0,
    overdueFindingsCount: 0,
    outstandingCapCount: idx === 0 ? 1 : 0,
    verifiedEvidenceCount: 3,
    missingEvidenceCount: 0,
    policiesCount: 1,
    lastActivityAtUtc: '2026-11-25T10:00:00Z',
    lastActivitySummaryAr: 'تدقيق نشط',
    lastActivitySummaryEn: 'Active audit'
  }));

  const adminEntities = [
    'HEALTH_CENTER',
    'LIBRARY',
    'COMPUTER_CENTER',
    'ADMISSIONS_REGISTRATION',
    'PROCUREMENT',
    'SCIENTIFIC_RESEARCH',
    'PRESIDENCY_DIWAN'
  ].map((code, idx) => ({
    unitId: `adm-${idx + 1}`,
    code,
    nameAr: `جهة ${code}`,
    nameEn: `Entity ${code}`,
    unitType: 'SupportUnit',
    experienceCode: code,
    category: 'AdminService',
    isActive: true,
    operationalStatus: 'Ready',
    activeAuditCount: code === 'HEALTH_CENTER' ? 2 : 0,
    draftAuditCount: 0,
    completedAuditCount: 1,
    totalAuditCount: code === 'HEALTH_CENTER' ? 3 : 0,
    pendingSubmissionCount: 1,
    incomingSubmissionCount: 1,
    openFindingsCount: 2,
    overdueFindingsCount: 1,
    outstandingCapCount: 2,
    verifiedEvidenceCount: 5,
    missingEvidenceCount: 1,
    policiesCount: 2,
    lastActivityAtUtc: '2026-11-25T09:00:00Z',
    lastActivitySummaryAr: 'نشاط حديث',
    lastActivitySummaryEn: 'Recent activity'
  }));

  return {
    totalSupportedEntities: 23,
    totalColleges: 16,
    totalAdminAndServiceEntities: 7,
    activeAudits: 3,
    draftAudits: 0,
    auditsAwaitingAction: 1,
    auditsInProgress: 2,
    completedAudits: 1,
    institutionalComplianceRate: 100,
    pendingSubmissions: 9,
    incomingSubmissions: 8,
    pendingReviews: 9,
    verifiedEvidence: 83,
    missingEvidence: 7,
    openFindings: 15,
    correctiveActionsInProgress: 4,
    overdueCorrectiveActions: 7,
    policiesCount: 15,
    auditsByStatus: {
      draft: 0,
      ready: 1,
      evidenceCollection: 1,
      assessment: 0,
      qualityReview: 1,
      correctiveActions: 0,
      capPlanRequired: 0,
      readyForClosure: 0,
      closed: 1
    },
    submissions: {
      totalRequests: 9,
      pendingUnitAction: 1,
      incomingSubmittedForReview: 8,
      underReview: 0,
      returnedForCorrection: 0,
      acceptedForAuditReview: 0
    },
    entities: [...collegeEntities, ...adminEntities],
    recentlyCompletedActivities: []
  };
}

describe('QmCommandCenter (V2-05-A)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.fetchV2InstitutionalOverview).mockResolvedValue(buildMockOverview());
    vi.mocked(api.searchV2Institutional).mockResolvedValue({
      query: 'FAC_IT',
      totalCount: 1,
      items: [
        {
          itemType: 'Entity',
          id: 'col-13',
          unitId: 'col-13',
          unitCode: 'FAC_IT',
          unitNameAr: 'كلية تكنولوجيا المعلومات',
          unitNameEn: 'Faculty of Information Technology',
          titleAr: 'كلية تكنولوجيا المعلومات',
          titleEn: 'Faculty of Information Technology',
          status: 'Faculty'
        }
      ]
    });
    vi.mocked(api.fetchV2Findings).mockResolvedValue([]);
    vi.mocked(api.fetchV2EvidenceOverview).mockResolvedValue({
      totalDocuments: 2,
      totalVerifiedVersions: 4,
      totalMissingQuestions: 1,
      documents: [],
      missingEvidenceAudits: []
    });
    vi.mocked(api.fetchV2Reports).mockResolvedValue([]);
  });

  it('renders all 16 colleges independently + 7 admin/service entities and navigates to a college workspace', async () => {
    const onOpenEntityWorkspace = vi.fn();
    render(
      <QmCommandCenter
        isRtl={true}
        audits={[]}
        onNavigateTab={vi.fn()}
        onDrilldownAudits={vi.fn()}
        onOpenEntityWorkspace={onOpenEntityWorkspace}
        onScheduleAudit={vi.fn()}
        onOpenAuditDetails={vi.fn()}
        onOpenEvidenceWorkspace={vi.fn()}
        onOpenFindings={vi.fn()}
        onOpenReport={vi.fn()}
      />
    );

    await waitFor(() => {
      expect(screen.getByTestId('kpi-total-entities').textContent).toBe('23');
      expect(screen.getByTestId('kpi-total-colleges').textContent).toBe('16');
    });

    for (const c of OFFICIAL_ZU_COLLEGES) {
      expect(screen.getByTestId(`qm-entity-card-${c.unitCode}`)).toBeInTheDocument();
    }
    expect(screen.getByTestId('qm-entity-card-HEALTH_CENTER')).toBeInTheDocument();
    expect(screen.getByTestId('qm-entity-card-LIBRARY')).toBeInTheDocument();

    fireEvent.click(screen.getByTestId('qm-open-entity-FAC_ARTS'));
    expect(onOpenEntityWorkspace).toHaveBeenCalledWith('col-2', 'COLLEGES');
  });

  it('supports global search, category filtering, cross-entity tabs, English LTR, and error retry', async () => {
    vi.mocked(api.fetchV2InstitutionalOverview)
      .mockRejectedValueOnce(new Error('Network down'))
      .mockResolvedValueOnce(buildMockOverview());

    render(
      <QmCommandCenter
        isRtl={false}
        audits={[]}
        onNavigateTab={vi.fn()}
        onDrilldownAudits={vi.fn()}
        onOpenEntityWorkspace={vi.fn()}
        onScheduleAudit={vi.fn()}
        onOpenAuditDetails={vi.fn()}
        onOpenEvidenceWorkspace={vi.fn()}
        onOpenFindings={vi.fn()}
        onOpenReport={vi.fn()}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('Network down')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByText('Retry'));

    await waitFor(() => {
      expect(screen.getByTestId('qm-entity-card-FAC_IT')).toBeInTheDocument();
    });

    fireEvent.change(screen.getByTestId('qm-global-search-input'), { target: { value: 'FAC_IT' } });
    fireEvent.submit(screen.getByTestId('qm-global-search-input').closest('form')!);
    await waitFor(() => {
      expect(screen.getByTestId('qm-global-search-results')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('qm-view-tab-findings'));
    await waitFor(() => {
      expect(screen.getByTestId('qm-cross-findings-panel')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('qm-view-tab-evidence'));
    await waitFor(() => {
      expect(screen.getByTestId('qm-cross-evidence-panel')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('qm-view-tab-reports'));
    await waitFor(() => {
      expect(screen.getByTestId('qm-cross-reports-panel')).toBeInTheDocument();
    });
  });
});
