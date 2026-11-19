import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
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
});

