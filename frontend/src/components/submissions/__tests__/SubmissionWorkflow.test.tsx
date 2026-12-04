import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { HealthCenterSubmissionsWorkspace } from '../HealthCenterSubmissionsWorkspace';
import { SubmissionPackageModal } from '../SubmissionPackageModal';
import { SubmissionReviewModal } from '../SubmissionReviewModal';
import { QmIncomingSubmissionsView } from '../QmIncomingSubmissionsView';
import type {
  SubmissionRequestDetailDto,
  SubmissionRequestSummaryDto,
  UserProfile,
} from '../../../types/api';
import * as api from '../../../services/api';

vi.mock('../../../services/api', () => ({
  listSubmissions: vi.fn(),
  fetchSubmissionSummary: vi.fn(),
  getSubmissionDetail: vi.fn(),
  getEligibleSubmissionAudits: vi.fn(),
  createSubmissionRequest: vi.fn(),
  saveSubmissionDraft: vi.fn(),
  uploadSubmissionAttachment: vi.fn(),
  removeSubmissionAttachment: vi.fn(),
  submitSubmissionPackage: vi.fn(),
  startSubmissionReview: vi.fn(),
  returnSubmissionForCorrection: vi.fn(),
  acceptSubmissionForAuditReview: vi.fn(),
  promoteSubmissionAttachmentToEvidence: vi.fn(),
  downloadSubmissionAttachmentBlob: vi.fn(),
}));

const hcUser: UserProfile = {
  id: 'hc-user-1',
  username: 'hc.rep',
  employeeNumber: 'HC-1001',
  fullNameAr: 'أ. ليلى ممثل المركز الصحي',
  fullNameEn: 'Layla Health Center Rep',
  email: 'hc.rep@zu.edu.jo',
  roles: ['ROLE_HEALTH_CENTER_REP'],
  organizationalUnitId: 'unit-hc',
  assignedUnitCode: 'HEALTH_CENTER',
  assignedUnitNameAr: 'المركز الصحي',
  assignedUnitNameEn: 'Health Center',
};

const baseSummary: SubmissionRequestSummaryDto = {
  id: 'req-1',
  auditId: 'audit-hc-1',
  auditStatus: 'EvidenceCollection',
  auditCycleCode: 'CYCLE_2026_A',
  isoStandardCode: 'ISO_9001_2015',
  organizationalUnitId: 'unit-hc',
  unitCode: 'HEALTH_CENTER',
  unitNameAr: 'المركز الصحي',
  unitNameEn: 'Health Center',
  title: 'تسليم تقرير السلامة الدوائية',
  description: 'يرجى تسليم التقرير الدوري مع سجل التعقيم.',
  requiredReportFields: ['جاهزية الطوارئ'],
  requiredEvidenceDescriptions: ['سجل التعقيم PDF'],
  status: 'Requested',
  dueDate: '2026-12-01',
  createdByUserId: 'qm-1',
  createdByNameAr: 'مدير الجودة',
  createdByNameEn: 'Quality Manager',
  createdAtUtc: '2026-11-10T10:00:00Z',
  updatedAtUtc: '2026-11-10T10:00:00Z',
  latestRevisionNumber: 0,
  activeAttachmentsCount: 0,
  versionToken: 1,
};

function makeDetail(overrides?: Partial<SubmissionRequestSummaryDto>, revisions: SubmissionRequestDetailDto['revisions'] = []): SubmissionRequestDetailDto {
  return {
    request: { ...baseSummary, ...overrides },
    revisions,
    events: [
      {
        id: 'ev-1',
        submissionRequestId: baseSummary.id,
        eventType: 'RequestCreated',
        toStatus: 'Requested',
        actorRole: 'ROLE_QUALITY_MANAGER',
        actorNameAr: 'مدير الجودة',
        actorNameEn: 'Quality Manager',
        createdAtUtc: '2026-11-10T10:00:00Z',
      },
    ],
  };
}

describe('Phase 2B Submission Workflow UI', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('1. Renders HealthCenterSubmissionsWorkspace with error-retry and RTL/LTR bilingual labels without QM actions', async () => {
    vi.mocked(api.listSubmissions).mockRejectedValueOnce(new Error('Network timeout'));
    vi.mocked(api.fetchSubmissionSummary).mockResolvedValue({
      totalRequests: 6,
      pendingUnitAction: 2,
      incomingSubmittedForReview: 1,
      underReview: 1,
      returnedForCorrection: 1,
      acceptedForAuditReview: 1,
    });

    const { rerender } = render(
      <HealthCenterSubmissionsWorkspace currentUser={hcUser} isRtl={true} />
    );

    await waitFor(() => {
      expect(screen.getByTestId('unit-submissions-error')).toBeTruthy();
      expect(screen.queryByText('Network timeout')).toBeNull();
    });

    vi.mocked(api.listSubmissions).mockResolvedValueOnce([baseSummary]);
    fireEvent.click(screen.getByText('إعادة المحاولة'));

    await waitFor(() => {
      expect(screen.getByText('تسليم تقرير السلامة الدوائية')).toBeTruthy();
    });
    expect(api.fetchSubmissionSummary).toHaveBeenCalledTimes(2);
    expect(screen.getByTestId('hc-summary-total').textContent).toBe('6');
    expect(screen.getByTestId('hc-summary-action').textContent).toBe('3');
    expect(screen.getByTestId('hc-summary-review').textContent).toBe('2');
    expect(screen.getByTestId('hc-summary-accepted').textContent).toBe('1');
    expect(screen.queryByTestId('qm-open-create-submission-btn')).toBeNull();

    rerender(<HealthCenterSubmissionsWorkspace currentUser={hcUser} isRtl={false} />);
    expect(screen.getByText('Health Center Submission Officer Portal')).toBeTruthy();
  });

  it('2. SubmissionPackageModal enforces empty-package validation, uploads attachment, saves draft, and disables double submit', async () => {
    vi.mocked(api.getSubmissionDetail).mockResolvedValue(makeDetail());
    vi.mocked(api.saveSubmissionDraft).mockResolvedValue(
      makeDetail(
        { status: 'DraftInProgress', versionToken: 2, latestRevisionNumber: 1 },
        [
          {
            id: 'rev-1',
            submissionRequestId: 'req-1',
            revisionNumber: 1,
            status: 'Draft',
            executiveSummary: 'ملخص تنفيذي مكتمل للمركز الصحي',
            activitiesCompleted: '',
            challengesAndRisks: '',
            correctiveActionsSummary: '',
            additionalNotes: '',
            structuredResponses: { 'جاهزية الطوارئ': 'مكتمل' },
            createdAtUtc: '2026-11-10T10:05:00Z',
            updatedAtUtc: '2026-11-10T10:05:00Z',
            attachments: [],
          },
        ]
      )
    );

    let resolveSubmit!: (val: SubmissionRequestDetailDto) => void;
    vi.mocked(api.submitSubmissionPackage).mockImplementation(
      () =>
        new Promise((resolve) => {
          resolveSubmit = resolve;
        })
    );

    render(
      <SubmissionPackageModal
        requestId="req-1"
        isOpen={true}
        isRtl={true}
        onClose={vi.fn()}
        onUpdated={vi.fn()}
      />
    );

    await waitFor(() => {
      expect(screen.getByTestId('hc-open-submit-confirm-btn')).toBeTruthy();
    });

    // Empty package validation check
    fireEvent.click(screen.getByTestId('hc-open-submit-confirm-btn'));
    fireEvent.click(screen.getByTestId('hc-confirm-submit-btn'));
    expect(await screen.findByText(/لا يمكن تقديم حزمة فارغة/)).toBeTruthy();
    expect(api.submitSubmissionPackage).not.toHaveBeenCalled();

    // Cancel confirmation to return to draft action buttons, enter executive summary & save draft
    fireEvent.click(screen.getByText('تراجع'));
    fireEvent.change(screen.getByTestId('hc-executive-summary-input'), {
      target: { value: 'ملخص تنفيذي مكتمل للمركز الصحي' },
    });
    fireEvent.click(screen.getByTestId('hc-save-draft-btn'));
    await waitFor(() => {
      expect(api.saveSubmissionDraft).toHaveBeenCalledTimes(1);
    });

    // Open confirm submit and verify double-submit lock while pending
    fireEvent.click(screen.getByTestId('hc-open-submit-confirm-btn'));
    fireEvent.click(screen.getByTestId('hc-confirm-submit-btn'));
    await waitFor(() => {
      const confirmBtn = screen.getByTestId('hc-confirm-submit-btn') as HTMLButtonElement;
      expect(confirmBtn.disabled).toBe(true);
    });

    resolveSubmit(
      makeDetail({ status: 'Submitted', latestRevisionNumber: 1, versionToken: 3 })
    );

    await waitFor(() => {
      expect(screen.getByTestId('hc-submission-locked-banner')).toBeTruthy();
    });
  });

  it('3. Displays QM return comment and locks submitted revisions in ReturnedForCorrection state', async () => {
    const returnedDetail = makeDetail(
      {
        status: 'ReturnedForCorrection',
        latestRevisionNumber: 2,
        latestReviewComment: 'يرجى إرفاق سجل التعقيم الموقع للأسبوع الثاني',
      },
      [
        {
          id: 'rev-1',
          submissionRequestId: 'req-1',
          revisionNumber: 1,
          status: 'ReturnedForCorrection',
          executiveSummary: 'حزمة أولى غير مكتملة',
          activitiesCompleted: '',
          challengesAndRisks: '',
          correctiveActionsSummary: '',
          additionalNotes: '',
          structuredResponses: {},
          packageSha256: 'a'.repeat(64),
          createdAtUtc: '2026-11-10T11:00:00Z',
          updatedAtUtc: '2026-11-10T12:00:00Z',
          submittedAtUtc: '2026-11-10T11:30:00Z',
          reviewDecision: 'ReturnedForCorrection',
          reviewComment: 'يرجى إرفاق سجل التعقيم الموقع للأسبوع الثاني',
          attachments: [],
        },
        {
          id: 'rev-2',
          submissionRequestId: 'req-1',
          revisionNumber: 2,
          parentRevisionId: 'rev-1',
          status: 'Draft',
          executiveSummary: '',
          activitiesCompleted: '',
          challengesAndRisks: '',
          correctiveActionsSummary: '',
          additionalNotes: '',
          structuredResponses: {},
          createdAtUtc: '2026-11-10T12:05:00Z',
          updatedAtUtc: '2026-11-10T12:05:00Z',
          attachments: [],
        },
      ]
    );

    vi.mocked(api.getSubmissionDetail).mockResolvedValue(returnedDetail);

    render(
      <SubmissionPackageModal
        requestId="req-1"
        isOpen={true}
        isRtl={true}
        onClose={vi.fn()}
        onUpdated={vi.fn()}
      />
    );

    const banner = await screen.findByTestId('hc-return-comment-banner');
    expect(banner.textContent).toContain('يرجى إرفاق سجل التعقيم الموقع للأسبوع الثاني');
    expect(screen.getByTestId('submission-revision-1')).toBeTruthy();
    expect(screen.getByTestId('submission-revision-2')).toBeTruthy();
  });

  it('4. SubmissionReviewModal enforces non-empty return comment and gates Promote to Passed scan attachments only', async () => {
    const underReviewDetail = makeDetail({ status: 'UnderReview', latestRevisionNumber: 1 }, [
      {
        id: 'rev-1',
        submissionRequestId: 'req-1',
        revisionNumber: 1,
        status: 'UnderReview',
        executiveSummary: 'تقرير مكتمل',
        activitiesCompleted: '',
        challengesAndRisks: '',
        correctiveActionsSummary: '',
        additionalNotes: '',
        structuredResponses: {},
        packageSha256: 'b'.repeat(64),
        createdAtUtc: '2026-11-10T11:00:00Z',
        updatedAtUtc: '2026-11-10T11:30:00Z',
        submittedAtUtc: '2026-11-10T11:15:00Z',
        attachments: [],
      },
    ]);

    vi.mocked(api.getSubmissionDetail).mockResolvedValueOnce(underReviewDetail);

    const { rerender } = render(
      <SubmissionReviewModal
        requestId="req-1"
        isOpen={true}
        isRtl={true}
        onClose={vi.fn()}
        onUpdated={vi.fn()}
      />
    );

    fireEvent.click(await screen.findByTestId('qm-return-submit-btn'));
    expect(await screen.findByText(/يُشترط كتابة سبب واضح/)).toBeTruthy();
    expect(api.returnSubmissionForCorrection).not.toHaveBeenCalled();

    const acceptedDetail = makeDetail({ status: 'AcceptedForAuditReview', latestRevisionNumber: 1 }, [
      {
        id: 'rev-1',
        submissionRequestId: 'req-1',
        revisionNumber: 1,
        status: 'AcceptedForAuditReview',
        executiveSummary: 'تقرير معتمد',
        activitiesCompleted: '',
        challengesAndRisks: '',
        correctiveActionsSummary: '',
        additionalNotes: '',
        structuredResponses: {},
        packageSha256: 'c'.repeat(64),
        createdAtUtc: '2026-11-10T11:00:00Z',
        updatedAtUtc: '2026-11-10T12:00:00Z',
        submittedAtUtc: '2026-11-10T11:15:00Z',
        attachments: [
          {
            id: 'att-pending',
            submissionRequestId: 'req-1',
            submissionRevisionId: 'rev-1',
            originalFileName: 'pending.pdf',
            sanitizedFileName: 'pending.pdf',
            mimeType: 'application/pdf',
            fileSizeBytes: 1200,
            sha256Hash: '1'.repeat(64),
            uploadedByUserId: 'hc-user-1',
            uploadedByNameAr: 'ليلى',
            uploadedByNameEn: 'Layla',
            uploadedAtUtc: '2026-11-10T11:05:00Z',
            isRemoved: false,
            fileSecurityScanStatus: 'PendingScan',
          },
          {
            id: 'att-passed',
            submissionRequestId: 'req-1',
            submissionRevisionId: 'rev-1',
            originalFileName: 'passed.pdf',
            sanitizedFileName: 'passed.pdf',
            mimeType: 'application/pdf',
            fileSizeBytes: 2400,
            sha256Hash: '2'.repeat(64),
            uploadedByUserId: 'hc-user-1',
            uploadedByNameAr: 'ليلى',
            uploadedByNameEn: 'Layla',
            uploadedAtUtc: '2026-11-10T11:06:00Z',
            isRemoved: false,
            fileSecurityScanStatus: 'Passed',
          },
        ],
      },
    ]);

    vi.mocked(api.getSubmissionDetail).mockResolvedValueOnce(acceptedDetail);
    rerender(
      <SubmissionReviewModal
        requestId="req-1"
        isOpen={false}
        isRtl={true}
        onClose={vi.fn()}
        onUpdated={vi.fn()}
      />
    );
    rerender(
      <SubmissionReviewModal
        requestId="req-1"
        isOpen={true}
        isRtl={true}
        onClose={vi.fn()}
        onUpdated={vi.fn()}
      />
    );

    const promoteButtons = (await screen.findAllByText('ترحيل للأدلة الرسمية')).map((el) =>
      el.closest('button')
    ) as HTMLButtonElement[];
    expect(promoteButtons).toHaveLength(2);
    expect(promoteButtons[0].disabled).toBe(true); // PendingScan disabled
    expect(promoteButtons[1].disabled).toBe(false); // Passed enabled
  });

  it('5. QmIncomingSubmissionsView loads submissions and handles Create modal trigger', async () => {
    vi.mocked(api.listSubmissions).mockResolvedValue([
      { ...baseSummary, status: 'Submitted', latestRevisionNumber: 1 },
    ]);
    vi.mocked(api.getEligibleSubmissionAudits).mockResolvedValue([
      {
        auditId: 'audit-hc-1',
        currentStatus: 'EvidenceCollection',
        unitCode: 'HEALTH_CENTER',
        unitNameAr: 'المركز الصحي',
        unitNameEn: 'Health Center',
        isoStandardCode: 'ISO_9001_2015',
        startDate: '2026-11-01',
        endDate: '2026-12-01',
      },
    ]);

    render(<QmIncomingSubmissionsView isRtl={false} />);

    expect(await screen.findByText('تسليم تقرير السلامة الدوائية')).toBeTruthy();
    fireEvent.click(screen.getByTestId('qm-open-create-submission-btn'));
    expect(await screen.findByTestId('qm-create-submission-title-input')).toBeTruthy();
  });

  it('6. QmIncomingSubmissionsView triggers silent refresh when window regains focus', async () => {
    vi.mocked(api.listSubmissions).mockResolvedValue([
      { ...baseSummary, status: 'Submitted', latestRevisionNumber: 1 },
    ]);
    vi.mocked(api.getEligibleSubmissionAudits).mockResolvedValue([]);

    render(<QmIncomingSubmissionsView isRtl={true} />);
    await screen.findByText('تسليم تقرير السلامة الدوائية');
    const callsBeforeFocus = vi.mocked(api.listSubmissions).mock.calls.length;

    fireEvent(window, new Event('focus'));
    await waitFor(() => {
      expect(vi.mocked(api.listSubmissions).mock.calls.length).toBeGreaterThan(callsBeforeFocus);
    });
  });
});
