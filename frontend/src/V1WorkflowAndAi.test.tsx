import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { getV1NextTransition } from './components/audits/AuditTransitionModal';
import { PolicyManagerView } from './components/policies/PolicyManagerView';
import { AiReviewPanelModal } from './components/audits/AiReviewPanelModal';
import * as api from './services/api';

vi.mock('./services/api', async () => {
  const actual = await vi.importActual<typeof import('./services/api')>('./services/api');
  return {
    ...actual,
    fetchPolicies: vi.fn(),
    fetchAiStatus: vi.fn(),
    fetchAiDrafts: vi.fn(),
    runAiAuditAnalysis: vi.fn(),
    recordQmDraftDecision: vi.fn(),
  };
});

describe('V1 Priority 5 & 6 UI Workflows', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('resolves exact V1 allowed transitions T-03, T-04, T-07, T-10', () => {
    expect(getV1NextTransition('EvidenceCollection')?.code).toBe('T-03');
    expect(getV1NextTransition('Assessment')?.code).toBe('T-04');
    expect(getV1NextTransition('QualityReview')?.code).toBe('T-07');
    expect(getV1NextTransition('ReadyForClosure')?.requiresClosureFields).toBe(true);
    expect(getV1NextTransition('Closed')).toBeNull();
  });

  it('PolicyManagerView displays Health Center policies and Add button for Quality Manager', async () => {
    vi.mocked(api.fetchPolicies).mockResolvedValue([
      {
        id: '11111111-1111-1111-1111-111111111111',
        policyCode: 'ZU-HC-POL-01',
        titleAr: 'سياسة مكافحة العدوى بالمركز الصحي',
        titleEn: 'Infection Control Policy',
        category: 'HealthCenterProtocol',
        unitCode: 'HEALTH_CENTER',
        isoClauseReference: 'ISO 21001:2025 - 8.5.1',
        version: '1.0',
        status: 'Active',
        ownerNameAr: 'مدير المركز الصحي',
        summaryAr: 'تعقيم يومي',
        createdAtUtc: '2026-11-12T10:00:00Z',
        updatedAtUtc: '2026-11-12T10:00:00Z'
      }
    ]);

    render(<PolicyManagerView isQualityManager={true} isRtl={true} />);

    await waitFor(() => {
      expect(screen.getByText('ZU-HC-POL-01')).toBeInTheDocument();
      expect(screen.getByText('سياسة مكافحة العدوى بالمركز الصحي')).toBeInTheDocument();
    });
    expect(screen.getByText('إضافة سياسة / إجراء جديد')).toBeInTheDocument();
  });

  it('AiReviewPanelModal degrades gracefully when local AI service is offline', async () => {
    vi.mocked(api.fetchAiStatus).mockResolvedValue({
      enabled: true,
      isOnline: false,
      airGapped: true,
      serviceBaseUrl: 'http://127.0.0.1:8001',
      ollamaConnected: false,
      ollamaModelReady: false,
      availableModels: [],
      errorMessage: 'Offline'
    });
    vi.mocked(api.fetchAiDrafts).mockResolvedValue({
      auditId: '22222222-2222-2222-2222-222222222222',
      degradedMode: false,
      usedModelNames: [],
      summaryByCategory: {},
      evaluatedEvidenceCount: 0,
      advisoryOnly: true,
      drafts: []
    });

    render(
      <AiReviewPanelModal
        isOpen={true}
        onClose={() => {}}
        isRtl={true}
        audit={{
          id: '22222222-2222-2222-2222-222222222222',
          organizationalUnitId: '33333333-3333-3333-3333-333333333333',
          organizationalUnitCode: 'HEALTH_CENTER',
          organizationalUnitNameAr: 'المركز الصحي',
          organizationalUnitNameEn: 'Health Center',
          unitType: 'ServiceUnit',
          isoStandardId: '44444444-4444-4444-4444-444444444444',
          standardCode: 'ISO21001:2025',
          standardTitleAr: 'نظام إدارة المؤسسات التعليمية',
          currentStatus: 'Assessment',
          startDate: '2026-11-12',
          endDate: '2026-11-15',
          createdAtUtc: '2026-11-12T10:00:00Z'
        }}
      />
    );

    await waitFor(() => {
      expect(screen.getByText(/خدمة AI غير متصلة/)).toBeInTheDocument();
    });
    expect(screen.getByText(/مخرجات استشارية/)).toBeInTheDocument();
  });

  const sampleAudit = {
    id: '22222222-2222-2222-2222-222222222222',
    organizationalUnitId: '33333333-3333-3333-3333-333333333333',
    organizationalUnitCode: 'HEALTH_CENTER',
    organizationalUnitNameAr: 'المركز الصحي',
    organizationalUnitNameEn: 'Health Center',
    unitType: 'ServiceUnit',
    isoStandardId: '44444444-4444-4444-4444-444444444444',
    standardCode: 'ISO9001:2015',
    standardTitleAr: 'نظام إدارة الجودة',
    currentStatus: 'QualityReview',
    startDate: '2026-11-12',
    endDate: '2026-11-15',
    createdAtUtc: '2026-11-12T10:00:00Z',
  };

  it('AiReviewPanelModal supports Reject reason, EditAndAccept, per-draft recordFormal isolation, badges & traces', async () => {
    vi.mocked(api.fetchAiStatus).mockResolvedValue({
      enabled: true,
      isOnline: true,
      operationalState: 'READY',
      airGapped: true,
      serviceBaseUrl: 'http://127.0.0.1:8001',
      configuredModel: 'qwen3:4b-instruct',
      ollamaConnected: true,
      ollamaModelReady: true,
      availableModels: ['qwen3:4b-instruct'],
    });

    const draft1 = {
      draftId: 'DRAFT-1',
      auditId: sampleAudit.id,
      sessionId: 'SESS-1',
      criterionId: 'CRIT-1',
      itemCode: 'HC-9.2',
      clauseReference: '9.2',
      criteriaText: 'التدقيق الداخلي للمركز الصحي',
      aiConclusionCategory: 'REQUIRES_HUMAN_REVIEW',
      summaryAr: 'ملخص أصلي من الذكاء الاصطناعي للمعيار الأول',
      matchedLocators: [],
      modelNames: ['qwen3:4b-instruct'],
      degradedMode: false,
      advisoryOnly: true,
      generatedAtUtc: '2026-11-21T10:00:00Z',
      qmDecisionStatus: 'PendingReview',
    };
    const draft2 = {
      draftId: 'DRAFT-2',
      auditId: sampleAudit.id,
      sessionId: 'SESS-1',
      criterionId: 'CRIT-2',
      itemCode: 'HC-10.2',
      clauseReference: '10.2',
      criteriaText: 'الإجراءات التصحيحية بالمركز الصحي',
      aiConclusionCategory: 'VERIFIED_NONCONFORMITY',
      summaryAr: 'عدم مطابقة مؤكد في المعيار الثاني',
      matchedLocators: [],
      modelNames: ['qwen3:4b-instruct'],
      degradedMode: false,
      advisoryOnly: true,
      generatedAtUtc: '2026-11-21T10:00:00Z',
      qmDecisionStatus: 'PendingReview',
    };

    vi.mocked(api.fetchAiDrafts).mockResolvedValue({
      auditId: sampleAudit.id,
      lastRunSessionId: 'SESS-1',
      executionStatus: 'COMPLETED_WITH_LLM',
      usedLlmInference: true,
      degradedMode: false,
      usedModelNames: ['qwen3:4b-instruct'],
      summaryByCategory: { REQUIRES_HUMAN_REVIEW: 1, VERIFIED_NONCONFORMITY: 1 },
      evaluatedEvidenceCount: 1,
      advisoryOnly: true,
      agentTraces: [
        {
          id: 't1',
          sequenceNumber: 1,
          traceId: 'TR-1',
          criterionId: 'CRIT-1',
          agentRole: 'COMPLIANCE_GAP',
          agentStatus: 'SUCCESS',
          modelName: 'qwen3:4b-instruct',
          executionTimeMs: 420.5,
          inputSummary: 'in',
          outputSummary: 'out',
          createdAtUtc: '2026-11-21T10:00:00Z',
        },
      ],
      drafts: [draft1, draft2],
    });

    vi.mocked(api.recordQmDraftDecision).mockImplementation(async (_auditId, draftId, req) => ({
      ...(draftId === 'DRAFT-1' ? draft1 : draft2),
      qmDecisionStatus: req.decision === 'EditAndAccept' ? 'EditedAndAccepted' : req.decision === 'Reject' ? 'Rejected' : 'Accepted',
      qmEditedSummaryAr: req.editedSummaryAr || null,
      qmOverrideReason: req.overrideReason || null,
    }));

    render(<AiReviewPanelModal isOpen={true} onClose={() => {}} isRtl={true} audit={sampleAudit} />);

    await waitFor(() => {
      expect(screen.getByText(/State: READY/)).toBeInTheDocument();
    });
    expect(screen.getByText('يتطلب مراجعة المدقق البشري')).toBeInTheDocument();
    expect(screen.getByText('عدم مطابقة مؤكد (مقترح)')).toBeInTheDocument();

    // Toggle traces panel
    fireEvent.click(screen.getByRole('button', { name: /سجل الوكلاء \(1\)/ }));
    expect(screen.getByText(/COMPLIANCE_GAP/)).toBeInTheDocument();

    // Per-draft checkbox isolation: check ONLY first draft checkbox, verify second stays unchecked
    const checkboxes = screen.getAllByRole('checkbox');
    expect(checkboxes).toHaveLength(2);
    fireEvent.click(checkboxes[0]);
    expect((checkboxes[0] as HTMLInputElement).checked).toBe(true);
    expect((checkboxes[1] as HTMLInputElement).checked).toBe(false);

    // Reject requires non-empty reason
    const rejectBtns = screen.getAllByRole('button', { name: /رفض المسودة/ });
    fireEvent.click(rejectBtns[0]);
    const confirmRejectBtn = screen.getByRole('button', { name: /تأكيد الرفض المسبب/ });
    expect(confirmRejectBtn).toBeDisabled();
    fireEvent.change(screen.getByPlaceholderText(/سبب رفض مسودة الذكاء الاصطناعي/), {
      target: { value: 'الدليل المرفق لا يغطي الفترة المطلوبة' },
    });
    expect(confirmRejectBtn).not.toBeDisabled();
    fireEvent.click(confirmRejectBtn);

    await waitFor(() => {
      expect(api.recordQmDraftDecision).toHaveBeenCalledWith(sampleAudit.id, 'DRAFT-1', {
        decision: 'Reject',
        qmFinalCategory: undefined,
        editedSummaryAr: undefined,
        overrideReason: 'الدليل المرفق لا يغطي الفترة المطلوبة',
        recordFormalFinding: false,
      });
    });

    // EditAndAccept on second draft sends editedSummaryAr + overrideReason and keeps recordFormalFinding=false (isolated)
    const editAcceptBtns = screen.getAllByRole('button', { name: /تعديل الصياغة والاعتماد/ });
    fireEvent.click(editAcceptBtns[1]);
    fireEvent.change(screen.getByPlaceholderText(/الصياغة المعدلة المعتمدة/), {
      target: { value: 'صياغة معدلة معتمدة من مدير الجودة' },
    });
    fireEvent.change(screen.getByPlaceholderText(/مبرر تعديل الصياغة/), {
      target: { value: 'توضيح النطاق الزمني للمخالفة' },
    });
    fireEvent.click(screen.getByRole('button', { name: /حفظ الصياغة واعتماد المسودة/ }));

    await waitFor(() => {
      expect(api.recordQmDraftDecision).toHaveBeenCalledWith(sampleAudit.id, 'DRAFT-2', {
        decision: 'EditAndAccept',
        qmFinalCategory: undefined,
        editedSummaryAr: 'صياغة معدلة معتمدة من مدير الجودة',
        overrideReason: 'توضيح النطاق الزمني للمخالفة',
        recordFormalFinding: false,
      });
    });
  });

  it('AiReviewPanelModal enforces read-only mode when audit is Closed', async () => {
    vi.mocked(api.fetchAiStatus).mockResolvedValue({
      enabled: true,
      isOnline: true,
      operationalState: 'READY',
      airGapped: true,
      serviceBaseUrl: 'http://127.0.0.1:8001',
      configuredModel: 'qwen3:4b-instruct',
      ollamaConnected: true,
      ollamaModelReady: true,
      availableModels: ['qwen3:4b-instruct'],
    });
    vi.mocked(api.fetchAiDrafts).mockResolvedValue({
      auditId: sampleAudit.id,
      degradedMode: false,
      usedModelNames: ['qwen3:4b-instruct'],
      summaryByCategory: { OBSERVATION: 1 },
      evaluatedEvidenceCount: 1,
      advisoryOnly: true,
      drafts: [
        {
          draftId: 'DRAFT-CLOSED',
          auditId: sampleAudit.id,
          sessionId: 'SESS-C',
          criterionId: 'CRIT-C',
          itemCode: 'HC-01',
          clauseReference: '4.1',
          criteriaText: 'بند مغلق',
          aiConclusionCategory: 'OBSERVATION',
          summaryAr: 'ملخص',
          matchedLocators: [],
          modelNames: ['qwen3:4b-instruct'],
          degradedMode: false,
          advisoryOnly: true,
          generatedAtUtc: '2026-11-21T10:00:00Z',
          qmDecisionStatus: 'PendingReview',
        },
      ],
    });

    render(
      <AiReviewPanelModal
        isOpen={true}
        onClose={() => {}}
        isRtl={true}
        audit={{ ...sampleAudit, currentStatus: 'Closed' }}
      />
    );

    await waitFor(() => {
      expect(screen.getByText(/عملية التدقيق مغلقة رسمياً \(Closed\)/)).toBeInTheDocument();
    });
    expect(screen.getByRole('button', { name: /تشغيل التحليل الاستشاري/ })).toBeDisabled();
    expect(screen.getByRole('button', { name: /اعتماد التوصية/ })).toBeDisabled();
    expect(screen.getByRole('button', { name: /تعديل الصياغة والاعتماد/ })).toBeDisabled();
    expect(screen.getByRole('button', { name: /رفض المسودة/ })).toBeDisabled();
  });
});

