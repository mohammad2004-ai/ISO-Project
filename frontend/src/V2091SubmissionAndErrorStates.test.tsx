import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { UnitSubmissionsWorkspace } from './components/submissions/UnitSubmissionsWorkspace';
import { HealthCenterSubmissionsWorkspace } from './components/submissions/HealthCenterSubmissionsWorkspace';
import { SubmissionPackageModal } from './components/submissions/SubmissionPackageModal';
import { FacultyInformationTechnologyWorkspace } from './entities/colleges/FacultyInformationTechnologyWorkspace';
import { LibraryWorkspace } from './entities/units/LibraryWorkspace';
import { ALL_REGISTERED_UNIT_CODES, ENTITY_WORKSPACE_REGISTRY } from './entities/registry/entityWorkspaceRegistry';
import { mapSafeApiError } from './utils/safeApiError';
import * as api from './services/api';
import type { OrganizationalUnit, SubmissionRequestDetailDto, UserProfile } from './types/api';

vi.mock('./services/api', async (importOriginal) => {
  const actual = await importOriginal<typeof import('./services/api')>();
  return {
    ...actual,
    listSubmissions: vi.fn(),
    fetchSubmissionSummary: vi.fn(),
    getSubmissionDetail: vi.fn(),
    removeSubmissionAttachment: vi.fn(),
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

describe('TASK V2-09.1 / V2-09.2 — All-23 Entity Submissions, Safe Error Mapping & Loading States', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders all 23 authoritative entity codes with exact Arabic/English names and no HEALTH_CENTER leakage', async () => {
    expect(ALL_REGISTERED_UNIT_CODES).toHaveLength(23);
    vi.mocked(api.listSubmissions).mockResolvedValue([]);
    vi.mocked(api.fetchSubmissionSummary).mockResolvedValue({
      totalRequests: 0,
      pendingUnitAction: 0,
      incomingSubmittedForReview: 0,
      underReview: 0,
      returnedForCorrection: 0,
      acceptedForAuditReview: 0
    });

    for (const code of ALL_REGISTERED_UNIT_CODES) {
      const def = ENTITY_WORKSPACE_REGISTRY[code];
      const unit: OrganizationalUnit = {
        id: `u-${code}`,
        code,
        nameAr: def.titleAr,
        nameEn: def.titleEn,
        unitType: def.category === 'College' ? 'AcademicFaculty' : 'ServiceUnit',
        parentUnitId: null
      };
      const role = code === 'HEALTH_CENTER' ? 'ROLE_HEALTH_CENTER_REP' : 'ROLE_UNIT_REPRESENTATIVE';
      const user = makeRepUser(unit.id, code, def.titleAr, def.titleEn, role);
      const { unmount } = render(<UnitSubmissionsWorkspace unit={unit} currentUser={user} isRtl={false} />);

      await waitFor(() => {
        expect(screen.getByTestId(`unit-submissions-workspace-${code}`)).toBeInTheDocument();
      });

      expect(screen.getByTestId('unit-submissions-code-badge')).toHaveTextContent(code);
      expect(screen.getByText(`${def.titleEn} Submission Workspace`)).toBeInTheDocument();
      if (code !== 'HEALTH_CENTER') {
        expect(screen.queryByText(/HEALTH_CENTER/i)).toBeNull();
        expect(screen.queryByText(/Health Center Submission Officer Portal/i)).toBeNull();
      }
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

  it('maps 401, 403, 404, 409, 500, and network errors safely without exposing raw backend diagnostics', () => {
    const err401 = Object.assign(new Error('Invalid JWT signature at TokenValidator.cs:42'), { status: 401 });
    expect(mapSafeApiError(err401, false).category).toBe('auth');
    expect(mapSafeApiError(err401, false).message).not.toContain('TokenValidator.cs');

    const err403 = Object.assign(new Error('Access denied for unit 123'), { status: 403 });
    expect(mapSafeApiError(err403, false)).toEqual({
      category: 'forbidden',
      message: 'You are not authorized to perform this action.'
    });

    const err404 = Object.assign(new Error('Entity not found in C:\\storage\\state.json'), { status: 404 });
    expect(mapSafeApiError(err404, false).category).toBe('not_found');
    expect(mapSafeApiError(err404, false).message).not.toContain('storage');

    const err409WithoutCode = Object.assign(new Error('Version conflict: please refresh.'), { status: 409 });
    expect(mapSafeApiError(err409WithoutCode, false)).toEqual({
      category: 'conflict',
      errorCode: undefined,
      message: 'A state or version conflict occurred. Please refresh and try again.'
    });

    const err409Known = Object.assign(new Error('Internal conflict detail'), {
      status: 409,
      errorCode: 'SUBMISSION_CONCURRENCY_CONFLICT'
    });
    expect(mapSafeApiError(err409Known, false)).toEqual({
      category: 'conflict',
      errorCode: 'SUBMISSION_CONCURRENCY_CONFLICT',
      message: 'The record was modified concurrently. Please refresh and try again.'
    });

    const err500 = Object.assign(new Error('Npgsql.PostgresException: relation "submissions" at System.Data'), { status: 500 });
    const mapped500 = mapSafeApiError(err500, false);
    expect(mapped500.category).toBe('server');
    expect(mapped500.message).toBe('Unable to load data from the server. Please retry.');
    expect(mapped500.message).not.toContain('Npgsql');

    const errNet = new TypeError('Failed to fetch');
    expect(mapSafeApiError(errNet, true)).toEqual({
      category: 'network',
      message: 'الخدمة غير متاحة حالياً. يرجى المحاولة لاحقاً.'
    });
  });

  it('distinguishes empty vs error vs forbidden, suppresses raw 500 diagnostics, and recovers on retry', async () => {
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

    const err500 = Object.assign(new Error('System.NullReferenceException at SubmissionService.cs:402'), { status: 500 });
    vi.mocked(api.listSubmissions).mockRejectedValueOnce(err500);
    vi.mocked(api.fetchSubmissionSummary).mockRejectedValueOnce(err500);
    render(<UnitSubmissionsWorkspace unit={itUnit} currentUser={dummyUser} isRtl={false} />);
    await waitFor(() => {
      expect(screen.getByTestId('unit-submissions-error')).toHaveTextContent('Unable to load data from the server. Please retry.');
      expect(screen.queryByText(/NullReferenceException/)).toBeNull();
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

  it('handles attachment-removal failure safely without removing file, then refreshes on successful removal', async () => {
    const baseDetail: SubmissionRequestDetailDto = {
      request: {
        id: 'req-1',
        auditId: 'aud-1',
        auditStatus: 'EvidenceCollection',
        organizationalUnitId: 'u-it',
        unitCode: 'FAC_IT',
        unitNameAr: 'كلية تكنولوجيا المعلومات',
        unitNameEn: 'Faculty of Information Technology',
        title: 'IT Submission',
        description: 'Desc',
        requiredReportFields: [],
        requiredEvidenceDescriptions: [],
        status: 'DraftInProgress',
        createdByUserId: 'qm-1',
        createdByNameAr: 'مدير الجودة',
        createdByNameEn: 'QM',
        createdAtUtc: '2026-11-26T10:00:00Z',
        updatedAtUtc: '2026-11-26T10:00:00Z',
        versionToken: 2,
        latestRevisionNumber: 1,
        activeAttachmentsCount: 1
      },
      revisions: [
        {
          id: 'rev-1',
          revisionNumber: 1,
          status: 'Draft',
          executiveSummary: 'Draft summary',
          activitiesCompleted: '',
          challengesAndRisks: '',
          correctiveActionsSummary: '',
          additionalNotes: '',
          structuredResponses: {},
          createdByUserId: 'user-FAC_IT',
          createdAtUtc: '2026-11-26T10:00:00Z',
          updatedAtUtc: '2026-11-26T10:00:00Z',
          attachments: [
            {
              id: 'att-1',
              submissionRevisionId: 'rev-1',
              originalFileName: 'it-evidence.pdf',
              sanitizedFileName: 'it-evidence.pdf',
              contentType: 'application/pdf',
              fileSizeBytes: 1024,
              sha256Hash: 'abc123',
              uploadedByUserId: 'user-FAC_IT',
              uploadedAtUtc: '2026-11-26T10:00:00Z',
              isRemoved: false,
              fileSecurityScanStatus: 'PendingScan'
            }
          ]
        }
      ],
      events: []
    };

    const detailAfterDelete: SubmissionRequestDetailDto = {
      ...baseDetail,
      request: { ...baseDetail.request, activeAttachmentsCount: 0, versionToken: 3 },
      revisions: [{ ...baseDetail.revisions[0], attachments: [{ ...baseDetail.revisions[0].attachments[0], isRemoved: true }] }]
    };

    vi.mocked(api.getSubmissionDetail).mockResolvedValueOnce(baseDetail);
    vi.mocked(api.removeSubmissionAttachment).mockRejectedValueOnce(
      Object.assign(new Error('SQLite IO error at /var/data'), { status: 500 })
    );

    const onUpdated = vi.fn();
    render(
      <SubmissionPackageModal
        requestId="req-1"
        isOpen={true}
        isRtl={false}
        onClose={vi.fn()}
        onUpdated={onUpdated}
      />
    );

    await waitFor(() => {
      expect(screen.getAllByText('it-evidence.pdf').length).toBeGreaterThan(0);
    });

    fireEvent.click(screen.getByRole('button', { name: /Remove|حذف/i }));
    await waitFor(() => {
      expect(screen.getByText('Unable to load data from the server. Please retry.')).toBeInTheDocument();
      expect(screen.queryByText(/SQLite/)).toBeNull();
      expect(screen.getAllByText('it-evidence.pdf').length).toBeGreaterThan(0);
    });

    vi.mocked(api.removeSubmissionAttachment).mockResolvedValueOnce(detailAfterDelete);
    fireEvent.click(screen.getByRole('button', { name: /Remove|حذف/i }));
    await waitFor(() => {
      expect(onUpdated).toHaveBeenCalled();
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
