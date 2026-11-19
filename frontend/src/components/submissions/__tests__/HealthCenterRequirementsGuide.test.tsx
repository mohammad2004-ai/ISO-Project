import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { HealthCenterRequirementsGuide } from '../HealthCenterRequirementsGuide';
import App from '../../../App';
import type { InstitutionalChecklistCatalogDto, UserProfile } from '../../../types/api';

vi.mock('../../../services/api', async () => {
  const actual = await vi.importActual<typeof import('../../../services/api')>('../../../services/api');
  return {
    ...actual,
    fetchHealthCenterRequirementsGuide: vi.fn(),
    listSubmissions: vi.fn(),
    fetchSubmissionSummary: vi.fn(),
    fetchHealth: vi.fn(),
    getAuthToken: vi.fn(),
    getCurrentUser: vi.fn(),
  };
});

import * as api from '../../../services/api';

const sampleCatalog: InstitutionalChecklistCatalogDto = {
  checklistId: 'chk-1',
  checklistCode: 'ZU-INST-AUDIT-2026',
  version: '1.0',
  titleAr: 'قائمة التحقق المؤسسية للتدقيق الداخلي',
  titleEn: 'Institutional Internal Audit Checklist',
  sourceDocumentName: 'Official ZU Checklist',
  sourceFormCode: 'QF-ZU-01',
  status: 'Active',
  totalDomains: 2,
  sharedDomainsCount: 1,
  unitSpecificDomainsCount: 1,
  totalQuestions: 2,
  totalRequiredEvidenceItems: 3,
  historicalBaseline: [],
  domains: [
    {
      id: 'dom-a01',
      domainCode: 'A01',
      domainScope: 'Shared',
      applicableUnitCode: null,
      sequenceOrder: 1,
      titleAr: 'الهيكل التنظيمي',
      titleEn: 'Organizational Structure',
      officialSourceSection: 'Part 1: Shared Audit Domains',
      questions: [
        {
          id: 'q-1',
          domainId: 'dom-a01',
          domainCode: 'A01',
          questionCode: 'A01-Q01',
          sequenceInDomain: 1,
          sequenceGlobal: 1,
          questionTextAr: 'هل يوجد هيكل تنظيمي معتمد ومحدث؟',
          questionTextEn: 'Is there an approved and up-to-date organizational structure?',
          isoClauseHint: 'ISO 21001 Cl. 5.3',
          isMandatory: true,
          requiredEvidenceCodes: ['A01-E01'],
        },
      ],
      requiredEvidenceItems: [
        {
          id: 'ev-1',
          domainId: 'dom-a01',
          domainCode: 'A01',
          evidenceCode: 'A01-E01',
          sequenceInDomain: 1,
          evidenceNameAr: 'نسخة الهيكل المعتمد',
          evidenceNameEn: 'Approved organizational structure copy',
          isoClauseHint: 'ISO 21001 Cl. 5.3',
        },
        {
          id: 'ev-unlinked',
          domainId: 'dom-a01',
          domainCode: 'A01',
          evidenceCode: 'A01-E99',
          sequenceInDomain: 2,
          evidenceNameAr: 'وثيقة عامة على مستوى المجال',
          evidenceNameEn: 'Domain-level standalone reference document',
          isoClauseHint: null,
        },
      ],
    },
    {
      id: 'dom-h01',
      domainCode: 'H01',
      domainScope: 'UnitSpecific',
      applicableUnitCode: 'HEALTH_CENTER',
      sequenceOrder: 2,
      titleAr: 'السلامة الصحية',
      titleEn: 'Health Safety',
      officialSourceSection: 'Part 2: Health Center Annex',
      questions: [
        {
          id: 'q-2',
          domainId: 'dom-h01',
          domainCode: 'H01',
          questionCode: 'H01-Q01',
          sequenceInDomain: 1,
          sequenceGlobal: 2,
          questionTextAr: 'هل تتوفر إجراءات السلامة المهنية في العيادات؟',
          questionTextEn: 'Are clinical occupational safety procedures available?',
          isoClauseHint: null,
          isMandatory: false,
          requiredEvidenceCodes: ['H01-E01'],
        },
      ],
      requiredEvidenceItems: [
        {
          id: 'ev-2',
          domainId: 'dom-h01',
          domainCode: 'H01',
          evidenceCode: 'H01-E01',
          sequenceInDomain: 1,
          evidenceNameAr: 'سجل فحص أجهزة التعقيم',
          evidenceNameEn: 'Sterilization equipment inspection log',
          isoClauseHint: null,
        },
      ],
    },
  ],
};

describe('HealthCenterRequirementsGuide', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    window.history.pushState({}, '', '/');
  });

  it('shows loading state then renders hierarchical domains, questions, linked evidence, and unlinked domain-level evidence honestly', async () => {
    vi.mocked(api.fetchHealthCenterRequirementsGuide).mockResolvedValueOnce(sampleCatalog);

    const onNavigate = vi.fn();
    render(<HealthCenterRequirementsGuide isRtl={true} onNavigateToSubmissions={onNavigate} />);

    expect(screen.getByTestId('hc-guide-loading')).toBeInTheDocument();

    await waitFor(() => {
      expect(screen.getByTestId('hc-guide-domain-card-A01')).toBeInTheDocument();
    });

    // Dynamic counts from catalog
    expect(screen.getByTestId('hc-guide-total-domains')).toHaveTextContent('2');
    expect(screen.getByTestId('hc-guide-total-questions')).toHaveTextContent('2');
    expect(screen.getByTestId('hc-guide-total-evidence')).toHaveTextContent('3');

    // First domain expanded by default showing question + linked evidence + unlinked domain-level evidence
    expect(screen.getByTestId('hc-guide-question-A01-Q01')).toBeInTheDocument();
    expect(screen.getByTestId('hc-guide-evidence-A01-Q01-A01-E01')).toBeInTheDocument();
    expect(screen.getByTestId('hc-guide-unlinked-evidence-A01')).toBeInTheDocument();
    expect(screen.getByTestId('hc-guide-domain-evidence-A01-E99')).toBeInTheDocument();

    // Pure reference page: no file input elements
    expect(document.querySelector('input[type="file"]')).toBeNull();

    // Contextual link navigates to existing submissions portal
    fireEvent.click(screen.getByTestId('hc-guide-go-to-submissions'));
    expect(onNavigate).toHaveBeenCalledTimes(1);
  });

  it('supports expand/collapse, search across domains/questions/evidence, scope filtering, and English LTR labels', async () => {
    vi.mocked(api.fetchHealthCenterRequirementsGuide).mockResolvedValueOnce(sampleCatalog);

    render(<HealthCenterRequirementsGuide isRtl={false} />);

    await waitFor(() => {
      expect(screen.getByText('Requirements & Evidence Guide')).toBeInTheDocument();
    });

    // H01 starts collapsed; clicking toggles it open
    expect(screen.queryByTestId('hc-guide-question-H01-Q01')).not.toBeInTheDocument();
    fireEvent.click(screen.getByTestId('hc-guide-domain-toggle-H01'));
    expect(screen.getByTestId('hc-guide-question-H01-Q01')).toBeInTheDocument();
    expect(screen.getByTestId('hc-guide-evidence-H01-Q01-H01-E01')).toBeInTheDocument();

    // Collapse all hides questions
    fireEvent.click(screen.getByTestId('hc-guide-collapse-all'));
    expect(screen.queryByTestId('hc-guide-question-A01-Q01')).not.toBeInTheDocument();
    expect(screen.queryByTestId('hc-guide-question-H01-Q01')).not.toBeInTheDocument();

    // Expand all shows both
    fireEvent.click(screen.getByTestId('hc-guide-expand-all'));
    expect(screen.getByTestId('hc-guide-question-A01-Q01')).toBeInTheDocument();
    expect(screen.getByTestId('hc-guide-question-H01-Q01')).toBeInTheDocument();

    // Search by evidence name finds H01 and filters out A01
    fireEvent.change(screen.getByTestId('hc-guide-search-input'), {
      target: { value: 'Sterilization' },
    });
    expect(screen.queryByTestId('hc-guide-domain-card-A01')).not.toBeInTheDocument();
    expect(screen.getByTestId('hc-guide-domain-card-H01')).toBeInTheDocument();

    // No matches state & reset
    fireEvent.change(screen.getByTestId('hc-guide-search-input'), {
      target: { value: 'NON_EXISTENT_XYZ' },
    });
    expect(screen.getByTestId('hc-guide-no-matches')).toBeInTheDocument();

    // Clear search and test scope filter
    fireEvent.click(screen.getByText('Reset Search & Filters'));
    fireEvent.click(screen.getByTestId('hc-guide-scope-UnitSpecific'));
    expect(screen.queryByTestId('hc-guide-domain-card-A01')).not.toBeInTheDocument();
    expect(screen.getByTestId('hc-guide-domain-card-H01')).toBeInTheDocument();
  });

  it('handles error state with working retry and empty catalog state', async () => {
    vi.mocked(api.fetchHealthCenterRequirementsGuide)
      .mockRejectedValueOnce(new Error('Network unavailable'))
      .mockResolvedValueOnce({
        ...sampleCatalog,
        totalDomains: 0,
        sharedDomainsCount: 0,
        unitSpecificDomainsCount: 0,
        totalQuestions: 0,
        totalRequiredEvidenceItems: 0,
        domains: [],
      });

    render(<HealthCenterRequirementsGuide isRtl={true} />);

    await waitFor(() => {
      expect(screen.getByTestId('hc-guide-error')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('hc-guide-retry'));

    await waitFor(() => {
      expect(screen.getByTestId('hc-guide-empty')).toBeInTheDocument();
    });
  });

  it('integrates guide tab into Health Center Rep portal navigation and blocks out-of-scope V1 roles on direct route', async () => {
    const hcRepUser: UserProfile = {
      id: 'hc-rep-1',
      username: 'hc.rep',
      employeeNumber: '44521',
      email: 'hc@zu.edu.jo',
      fullNameAr: 'ليان أحمد',
      fullNameEn: 'Layan Ahmad',
      roles: ['ROLE_HEALTH_CENTER_REP'],
    };

    vi.mocked(api.fetchHealth).mockResolvedValue({ status: 'Healthy', database: 'Connected' });
    vi.mocked(api.getAuthToken).mockReturnValue('fake-jwt');
    vi.mocked(api.getCurrentUser).mockReturnValue(hcRepUser);
    vi.mocked(api.listSubmissions).mockResolvedValue([]);
    vi.mocked(api.fetchSubmissionSummary).mockResolvedValue({
      totalRequests: 0,
      pendingUnitAction: 0,
      incomingSubmittedForReview: 0,
      underReview: 0,
      returnedForCorrection: 0,
      acceptedForAuditReview: 0,
    });
    vi.mocked(api.fetchHealthCenterRequirementsGuide).mockResolvedValue(sampleCatalog);

    const { unmount } = render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('hc-nav-guide-tab')).toBeInTheDocument();
      expect(screen.getByTestId('hc-submissions-workspace')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('hc-nav-guide-tab'));

    await waitFor(() => {
      expect(screen.getByTestId('hc-requirements-guide')).toBeInTheDocument();
    });
    expect(window.location.pathname).toBe('/health-center/requirements-guide');

    // Return to submissions via contextual button
    fireEvent.click(screen.getByTestId('hc-guide-go-to-submissions'));
    await waitFor(() => {
      expect(screen.getByTestId('hc-submissions-workspace')).toBeInTheDocument();
    });

    unmount();

    // Unauthorized ROLE_QUALITY_OFFICER visiting /health-center/requirements-guide directly sees restricted landing
    const qoUser: UserProfile = {
      id: 'qo-1',
      username: 'qo.it',
      employeeNumber: '43108',
      email: 'qo@zu.edu.jo',
      fullNameAr: 'عمر العبادي',
      fullNameEn: 'Omar Al-Abbadi',
      roles: ['ROLE_QUALITY_OFFICER'],
    };
    window.history.pushState({}, '', '/health-center/requirements-guide');
    vi.mocked(api.getCurrentUser).mockReturnValue(qoUser);

    render(<App />);
    await waitFor(() => {
      expect(screen.getByTestId('non-operational-landing')).toBeInTheDocument();
    });
    expect(screen.queryByTestId('hc-requirements-guide')).not.toBeInTheDocument();
  });
});
