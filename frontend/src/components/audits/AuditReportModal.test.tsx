import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { AuditReportModal } from './AuditReportModal';
import type { AuditItem, OfficialAuditReportDto } from '../../types/api';
import * as api from '../../services/api';

vi.mock('../../services/api', () => ({
  fetchOfficialAuditReport: vi.fn(),
  previewOfficialAuditReportWithOverrides: vi.fn(),
  finalizeOfficialAuditReport: vi.fn(),
  exportOfficialAuditReport: vi.fn(),
  fetchAuditChecklistWorkspace: vi.fn().mockResolvedValue(null),
  addOfficialReportRecommendation: vi.fn(),
  deleteOfficialReportRecommendation: vi.fn()
}));

const sampleAudit: AuditItem = {
  id: 'audit-rep-1',
  organizationalUnitId: 'unit-hc',
  organizationalUnitCode: 'HEALTH_CENTER',
  organizationalUnitNameAr: 'المركز الصحي',
  organizationalUnitNameEn: 'Health Center',
  isoStandardId: 'std-1',
  standardCode: 'ISO_21001_2018',
  auditCycleId: 'cycle-1',
  startDate: '2026-11-01',
  endDate: '2026-11-30',
  currentStatus: 'InExecution',
  leadAuditorUserId: 'qm-1',
  leadAuditorNameAr: 'د. مدير الجودة'
};

const sampleReport: OfficialAuditReportDto = {
  reportNumber: 'ZU-REP-2026-001',
  reportStatus: 'DraftPreview',
  generatedAtUtc: '2026-11-14T12:00:00Z',
  generatedByNameAr: 'د. مدير الجودة',
  audit: {
    ...sampleAudit,
    standardTitleAr: 'معيار 21001',
    standardTitleEn: 'ISO 21001',
    transitionHistory: []
  },
  totalCatalogRequirements: 5,
  classifiedRequirementsCount: 5,
  applicableRequirementsCount: 5,
  notApplicableRequirementsCount: 0,
  totalEvidenceDocuments: 2,
  activePassedEvidenceVersions: 2,
  pendingScanEvidenceVersions: 0,
  failedOrQuarantinedVersions: 0,
  sufficientMappingsCount: 5,
  applicablePolicies: [],
  officialFindings: [
    {
      findingId: 'obs-1',
      requirementCode: 'A01-Q01',
      clauseNumber: '6.1',
      findingType: 'Observation',
      severity: 'Low',
      status: 'Open',
      description: 'Observation routed strictly to Section 6.',
      createdAtUtc: '2026-11-14T11:00:00Z'
    }
  ],
  reviewedAiDrafts: [],
  evidenceCoveragePercentage: 100,
  overallStatementAr: 'بيان التقرير',
  section1GeneralInfo: {
    auditedEntityAr: 'المركز الصحي',
    auditedEntityEn: 'Health Center',
    auditedEntityCode: 'HEALTH_CENTER',
    auditTypeCode: 'Periodic',
    auditTypeAr: 'تدقيق دوري',
    auditTypeEn: 'Periodic',
    auditStartDate: '2026-11-01',
    auditEndDate: '2026-11-30',
    auditorNameAr: 'د. مدير الجودة',
    auditorNameEn: 'QM',
    referenceStandardAr: 'ISO 21001',
    referenceStandardEn: 'ISO 21001',
    manualReferenceNoteAr: '',
    manualReferenceNoteEn: '',
    reportNumber: 'ZU-REP-2026-001',
    auditCycleCode: '2026',
    currentAuditStatus: 'InExecution'
  },
  section5NonConformities: [],
  section6OpportunitiesForImprovement: [
    {
      index: 1,
      areaAr: 'A01-Q01',
      areaEn: 'A01-Q01',
      observation: 'Observation routed strictly to Section 6.',
      impactAr: 'تحسيني',
      impactEn: 'Improvement',
      sourceCitation: 'Finding'
    }
  ],
  section7Recommendations: [
    {
      index: 1,
      recommendationId: 'rec-1',
      checklistQuestionCode: 'A01-Q01',
      recommendationAr: 'توصية مستقلة أولى بدون عدم مطابقة.',
      recommendationEn: 'First standalone recommendation with 0 NCs.',
      actionTypeAr: 'توصية',
      actionTypeEn: 'Recommendation',
      responsibleAr: 'المركز الصحي',
      responsibleEn: 'Health Center',
      timeline: '30 يوم',
      provenance: 'ManualStandalone'
    }
  ],
  section8OverallAssessment: {
    complianceLevelAr: 'ممتثل جزئياً',
    complianceLevelEn: 'PartiallyCompliant',
    institutionalRatingAr: 'مقبول',
    institutionalRatingEn: 'Acceptable',
    workflowClosureStatusAr: 'قيد التنفيذ',
    workflowClosureStatusEn: 'InProgress',
    compliancePercentage: 70,
    compliancePercentageDisplayAr: '70%',
    compliancePercentageDisplayEn: '70%',
    riskLevelAr: 'متوسط',
    riskLevelEn: 'Medium',
    thresholdPolicyNoteAr: '',
    thresholdPolicyNoteEn: '',
    hasIncompleteData: false,
    dataCompletenessNoteAr: '',
    dataCompletenessNoteEn: ''
  },
  section10Approvals: {
    signatures: [
      {
        roleAr: 'القائم بالتدقيق (المدقق)',
        roleEn: 'Auditor',
        nameAr: 'د. مدير الجودة',
        nameEn: 'QM',
        signOffStatusAr: 'موقّع',
        signOffStatusEn: 'Signed'
      },
      {
        roleAr: 'ممثل الجهة الخاضعة للتدقيق (ممثل الجهة)',
        roleEn: 'Entity Representative',
        nameAr: 'لم يُحدد بعد',
        nameEn: 'Pending',
        signOffStatusAr: 'بانتظار الاعتماد',
        signOffStatusEn: 'Pending'
      }
    ],
    advisoryBoundaryNoticeAr: 'استشاري فقط',
    advisoryBoundaryNoticeEn: 'Advisory only'
  },
  checklistAppendix: {
    checklistId: 'chk-1',
    checklistCode: 'ZU-IA-BOOK-2026',
    checklistVersion: '2026.1',
    titleAr: 'ملحق قائمة التحقق',
    titleEn: 'Checklist Appendix',
    totalDomains: 13,
    sharedDomainsCount: 9,
    unitSpecificDomainsCount: 4,
    totalQuestions: 31,
    assessedCount: 1,
    compliantCount: 1,
    nonCompliantCount: 0,
    notAssessedCount: 30,
    totalRequiredEvidenceItems: 36,
    coveredRequiredEvidenceItems: 1,
    authorizationGateStatus: 'AuthorizedByReference',
    authorizationProgrammeRef: 'ZU-PRG-2026-Q4',
    authorizationCycleLabel: '2026/2027',
    authorizationProvenanceStatus: 'QmAttestedWithSupportingDocument',
    historicalReferenceCode: 'TOP-0365',
    completenessNoticeAr: '30 سؤالاً ما زالت غير مقيّمة (NotAssessed).',
    completenessNoticeEn: '30 questions remain NotAssessed.',
    items: [
      {
        sequenceGlobal: 1,
        domainCode: 'A01',
        domainScope: 'Shared',
        domainTitleAr: 'التخطيط',
        domainTitleEn: 'Planning',
        questionCode: 'A01-Q01',
        questionTextAr: 'هل توجد خطة سنوية معتمدة؟',
        questionTextEn: 'Approved annual plan?',
        assessmentStatus: 'مطابق',
        evidenceSummary: 'A01-E01: Verified',
        findingsSummary: ''
      }
    ]
  }
};

describe('DEV-07 AuditReportModal Remediation Tests', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.fetchOfficialAuditReport).mockResolvedValue(sampleReport);
    vi.mocked(api.previewOfficialAuditReportWithOverrides).mockResolvedValue(sampleReport);
  });

  it('keeps Section 5 strictly free of Observations, displays 5-tier Acceptable grade, Section 10 book roles, and Checklist Appendix', async () => {
    render(
      <AuditReportModal
        isOpen={true}
        onClose={vi.fn()}
        audit={sampleAudit}
        isRtl={true}
        isQualityManager={true}
      />
    );

    await waitFor(() => expect(screen.getByText(/ZU-REP-2026-001/)).toBeInTheDocument());

    // Section 5 shows 0 NCs even though 1 Observation exists in officialFindings
    expect(screen.getByText(/5\. حالات عدم المطابقة \(0\)/)).toBeInTheDocument();
    expect(screen.getByText(/Observation routed strictly to Section 6/)).toBeInTheDocument();

    // Section 7 renders standalone recommendation
    expect(screen.getByText(/توصية مستقلة أولى بدون عدم مطابقة/)).toBeInTheDocument();

    // Section 8 displays 5-tier scale grade
    expect(screen.getAllByText('مقبول').length).toBeGreaterThan(0);

    // Section 10 displays Zarqa book signatory roles
    expect(screen.getByText(/ممثل الجهة/)).toBeInTheDocument();

    // Checklist Appendix renders
    expect(screen.getByText(/ملحق قائمة التحقق المؤسسية \(13 مجالاً · 1\/31 مُقيّمة\)/)).toBeInTheDocument();
  });

  it('submits standalone Section 7 recommendation via addOfficialReportRecommendation', async () => {
    vi.mocked(api.addOfficialReportRecommendation).mockResolvedValue({
      index: 2,
      recommendationId: 'rec-2',
      recommendationAr: 'توصية جديدة للتقرير الرسمي',
      recommendationEn: 'New official report recommendation',
      actionTypeAr: 'توصية',
      actionTypeEn: 'Recommendation',
      responsibleAr: 'المركز الصحي',
      responsibleEn: 'Health Center',
      timeline: '30 يوم',
      provenance: 'ManualStandalone'
    });

    render(
      <AuditReportModal
        isOpen={true}
        onClose={vi.fn()}
        audit={sampleAudit}
        isRtl={false}
        isQualityManager={true}
      />
    );

    await waitFor(() => screen.getByPlaceholderText(/Recommendation text in Arabic/i));

    fireEvent.change(screen.getByPlaceholderText(/Recommendation text in Arabic/i), {
      target: { value: 'توصية جديدة لاختبار الواجهة' }
    });
    fireEvent.click(screen.getByRole('button', { name: /Add Recommendation/i }));

    await waitFor(() => {
      expect(api.addOfficialReportRecommendation).toHaveBeenCalledWith(
        'audit-rep-1',
        expect.objectContaining({ recommendationAr: 'توصية جديدة لاختبار الواجهة' })
      );
    });
  });

  it('disables Finalize button and displays authorization warning when gate is DiagnosticPreAuditOnly', async () => {
    vi.mocked(api.fetchOfficialAuditReport).mockResolvedValue({
      ...sampleReport,
      checklistAppendix: {
        ...sampleReport.checklistAppendix!,
        authorizationGateStatus: 'DiagnosticPreAuditOnly',
        authorizationProgrammeRef: undefined
      }
    });

    render(
      <AuditReportModal
        isOpen={true}
        onClose={vi.fn()}
        audit={sampleAudit}
        isRtl={false}
        isQualityManager={true}
      />
    );

    const warning = await screen.findByTestId('report-auth-gate-warning');
    expect(warning).toHaveTextContent(/Diagnostic Pre-Audit Only/i);
    const finalizeBtn = screen.getByRole('button', { name: /Finalize Official Report/i });
    expect(finalizeBtn).toBeDisabled();
  });

  it('disables Finalize button when provenance is unverified or cycle mismatches active cycle 2026/2027', async () => {
    vi.mocked(api.fetchOfficialAuditReport).mockResolvedValue({
      ...sampleReport,
      checklistAppendix: {
        ...sampleReport.checklistAppendix!,
        authorizationGateStatus: 'AuthorizedByReference',
        authorizationProvenanceStatus: 'ReferenceEnteredPendingEvidence',
        authorizationCycleLabel: '2025/2026'
      }
    });

    render(
      <AuditReportModal
        isOpen={true}
        onClose={vi.fn()}
        audit={sampleAudit}
        isRtl={false}
        isQualityManager={true}
      />
    );

    const warning = await screen.findByTestId('report-auth-gate-warning');
    expect(warning).toHaveTextContent(/QmAttestedWithSupportingDocument/i);
    const finalizeBtn = screen.getByRole('button', { name: /Finalize Official Report/i });
    expect(finalizeBtn).toBeDisabled();
  });
});

