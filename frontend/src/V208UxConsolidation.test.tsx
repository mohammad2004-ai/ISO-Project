import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { SystemConfigurationView } from './components/governance/SystemConfigurationView';
import { PolicyManagerView } from './components/policies/PolicyManagerView';
import { QmCommandCenter } from './components/dashboard/QmCommandCenter';
import * as api from './services/api';
import type { DashboardMetrics, OrganizationalUnit, PolicyDto } from './types/api';

vi.mock('./services/api', () => ({
  fetchDetailedHealth: vi.fn().mockResolvedValue({
    status: 'Healthy',
    database: 'Connected',
    environment: 'Development',
    aiEnabled: true,
    activeAcademicCycle: '2026/2027',
  }),
  runV2CatalogueImportDryRun: vi.fn(),
  runLegacyBackfillDryRun: vi.fn(),
  fetchPolicies: vi.fn(),
  fetchPolicyById: vi.fn(),
  createPolicy: vi.fn(),
  updatePolicy: vi.fn(),
  archivePolicy: vi.fn(),
  fetchIsoRequirements: vi.fn(),
  linkPolicyToAudit: vi.fn(),
  unlinkPolicyFromAudit: vi.fn(),
  uploadPolicyDocument: vi.fn(),
  downloadPolicyDocument: vi.fn(),
  fetchV2InstitutionalOverview: vi.fn(),
  searchV2Institutional: vi.fn(),
  fetchV2Findings: vi.fn(),
  fetchV2EvidenceOverview: vi.fn(),
  fetchV2Reports: vi.fn(),
}));

describe('TASK V2-08 — UX Consolidation & Truthful Governance Tests', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('SystemConfigurationView separates structural validation from bilingual content readiness', async () => {
    vi.mocked(api.runV2CatalogueImportDryRun).mockResolvedValue({
      sourceJsonPath: 'source.json',
      sourceJsonSha256: '92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a',
      sourceCatalogueId: 'ZU-V2',
      sourcePdfFileName: 'guide.pdf',
      sourcePdfSha256: 'b739',
      targetChecklistCode: 'ZU_OFFICIAL_INTERNAL_AUDIT_BOOK',
      targetVersion: '2.0',
      sourceValidationPassed: true,
      validationErrors: [],
      commonDomainsCount: 9,
      commonQuestionsCount: 24,
      commonEvidenceItemsCount: 28,
      entitySpecificDomainsCount: 30,
      entitySpecificQuestionsCount: 48,
      entitySpecificEvidenceItemsCount: 55,
      uniqueDomainsCount: 39,
      uniqueQuestionsCount: 72,
      uniqueEvidenceItemsCount: 83,
      questionsWithMissingEnTranslation: 72,
      evidenceItemsWithMissingEnTranslation: 83,
      activationGatePassed: false,
      activationGateBlockingReasons: ['AUDIT_GATE_NOT_ALL_ALREADY_BOUND'],
      v2AlreadyActiveAndExactMatch: false,
      dryRunFingerprint: 'fp-v2-1234567890abcdef',
    });

    render(<SystemConfigurationView isRtl={false} isQualityManager={true} />);

    fireEvent.click(screen.getByTestId('btn-v2-import-dry-run'));
    await waitFor(() => {
      expect(screen.getByTestId('v2-import-dry-run-result')).toBeInTheDocument();
      expect(screen.getByText('Structural & Source Validation (Inspection Only)')).toBeInTheDocument();
      expect(screen.getByText('Bilingual Content Readiness (Arabic / English)')).toBeInTheDocument();
      expect(screen.getByText('Domains: 39 · Questions: 72 · Evidence: 83')).toBeInTheDocument();
      expect(screen.getByText('Questions pending English translation: 72 of 72')).toBeInTheDocument();
    });
  });

  it('PolicyManagerView supports university-wide unit filtering and explicit non-HC policy creation', async () => {
    const units: OrganizationalUnit[] = [
      {
        id: 'u-hc',
        code: 'HEALTH_CENTER',
        nameAr: 'المركز الصحي الجامعي',
        nameEn: 'University Health Center',
        unitType: 'ServiceUnit',
        isActive: true,
        isV1PilotEnabled: true,
        parentUnitId: null,
      },
      {
        id: 'u-it',
        code: 'FAC_IT',
        nameAr: 'كلية تكنولوجيا المعلومات',
        nameEn: 'Faculty of Information Technology',
        unitType: 'AcademicFaculty',
        isActive: true,
        isV1PilotEnabled: false,
        parentUnitId: null,
      },
    ];

    const hcPolicy: PolicyDto = {
      id: 'p-1',
      policyCode: 'POL-HC-01',
      titleAr: 'سياسة مكافحة العدوى',
      titleEn: 'Infection Control Policy',
      category: 'HealthSafety',
      unitCode: 'HEALTH_CENTER',
      unitNameAr: 'المركز الصحي الجامعي',
      unitNameEn: 'University Health Center',
      isoClauseReference: '7.1.3',
      version: '1.0',
      versionLabel: '1.0',
      status: 'Active',
      lifecycleStatus: 'Active',
      effectiveDate: '2026-01-01',
      reviewDueDate: null,
      ownerNameAr: 'د. أحمد',
      ownerNameEn: 'Dr. Ahmad',
      summaryAr: 'ملخص',
      summaryEn: null,
      documentReference: null,
      attachmentCount: 0,
      linkedAuditCount: 0,
      createdAtUtc: '2026-01-01T00:00:00Z',
      updatedAtUtc: '2026-01-01T00:00:00Z',
    };

    const itPolicy: PolicyDto = {
      ...hcPolicy,
      id: 'p-2',
      policyCode: 'POL-IT-01',
      titleAr: 'سياسة أمن المختبرات',
      titleEn: 'Lab Security Policy',
      unitCode: 'FAC_IT',
      unitNameAr: 'كلية تكنولوجيا المعلومات',
      unitNameEn: 'Faculty of Information Technology',
    };

    vi.mocked(api.fetchPolicies).mockResolvedValue([hcPolicy, itPolicy]);
    vi.mocked(api.fetchIsoRequirements).mockResolvedValue([]);
    vi.mocked(api.createPolicy).mockResolvedValue({
      ...itPolicy,
      versionNumber: 1,
      versions: [],
      attachments: [],
      linkedAudits: [],
    });

    const { container } = render(<PolicyManagerView isQualityManager={true} isRtl={false} units={units} />);

    await waitFor(() => {
      expect(api.fetchPolicies).toHaveBeenCalledWith({
        unitCode: undefined,
        status: undefined,
        category: undefined,
        search: undefined,
      });
    });

    fireEvent.change(screen.getByTestId('policy-unit-filter'), { target: { value: 'FAC_IT' } });
    await waitFor(() => {
      expect(api.fetchPolicies).toHaveBeenLastCalledWith({
        unitCode: 'FAC_IT',
        status: undefined,
        category: undefined,
        search: undefined,
      });
    });

    fireEvent.click(screen.getByRole('button', { name: /Add Policy \/ Procedure/i }));
    fireEvent.change(screen.getByPlaceholderText('ZU-HC-POL-001'), { target: { value: 'POL-IT-02' } });
    fireEvent.change(screen.getByTestId('policy-form-unit-select'), { target: { value: 'FAC_IT' } });
    const requiredInputs = container.querySelectorAll('form input[required]');
    fireEvent.change(requiredInputs[2], { target: { value: 'سياسة كلية تكنولوجيا المعلومات' } });
    fireEvent.click(screen.getByRole('button', { name: /Save Policy/i }));

    await waitFor(() => {
      expect(api.createPolicy).toHaveBeenCalledWith(
        expect.objectContaining({
          policyCode: 'POL-IT-02',
          unitCode: 'FAC_IT',
        })
      );
    });
  });

  it('QmCommandCenter shows truthful entity statuses and unified urgent action items', async () => {
    vi.mocked(api.fetchV2InstitutionalOverview).mockResolvedValue({
      totalSupportedEntities: 2,
      totalColleges: 1,
      totalAdminAndServiceEntities: 1,
      activeAudits: 1,
      draftAudits: 0,
      auditsAwaitingAction: 1,
      auditsInProgress: 0,
      completedAudits: 0,
      institutionalComplianceRate: 50,
      pendingSubmissions: 0,
      incomingSubmissions: 0,
      pendingReviews: 0,
      verifiedEvidence: 1,
      missingEvidence: 1,
      openFindings: 1,
      correctiveActionsInProgress: 1,
      overdueCorrectiveActions: 0,
      policiesCount: 2,
      auditsByStatus: {
        draft: 0,
        ready: 0,
        evidenceCollection: 0,
        assessment: 0,
        qualityReview: 0,
        correctiveActions: 1,
        capPlanRequired: 0,
        readyForClosure: 0,
        closed: 0,
      },
      submissions: {
        totalRequests: 0,
        pendingUnitAction: 0,
        incomingSubmittedForReview: 0,
        underReview: 0,
        returnedForCorrection: 0,
        acceptedForAuditReview: 0,
      },
      entities: [
        {
          unitId: 'u-it',
          code: 'FAC_IT',
          nameAr: 'كلية تكنولوجيا المعلومات',
          nameEn: 'Faculty of Information Technology',
          unitType: 'AcademicFaculty',
          experienceCode: 'COLLEGES',
          category: 'College',
          isActive: true,
          operationalStatus: 'Ready',
          activeAuditCount: 0,
          draftAuditCount: 0,
          completedAuditCount: 0,
          totalAuditCount: 0,
          pendingSubmissionCount: 0,
          incomingSubmissionCount: 0,
          openFindingsCount: 0,
          overdueFindingsCount: 0,
          outstandingCapCount: 0,
          verifiedEvidenceCount: 0,
          missingEvidenceCount: 0,
          policiesCount: 0,
          lastActivityAtUtc: null,
          lastActivitySummaryAr: null,
          lastActivitySummaryEn: null,
        },
        {
          unitId: 'u-hc',
          code: 'HEALTH_CENTER',
          nameAr: 'المركز الصحي الجامعي',
          nameEn: 'University Health Center',
          unitType: 'ServiceUnit',
          experienceCode: 'HEALTH_CENTER',
          category: 'AdminService',
          isActive: true,
          operationalStatus: 'CorrectiveAction',
          activeAuditCount: 1,
          draftAuditCount: 0,
          completedAuditCount: 0,
          totalAuditCount: 1,
          pendingSubmissionCount: 0,
          incomingSubmissionCount: 0,
          openFindingsCount: 1,
          overdueFindingsCount: 0,
          outstandingCapCount: 1,
          verifiedEvidenceCount: 1,
          missingEvidenceCount: 1,
          policiesCount: 2,
          lastActivityAtUtc: '2026-11-01T00:00:00Z',
          lastActivitySummaryAr: 'إجراءات تصحيحية',
          lastActivitySummaryEn: 'Corrective Action',
        },
      ],
      recentlyCompletedActivities: [],
    });
    vi.mocked(api.fetchV2Findings).mockResolvedValue([]);
    vi.mocked(api.fetchV2EvidenceOverview).mockResolvedValue({
      totalAuditsWithEvidence: 0,
      totalSubmittedItems: 0,
      totalApprovedItems: 0,
      totalPendingReviewItems: 0,
      totalRejectedItems: 0,
      totalUploadedFiles: 0,
      audits: [],
    });
    vi.mocked(api.fetchV2Reports).mockResolvedValue([]);

    const onUrgentReview = vi.fn();
    const legacyMetrics: DashboardMetrics = {
      overallComplianceScore: 80,
      institutionalComplianceRate: 80,
      totalActiveAudits: 1,
      pendingCorrectiveActionsCount: 1,
      completedAuditsCount: 0,
      auditsByStatus: {
        draft: 0,
        ready: 0,
        evidenceCollection: 0,
        assessment: 0,
        qualityReview: 0,
        correctiveActions: 1,
        capPlanRequired: 0,
        readyForClosure: 0,
        closed: 0,
      },
      urgentActionItems: [
        {
          auditId: 'audit-hc-1',
          auditCode: 'AUD-HC-001',
          unitNameAr: 'المركز الصحي الجامعي',
          unitNameEn: 'University Health Center',
          status: 'CorrectiveAction',
          scheduledDateUtc: '2026-11-01T00:00:00Z',
        },
      ],
      domainSummaries: [],
    };

    render(
      <QmCommandCenter
        isRtl={false}
        audits={[]}
        legacyMetrics={legacyMetrics}
        onUrgentReview={onUrgentReview}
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
      expect(screen.getByText('No Active Audits')).toBeInTheDocument();
      expect(screen.getByText('Corrective Action Due')).toBeInTheDocument();
      expect(screen.getByTestId('qm-urgent-actions-panel')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('urgent-review-btn-audit-hc-1'));
    expect(onUrgentReview).toHaveBeenCalledWith(legacyMetrics.urgentActionItems[0]);
  });
});
