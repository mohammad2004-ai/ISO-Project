import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { V2EntityWorkspace } from '../V2EntityWorkspace';
import * as api from '../../services/api';

vi.mock('../../services/api', async () => {
  const actual = await vi.importActual<typeof import('../../services/api')>('../../services/api');
  return {
    ...actual,
    fetchV2EntityProfiles: vi.fn(),
    fetchEntityRequirementsGuide: vi.fn(),
    runV2CatalogueImportDryRun: vi.fn(),
    runLegacyBackfillDryRun: vi.fn()
  };
});

const MOCK_PROFILES = [
  { unitCode: 'HEALTH_CENTER', nameAr: 'المركز الصحي', nameEn: 'Health Center', categoryAr: 'رعاية', categoryEn: 'Care', workflowFocusAr: 'سريري', workflowFocusEn: 'Clinical', sharedDomainsCount: 9, unitSpecificDomainsCount: 4, expectedTotalDomains: 13, expectedTotalQuestions: 31, expectedTotalEvidenceItems: 36, uxActivationStatus: 'ACTIVE_V1_AND_V2', sourcePagePdf: 5 },
  { unitCode: 'COLLEGES', nameAr: 'الكليات', nameEn: 'Colleges & Academic Faculties', categoryAr: 'أكاديمي', categoryEn: 'Academic', workflowFocusAr: 'برامج', workflowFocusEn: 'Programs', sharedDomainsCount: 9, unitSpecificDomainsCount: 4, expectedTotalDomains: 13, expectedTotalQuestions: 32, expectedTotalEvidenceItems: 36, uxActivationStatus: 'REQUIRED_PER_SUPERVISOR_DIRECTION', sourcePagePdf: 4 },
  { unitCode: 'LIBRARY', nameAr: 'المكتبة المركزية', nameEn: 'Central Library', categoryAr: 'مصادر', categoryEn: 'Library', workflowFocusAr: 'اشتراكات', workflowFocusEn: 'Resources', sharedDomainsCount: 9, unitSpecificDomainsCount: 4, expectedTotalDomains: 13, expectedTotalQuestions: 31, expectedTotalEvidenceItems: 35, uxActivationStatus: 'ACTIVE_V2', sourcePagePdf: 4 },
  { unitCode: 'COMPUTER_CENTER', nameAr: 'مركز الحاسوب', nameEn: 'Computer Center', categoryAr: 'تقني', categoryEn: 'IT', workflowFocusAr: 'نسخ', workflowFocusEn: 'Backup', sharedDomainsCount: 9, unitSpecificDomainsCount: 3, expectedTotalDomains: 12, expectedTotalQuestions: 30, expectedTotalEvidenceItems: 34, uxActivationStatus: 'ACTIVE_V2', sourcePagePdf: 4 },
  { unitCode: 'ADMISSIONS_REGISTRATION', nameAr: 'القبول والتسجيل', nameEn: 'Admissions & Registration', categoryAr: 'قبول', categoryEn: 'Admissions', workflowFocusAr: 'تسجيل', workflowFocusEn: 'Records', sharedDomainsCount: 9, unitSpecificDomainsCount: 4, expectedTotalDomains: 13, expectedTotalQuestions: 30, expectedTotalEvidenceItems: 36, uxActivationStatus: 'ACTIVE_V2', sourcePagePdf: 5 },
  { unitCode: 'PROCUREMENT', nameAr: 'المشتريات واللوازم', nameEn: 'Procurement & Supplies', categoryAr: 'توريد', categoryEn: 'Procurement', workflowFocusAr: 'عطاءات', workflowFocusEn: 'Tenders', sharedDomainsCount: 9, unitSpecificDomainsCount: 4, expectedTotalDomains: 13, expectedTotalQuestions: 30, expectedTotalEvidenceItems: 36, uxActivationStatus: 'ACTIVE_V2', sourcePagePdf: 5 },
  { unitCode: 'SCIENTIFIC_RESEARCH', nameAr: 'البحث العلمي', nameEn: 'Scientific Research Deanship', categoryAr: 'بحث', categoryEn: 'Research', workflowFocusAr: 'أخلاقيات', workflowFocusEn: 'Ethics', sharedDomainsCount: 9, unitSpecificDomainsCount: 4, expectedTotalDomains: 13, expectedTotalQuestions: 29, expectedTotalEvidenceItems: 34, uxActivationStatus: 'ACTIVE_V2', sourcePagePdf: 6 },
  { unitCode: 'PRESIDENCY_DIWAN', nameAr: 'ديوان الرئاسة', nameEn: 'Presidency Diwan', categoryAr: 'إداري', categoryEn: 'Executive', workflowFocusAr: 'أرشيف', workflowFocusEn: 'Archive', sharedDomainsCount: 9, unitSpecificDomainsCount: 3, expectedTotalDomains: 12, expectedTotalQuestions: 27, expectedTotalEvidenceItems: 32, uxActivationStatus: 'ACTIVE_V2', sourcePagePdf: 6 }
];

describe('V2EntityWorkspace — Distinct 8-Entity Experiences & Governance', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.fetchV2EntityProfiles).mockResolvedValue(MOCK_PROFILES);
    vi.mocked(api.fetchEntityRequirementsGuide).mockImplementation(async (unitCode: string) => ({
      checklistId: '74d0daaf-1061-89ce-a660-4ae49e58e51e',
      checklistCode: 'ZU_OFFICIAL_INTERNAL_AUDIT_BOOK',
      version: '2.0',
      titleAr: 'دليل التدقيق الداخلي',
      titleEn: 'Internal Audit Guide',
      sourceDocumentName: 'guide.pdf',
      sourceFormCode: 'F-01',
      status: 'Approved',
      totalDomains: 13,
      sharedDomainsCount: 9,
      unitSpecificDomainsCount: 4,
      totalQuestions: 32,
      totalRequiredEvidenceItems: 36,
      domains: [
        {
          id: 'dom-1',
          domainCode: 'COM-01',
          domainScope: 'Shared',
          applicableUnitCode: null,
          sequenceOrder: 1,
          titleAr: 'الهيكل التنظيمي',
          titleEn: 'Organizational Structure',
          officialSourceSection: 'PDF p.3',
          questions: [
            { id: 'q-1', domainId: 'dom-1', domainCode: 'COM-01', questionCode: 'COM-01-Q01', sequenceInDomain: 1, SequenceGlobal: 1, questionTextAr: 'هل يوجد هيكل؟', questionTextEn: '', isMandatory: true, requiredEvidenceCodes: ['COM-01-E01'] } as never
          ],
          requiredEvidenceItems: [
            { id: 'ev-1', domainId: 'dom-1', domainCode: 'COM-01', evidenceCode: 'COM-01-E01', sequenceInDomain: 1, evidenceNameAr: 'وثيقة الهيكل', evidenceNameEn: '' }
          ]
        }
      ],
      historicalBaseline: []
    }));
  });

  it('renders all 8 entity tabs in Arabic RTL and displays COLLEGES supervisor-direction notice', async () => {
    render(<V2EntityWorkspace lang="ar" isQualityManager={true} />);

    await waitFor(() => {
      expect(screen.getByTestId('v2-entity-tab-COLLEGES')).toBeInTheDocument();
      expect(screen.getByTestId('v2-entity-tab-PRESIDENCY_DIWAN')).toBeInTheDocument();
    });

    expect(screen.getByTestId('v2-entity-workspace')).toHaveAttribute('dir', 'rtl');
    expect(screen.getByText(/توجيه المشرف: تجربة كليات مخصصة/)).toBeInTheDocument();
    expect(screen.getByText(/COM-01-Q01/)).toBeInTheDocument();
  });

  it('switches to LIBRARY in English LTR, shows source fidelity notice, and runs V2 Dry-Run checks', async () => {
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
      dryRunFingerprint: 'fp-v2-1234567890abcdef'
    });

    render(<V2EntityWorkspace lang="en" isQualityManager={true} />);

    expect(screen.getByTestId('v2-entity-workspace')).toHaveAttribute('dir', 'ltr');
    fireEvent.click(screen.getByTestId('v2-entity-tab-LIBRARY'));

    await waitFor(() => {
      expect(api.fetchEntityRequirementsGuide).toHaveBeenCalledWith('LIBRARY');
      expect(screen.getByText(/Source Fidelity Notice:/)).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('btn-v2-import-dry-run'));
    await waitFor(() => {
      expect(screen.getByTestId('v2-import-dry-run-result')).toHaveTextContent('Domains: 39 | Questions: 72 | Evidence: 83');
      expect(screen.getByTestId('v2-import-dry-run-result')).toHaveTextContent('Missing EN — Questions: 72 | Evidence: 83');
    });
  });

  it('renders all 16 official Zarqa University colleges with independent workspaces and sub-tabs', async () => {
    const { OFFICIAL_ZU_COLLEGES } = await import('../collegeProfiles');
    const mockUnits = OFFICIAL_ZU_COLLEGES.map((c, idx) => ({
      id: `00000000-0000-0000-0000-0000000000${String(idx + 1).padStart(2, '0')}`,
      code: c.unitCode,
      nameAr: c.officialNameAr,
      nameEn: c.officialNameEn,
      unitType: 'Faculty',
      isActive: true
    }));

    render(<V2EntityWorkspace lang="en" isQualityManager={true} units={mockUnits} audits={[]} />);

    await waitFor(() => {
      expect(screen.getByTestId('v2-colleges-directory')).toBeInTheDocument();
    });

    expect(OFFICIAL_ZU_COLLEGES).toHaveLength(16);
    for (const col of OFFICIAL_ZU_COLLEGES) {
      expect(screen.getByTestId(`v2-college-selector-${col.unitCode}`)).toBeInTheDocument();
    }

    fireEvent.click(screen.getByTestId('v2-college-selector-FAC_DENTISTRY'));
    await waitFor(() => {
      expect(api.fetchEntityRequirementsGuide).toHaveBeenCalledWith('FAC_DENTISTRY');
    });

    fireEvent.click(screen.getByTestId('v2-subtab-policies'));
    expect(screen.getByText('Entity-Scoped Policies')).toBeInTheDocument();
  });
});
