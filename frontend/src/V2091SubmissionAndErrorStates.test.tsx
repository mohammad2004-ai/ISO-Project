import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { UnitSubmissionsWorkspace } from './components/submissions/UnitSubmissionsWorkspace';
import { HealthCenterSubmissionsWorkspace } from './components/submissions/HealthCenterSubmissionsWorkspace';
import { FacultyInformationTechnologyWorkspace } from './entities/colleges/FacultyInformationTechnologyWorkspace';
import { LibraryWorkspace } from './entities/units/LibraryWorkspace';
import * as api from './services/api';
import type { OrganizationalUnit, UserProfile } from './types/api';

vi.mock('./services/api', async (importOriginal) => {
  const actual = await importOriginal<typeof import('./services/api')>();
  return {
    ...actual,
    listSubmissions: vi.fn(),
    fetchSubmissionSummary: vi.fn(),
    fetchEntityRequirementsGuide: vi.fn(),
    fetchPolicies: vi.fn(),
    fetchV2Findings: vi.fn(),
    fetchV2EvidenceOverview: vi.fn(),
    fetchV2Reports: vi.fn()
  };
});

function makeRepUser(unitId: string, unitCode: string, nameAr: string, nameEn: string, role = 'ROLE_UNIT_REPRESENTATIVE'): UserProfile {
  return {
    id: `user-${unitCode}`,
    employeeNumber: '9920',
    username: `rep.${unitCode.toLowerCase()}`,
    fullNameAr: `ممثل ${nameAr}`,
    fullNameEn: `${nameEn} Rep`,
    roles: [role],
    assignedUnitId: unitId,
    assignedUnitCode: unitCode,
    assignedUnitNameAr: nameAr,
    assignedUnitNameEn: nameEn
  };
}

describe('TASK V2-09.1 — Entity-Aware Submissions & Accurate Loading/Error States', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('displays FAC_IT, LIBRARY, and PROCUREMENT identities without any HEALTH_CENTER labels or badges', async () => {
    vi.mocked(api.listSubmissions).mockResolvedValue([]);
    vi.mocked(api.fetchSubmissionSummary).mockResolvedValue({
      totalRequests: 0,
      pendingUnitAction: 0,
      incomingSubmittedForReview: 0,
      underReview: 0,
      returnedForCorrection: 0,
      acceptedForAuditReview: 0
    });

    const entities: OrganizationalUnit[] = [
      { id: 'u-it', code: 'FAC_IT', nameAr: 'كلية تكنولوجيا المعلومات', nameEn: 'Faculty of Information Technology', unitType: 'AcademicFaculty', parentUnitId: null },
      { id: 'u-lib', code: 'LIBRARY', nameAr: 'المكتبة المركزية', nameEn: 'Central Library', unitType: 'ServiceUnit', parentUnitId: null },
      { id: 'u-proc', code: 'PROCUREMENT', nameAr: 'المشتريات واللوازم', nameEn: 'Procurement & Supplies', unitType: 'ServiceUnit', parentUnitId: null }
    ];

    for (const unit of entities) {
      const user = makeRepUser(unit.id, unit.code, unit.nameAr, unit.nameEn);
      const { unmount } = render(<UnitSubmissionsWorkspace unit={unit} currentUser={user} isRtl={false} />);

      await waitFor(() => {
        expect(screen.getByTestId(`unit-submissions-workspace-${unit.code}`)).toBeInTheDocument();
      });

      expect(screen.getByTestId('unit-submissions-code-badge')).toHaveTextContent(unit.code);
      expect(screen.getByText(`${unit.nameEn} Submission Workspace`)).toBeInTheDocument();
      expect(screen.queryByText(/HEALTH_CENTER/i)).toBeNull();
      expect(screen.queryByText(/Health Center Submission Officer Portal/i)).toBeNull();
      unmount();
    }
  });

  it('preserves V1 HealthCenterSubmissionsWorkspace experience for HEALTH_CENTER', async () => {
    vi.mocked(api.listSubmissions).mockResolvedValue([]);
    vi.mocked(api.fetchSubmissionSummary).mockResolvedValue({
      totalRequests: 0,
      pendingUnitAction: 0,
      incomingSubmittedForReview: 0,
      underReview: 0,
      returnedForCorrection: 0,
      acceptedForAuditReview: 0
    });

    const hcUser = makeRepUser('u-hc', 'HEALTH_CENTER', 'المركز الصحي الجامعي', 'University Health Center', 'ROLE_HEALTH_CENTER_REP');
    render(<HealthCenterSubmissionsWorkspace currentUser={hcUser} isRtl={false} />);

    await waitFor(() => {
      expect(screen.getByTestId('hc-submissions-workspace')).toBeInTheDocument();
      expect(screen.getByText('Health Center Submission Officer Portal')).toBeInTheDocument();
      expect(screen.getByTestId('unit-submissions-code-badge')).toHaveTextContent('HEALTH_CENTER');
    });
  });

  it('shows clear error state on missing entity identity and distinguishes empty vs error vs forbidden with retry', async () => {
    const emptyUnit = { id: '', code: '', nameAr: '', nameEn: '', unitType: '', parentUnitId: null } as OrganizationalUnit;
    const dummyUser = makeRepUser('u-x', 'FAC_IT', 'كلية', 'Faculty');
    const { unmount } = render(<UnitSubmissionsWorkspace unit={emptyUnit} currentUser={dummyUser} isRtl={false} />);
    await waitFor(() => {
      expect(screen.getByTestId('unit-submissions-error')).toBeInTheDocument();
    });
    unmount();

    const itUnit: OrganizationalUnit = {
      id: 'u-it',
      code: 'FAC_IT',
      nameAr: 'كلية تكنولوجيا المعلومات',
      nameEn: 'Faculty of Information Technology',
      unitType: 'AcademicFaculty',
      parentUnitId: null
    };

    // Forbidden (403) must NOT render empty state
    const err403 = Object.assign(new Error('Forbidden'), { status: 403 });
    vi.mocked(api.listSubmissions).mockRejectedValueOnce(err403);
    vi.mocked(api.fetchSubmissionSummary).mockRejectedValueOnce(err403);

    const { unmount: unmount403 } = render(<UnitSubmissionsWorkspace unit={itUnit} currentUser={dummyUser} isRtl={false} />);
    await waitFor(() => {
      expect(screen.getByTestId('unit-submissions-forbidden')).toBeInTheDocument();
      expect(screen.queryByTestId('unit-submissions-empty')).toBeNull();
      expect(screen.getByTestId('hc-summary-total')).toHaveTextContent('—');
    });
    unmount403();

    // Server error (500) shows error + retry, then retry recovers to empty state
    const err500 = Object.assign(new Error('Server error'), { status: 500 });
    vi.mocked(api.listSubmissions).mockRejectedValueOnce(err500);
    vi.mocked(api.fetchSubmissionSummary).mockRejectedValueOnce(err500);
    render(<UnitSubmissionsWorkspace unit={itUnit} currentUser={dummyUser} isRtl={false} />);
    await waitFor(() => {
      expect(screen.getByTestId('unit-submissions-error')).toBeInTheDocument();
      expect(screen.queryByTestId('unit-submissions-empty')).toBeNull();
    });

    vi.mocked(api.listSubmissions).mockResolvedValueOnce([]);
    vi.mocked(api.fetchSubmissionSummary).mockResolvedValueOnce({
      totalRequests: 0,
      pendingUnitAction: 0,
      incomingSubmittedForReview: 0,
      underReview: 0,
      returnedForCorrection: 0,
      acceptedForAuditReview: 0
    });
    fireEvent.click(screen.getByTestId('unit-submissions-retry-btn'));
    await waitFor(() => {
      expect(screen.getByTestId('unit-submissions-empty')).toBeInTheDocument();
    });
  });

  it('useEntityWorkspaceData distinguishes failed API calls from empty results and clears stale data on entity switch', async () => {
    const itUnit: OrganizationalUnit = {
      id: 'u-it',
      code: 'FAC_IT',
      nameAr: 'كلية تكنولوجيا المعلومات',
      nameEn: 'Faculty of Information Technology',
      unitType: 'AcademicFaculty',
      parentUnitId: null
    };
    const libUnit: OrganizationalUnit = {
      id: 'u-lib',
      code: 'LIBRARY',
      nameAr: 'المكتبة المركزية',
      nameEn: 'Central Library',
      unitType: 'ServiceUnit',
      parentUnitId: null
    };

    vi.mocked(api.fetchEntityRequirementsGuide).mockRejectedValue(Object.assign(new Error('500'), { status: 500 }));
    vi.mocked(api.listSubmissions).mockResolvedValue([]);
    vi.mocked(api.fetchPolicies).mockRejectedValue(Object.assign(new Error('500'), { status: 500 }));
    vi.mocked(api.fetchV2Findings).mockResolvedValue([]);
    vi.mocked(api.fetchV2EvidenceOverview).mockResolvedValue({
      totalDocuments: 0,
      totalVerifiedVersions: 0,
      totalMissingQuestions: 0,
      documents: [],
      missingEvidenceAudits: []
    });
    vi.mocked(api.fetchV2Reports).mockResolvedValue([]);

    const { rerender } = render(
      <FacultyInformationTechnologyWorkspace unit={itUnit} lang="en" isQualityManager={true} audits={[]} />
    );

    fireEvent.click(screen.getByTestId('v2-subtab-policies'));
    await waitFor(() => {
      expect(screen.getByTestId('domain-state-error')).toBeInTheDocument();
      expect(screen.queryByTestId('domain-state-empty')).toBeNull();
    });

    vi.mocked(api.fetchPolicies).mockResolvedValueOnce([
      {
        id: 'pol-lib-1',
        policyCode: 'POL-LIB-01',
        titleAr: 'سياسة المكتبة',
        titleEn: 'Library Policy',
        category: 'Procedure',
        unitCode: 'LIBRARY',
        unitNameAr: 'المكتبة المركزية',
        unitNameEn: 'Central Library',
        isoClauseReference: null,
        version: '1.0',
        status: 'Active',
        effectiveDate: '2026-01-01',
        reviewDueDate: null,
        ownerNameAr: '',
        ownerNameEn: '',
        summaryAr: '',
        summaryEn: null,
        documentReference: null,
        attachmentCount: 0,
        linkedAuditCount: 0,
        createdAtUtc: '2026-01-01T00:00:00Z',
        updatedAtUtc: '2026-01-01T00:00:00Z'
      }
    ]);

    rerender(<LibraryWorkspace unit={libUnit} lang="en" isQualityManager={true} audits={[]} />);
    await waitFor(() => {
      expect(screen.getByTestId('dedicated-workspace-LIBRARY')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTestId('v2-subtab-policies'));
    await waitFor(() => {
      expect(screen.getByText('POL-LIB-01')).toBeInTheDocument();
    });
  });
});
