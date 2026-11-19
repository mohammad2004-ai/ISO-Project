import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { AuditChecklistModal } from './AuditChecklistModal';
import type { AuditChecklistWorkspaceDto, AuditItem } from '../../types/api';
import * as api from '../../services/api';

vi.mock('../../services/api', () => ({
  fetchAuditChecklistWorkspace: vi.fn(),
  fetchAuditEvidenceVersions: vi.fn().mockResolvedValue([]),
  updateChecklistQuestionAssessment: vi.fn(),
  updateChecklistEvidenceObservation: vi.fn(),
  linkChecklistEvidenceVersion: vi.fn(),
  unlinkChecklistEvidenceVersion: vi.fn(),
  createChecklistQuestionFinding: vi.fn(),
  updateAuditAuthorizationGate: vi.fn(),
  fetchAuditAuthorizationGateHistory: vi.fn().mockResolvedValue([])
}));

const sampleAudit: AuditItem = {
  id: 'audit-hc-1',
  organizationalUnitId: 'unit-hc',
  organizationalUnitCode: 'HEALTH_CENTER',
  organizationalUnitNameAr: 'المركز الصحي',
  organizationalUnitNameEn: 'Health Center',
  isoStandardId: 'std-21001',
  standardCode: 'ISO_21001_2018',
  auditCycleId: 'cycle-1',
  startDate: '2026-11-01',
  endDate: '2026-11-30',
  currentStatus: 'InExecution',
  leadAuditorUserId: 'qm-1',
  leadAuditorNameAr: 'د. مدير الجودة'
};

function makeWorkspace(overrides: Partial<AuditChecklistWorkspaceDto> = {}): AuditChecklistWorkspaceDto {
  return {
    auditId: 'audit-hc-1',
    unitCode: 'HEALTH_CENTER',
    unitNameAr: 'المركز الصحي',
    unitNameEn: 'Health Center',
    auditStatus: 'InExecution',
    checklistId: 'chk-1',
    checklistCode: 'ZU-IA-BOOK-2026',
    checklistVersion: '2026.1',
    checklistTitleAr: 'قائمة التحقق المعتمدة',
    checklistTitleEn: 'Official University Checklist',
    sourceFormCode: 'F06/114',
    totalDomains: 13,
    sharedDomainsCount: 9,
    unitSpecificDomainsCount: 4,
    totalQuestions: 31,
    assessedCount: 0,
    compliantCount: 0,
    nonCompliantCount: 0,
    notAssessedCount: 31,
    assessmentCompletionPercentage: 0,
    assessedComplianceRatePercentage: null,
    totalRequiredEvidenceItems: 36,
    coveredRequiredEvidenceItems: 0,
    authorizationGate: {
      auditId: 'audit-hc-1',
      authorizationStatus: 'PendingCurrentAuthorization',
      provenanceStatus: 'Unverified',
      activeAcademicCycle: '2026/2027',
      externalVerificationSupported: false,
      historicalReferenceCode: 'TOP-0365',
      updatedAtUtc: '2026-11-14T10:00:00Z'
    },
    domains: [
      {
        domainId: 'dom-a01',
        domainCode: 'A01',
        domainScope: 'Shared',
        sequenceOrder: 1,
        titleAr: 'التخطيط',
        titleEn: 'Planning',
        officialSourceSection: 'Section 1',
        totalQuestions: 1,
        assessedQuestions: 0,
        compliantQuestions: 0,
        nonCompliantQuestions: 0,
        questions: [
          {
            questionId: 'q-a01-1',
            domainId: 'dom-a01',
            domainCode: 'A01',
            domainScope: 'Shared',
            questionCode: 'A01-Q01',
            sequenceInDomain: 1,
            sequenceGlobal: 1,
            questionTextAr: 'هل توجد خطة سنوية معتمدة؟',
            questionTextEn: 'Is there an approved annual plan?',
            isoClauseHint: 'Clause 6.1',
            assessmentStatus: 'NotAssessed',
            humanVerificationStatus: 'PendingHumanReview',
            requiredEvidenceCodes: ['A01-E01'],
            linkedFindings: []
          }
        ],
        requiredEvidenceSlots: [
          {
            requiredEvidenceItemId: 'ev-a01-1',
            domainId: 'dom-a01',
            domainCode: 'A01',
            evidenceCode: 'A01-E01',
            sequenceInDomain: 1,
            evidenceNameAr: 'الخطة السنوية الموقعة',
            evidenceNameEn: 'Signed Annual Plan',
            slotCondition: 'NotSubmitted',
            linkedEvidence: []
          }
        ]
      },
      {
        domainId: 'dom-h01',
        domainCode: 'H01',
        domainScope: 'UnitSpecific',
        applicableUnitCode: 'HEALTH_CENTER',
        sequenceOrder: 10,
        titleAr: 'مكافحة العدوى والتعقيم',
        titleEn: 'Infection Control & Sterilization',
        officialSourceSection: 'HC Section 1',
        totalQuestions: 1,
        assessedQuestions: 0,
        compliantQuestions: 0,
        nonCompliantQuestions: 0,
        questions: [
          {
            questionId: 'q-h01-1',
            domainId: 'dom-h01',
            domainCode: 'H01',
            domainScope: 'UnitSpecific',
            questionCode: 'H01-Q01',
            sequenceInDomain: 1,
            sequenceGlobal: 25,
            questionTextAr: 'هل توجد سجلات تعقيم يومية محدثة؟',
            questionTextEn: 'Are daily sterilization logs updated?',
            assessmentStatus: 'NotAssessed',
            humanVerificationStatus: 'PendingHumanReview',
            requiredEvidenceCodes: ['H01-E01'],
            linkedFindings: []
          }
        ],
        requiredEvidenceSlots: []
      }
    ],
    historicalBaseline: [
      {
        id: 'hist-1',
        recordCode: 'TOP-0365',
        unitCode: 'HEALTH_CENTER',
        documentTitleAr: 'برنامج التدقيق 2025-2026 (تاريخي)',
        documentTitleEn: '2025-2026 Audit Programme (Historical)',
        recordDate: '2025-10-01',
        classification: 'PriorCycleAuthorizationOnly',
        signoffGapSummaryAr: 'وثيقة تاريخية غير صالحة للدورة الحالية',
        signoffGapSummaryEn: 'Historical only',
        linkedDomainCodes: 'A01',
        evidenceWeight: 'HistoricalBaselineOnly',
        sourceArchivePath: 'TOP-0365.pdf'
      }
    ],
    ...overrides
  };
}

describe('DEV-07 AuditChecklistModal Component', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders both Shared and UnitSpecific domains with NotAssessed counts never treated as مطابق and forbids NotApplicable', async () => {
    vi.mocked(api.fetchAuditChecklistWorkspace).mockResolvedValue(makeWorkspace());

    render(
      <AuditChecklistModal
        isOpen={true}
        onClose={vi.fn()}
        audit={sampleAudit}
        isRtl={true}
        isQualityManager={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByTestId('checklist-domain-A01')).toBeInTheDocument();
      expect(screen.getByTestId('checklist-domain-H01')).toBeInTheDocument();
    });

    // Governance banner & Advisory hint vs ISO separation
    expect(screen.getByText(/البنود غير المقيّمة \(NotAssessed\) لا تُحتسب كمطابق إطلاقاً/)).toBeInTheDocument();
    expect(screen.getByText(/إشارة أيزو استشارية/)).toBeInTheDocument();

    // Only NotAssessed / مطابق / غير مطابق status options exist on question card — never NotApplicable
    const q1Card = screen.getByTestId('checklist-question-A01-Q01');
    expect(q1Card).not.toHaveTextContent('NotApplicable');
  });

  it('warns explicitly when user enters historical TOP-0365 on authorization gate and saves question assessment', async () => {
    const ws = makeWorkspace();
    vi.mocked(api.fetchAuditChecklistWorkspace).mockResolvedValue(ws);
    vi.mocked(api.updateChecklistQuestionAssessment).mockResolvedValue({
      ...ws.domains[0].questions[0],
      assessmentStatus: 'مطابق'
    });

    render(
      <AuditChecklistModal
        isOpen={true}
        onClose={vi.fn()}
        audit={sampleAudit}
        isRtl={false}
        isQualityManager={true}
      />
    );

    await waitFor(() => screen.getByTestId('checklist-question-A01-Q01'));

    // Enter TOP-0365 in programme ref -> immediate warning displayed
    const refInput = screen.getByPlaceholderText(/Current programme ref/i);
    fireEvent.change(refInput, { target: { value: 'TOP-0365' } });
    expect(screen.getByText(/Historical cycles \(TOP-0365 \/ 2025\/2026 \/ 2024\/2025\) are strictly rejected/i)).toBeInTheDocument();
    expect(screen.getByText(/QM-attested document reference/i)).toBeInTheDocument();
    expect(screen.getByText(/external university registry verification is not available/i)).toBeInTheDocument();

    // Toggle مطابق and Save on A01-Q01
    fireEvent.click(screen.getAllByRole('button', { name: 'مطابق' })[0]);
    fireEvent.click(screen.getByTestId('save-question-A01-Q01'));

    await waitFor(() => {
      expect(api.updateChecklistQuestionAssessment).toHaveBeenCalledWith(
        'audit-hc-1',
        'q-a01-1',
        expect.objectContaining({ assessmentStatus: 'مطابق' })
      );
    });
  });

  it('submits full DEV-09 provenance fields and explicit QM attestation checkbox to updateAuditAuthorizationGate', async () => {
    const ws = makeWorkspace();
    vi.mocked(api.fetchAuditChecklistWorkspace).mockResolvedValue(ws);
    vi.mocked(api.updateAuditAuthorizationGate).mockResolvedValue({
      ...ws.authorizationGate,
      authorizationStatus: 'AuthorizedByReference',
      provenanceStatus: 'QmAttestedWithSupportingDocument'
    });

    render(
      <AuditChecklistModal
        isOpen={true}
        onClose={vi.fn()}
        audit={sampleAudit}
        isRtl={false}
        isQualityManager={true}
      />
    );

    await waitFor(() => screen.getByLabelText('Authorization Gate Status'));
    fireEvent.change(screen.getByLabelText('Authorization Gate Status'), { target: { value: 'AuthorizedByReference' } });
    fireEvent.change(screen.getByLabelText('Programme Reference Code'), { target: { value: 'ZU-PRG-2026-HC-01' } });
    fireEvent.change(screen.getByLabelText('Academic Cycle Label'), { target: { value: '2026/2027' } });
    fireEvent.change(screen.getByLabelText('Applicable Unit'), { target: { value: 'HEALTH_CENTER' } });
    fireEvent.change(screen.getByLabelText('Issuing Authority'), { target: { value: 'President Office' } });
    fireEvent.change(screen.getByLabelText('Document Title'), { target: { value: 'Annual Audit Charter 2026/2027' } });
    fireEvent.change(screen.getByLabelText('Issue Date'), { target: { value: '2026-10-01' } });
    fireEvent.change(screen.getByLabelText('Source Document ID'), { target: { value: 'DEC-2026-099' } });
    fireEvent.change(screen.getByLabelText('Attestation Statement'), { target: { value: 'Attested against signed charter DEC-2026-099 for 2026/2027.' } });
    fireEvent.click(screen.getByLabelText('QM Attestation Confirmed'));
    fireEvent.click(screen.getByRole('button', { name: 'Update Gate' }));

    await waitFor(() => {
      expect(api.updateAuditAuthorizationGate).toHaveBeenCalledWith(
        'audit-hc-1',
        expect.objectContaining({
          authorizationStatus: 'AuthorizedByReference',
          programmeReferenceCode: 'ZU-PRG-2026-HC-01',
          cycleLabel: '2026/2027',
          applicableUnitCode: 'HEALTH_CENTER',
          issuingAuthority: 'President Office',
          sourceDocumentId: 'DEC-2026-099',
          qmAttestationConfirmed: true
        })
      );
    });
  });
});
