import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { ALL_REGISTERED_UNIT_CODES, ENTITY_WORKSPACE_REGISTRY } from './entities/registry/entityWorkspaceRegistry';
import { resolveEntityWorkspace } from './entities/registry/entityWorkspaceResolver';
import { FacultyInformationTechnologyWorkspace } from './entities/colleges/FacultyInformationTechnologyWorkspace';
import { FacultyDentistryWorkspace } from './entities/colleges/FacultyDentistryWorkspace';
import { LibraryWorkspace } from './entities/units/LibraryWorkspace';
import { ProcurementWorkspace } from './entities/units/ProcurementWorkspace';
import { HealthCenterWorkspace } from './entities/units/HealthCenterWorkspace';
import { UnmappedEntityWorkspace } from './entities/shared/UnmappedEntityWorkspace';
import { QmCommandCenter } from './components/dashboard/QmCommandCenter';
import * as api from './services/api';
import type { OrganizationalUnit } from './types/api';

vi.mock('./services/api', async (importOriginal) => {
  const actual = await importOriginal<typeof import('./services/api')>();
  return {
    ...actual,
    fetchEntityRequirementsGuide: vi.fn(),
    fetchPolicies: vi.fn(),
    listSubmissions: vi.fn(),
    fetchV2Findings: vi.fn(),
    fetchV2EvidenceOverview: vi.fn(),
    fetchV2Reports: vi.fn(),
    fetchV2InstitutionalOverview: vi.fn(),
    searchV2Institutional: vi.fn()
  };
});

describe('TASK V2-09 — Dedicated 23 Entity Workspaces & Registry Resolution', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('registers all 23 operational entities (16 colleges + 7 admin/service) with distinct dedicated components', () => {
    expect(ALL_REGISTERED_UNIT_CODES).toHaveLength(23);
    expect(ENTITY_WORKSPACE_REGISTRY.FAC_IT.component).toBe(FacultyInformationTechnologyWorkspace);
    expect(ENTITY_WORKSPACE_REGISTRY.FAC_DENTISTRY.component).toBe(FacultyDentistryWorkspace);
    expect(ENTITY_WORKSPACE_REGISTRY.LIBRARY.component).toBe(LibraryWorkspace);
    expect(ENTITY_WORKSPACE_REGISTRY.PROCUREMENT.component).toBe(ProcurementWorkspace);
    expect(ENTITY_WORKSPACE_REGISTRY.HEALTH_CENTER.component).toBe(HealthCenterWorkspace);

    const uniqueComponents = new Set(Object.values(ENTITY_WORKSPACE_REGISTRY).map((d) => d.component));
    expect(uniqueComponents.size).toBe(23);
  });

  it('rejects unknown and structural units without silently falling back to HEALTH_CENTER', () => {
    const structuralUnit: OrganizationalUnit = {
      id: 'root-1',
      code: 'ROOT',
      nameAr: 'رئاسة الجامعة',
      nameEn: 'University Presidency',
      unitType: 'Root',
      parentUnitId: null
    };

    const resStructural = resolveEntityWorkspace(structuralUnit, [structuralUnit]);
    expect(resStructural.status).toBe('unmapped');
    if (resStructural.status === 'unmapped') {
      expect(resStructural.reason).toBe('STRUCTURAL_ONLY_UNIT');
    }

    const resUnknown = resolveEntityWorkspace('NON_EXISTENT_UNIT', []);
    expect(resUnknown.status).toBe('unmapped');
    if (resUnknown.status === 'unmapped') {
      expect(resUnknown.reason).toBe('UNKNOWN_UNIT_CODE');
      render(<UnmappedEntityWorkspace unitCode={resUnknown.unitCode} reason={resUnknown.reason} isRtl={false} />);
      expect(screen.getByTestId('unmapped-entity-workspace')).toHaveTextContent('NON_EXISTENT_UNIT');
    }
  });

  it('renders dedicated FacultyInformationTechnologyWorkspace with live backend guide & submissions for FAC_IT', async () => {
    const itUnit: OrganizationalUnit = {
      id: 'u-fac-it',
      code: 'FAC_IT',
      nameAr: 'كلية تكنولوجيا المعلومات',
      nameEn: 'Faculty of Information Technology',
      unitType: 'AcademicFaculty',
      parentUnitId: null
    };

    vi.mocked(api.fetchEntityRequirementsGuide).mockResolvedValue({
      checklistId: 'chk-col',
      checklistCode: 'ZU_V2_BOOK',
      version: '2.0',
      titleAr: 'دليل الكليات',
      titleEn: 'Colleges Guide',
      unitCode: 'FAC_IT',
      unitNameAr: itUnit.nameAr,
      unitNameEn: itUnit.nameEn,
      domains: [
        {
          id: 'd-1',
          domainCode: 'COM-01',
          domainScope: 'Shared',
          titleAr: 'الحوكمة الأكاديمية',
          titleEn: 'Academic Governance',
          sequenceOrder: 1,
          questions: [
            {
              id: 'q-1',
              domainId: 'd-1',
              domainCode: 'COM-01',
              questionCode: 'COM-01-Q01',
              sequenceInDomain: 1,
              sequenceGlobal: 1,
              questionTextAr: 'هل يوجد توصيف للمساقات؟',
              questionTextEn: 'Are course specifications documented?',
              isMandatory: true,
              requiredEvidenceCodes: []
            }
          ],
          requiredEvidenceItems: []
        }
      ]
    });
    vi.mocked(api.listSubmissions).mockResolvedValue([]);

    render(
      <FacultyInformationTechnologyWorkspace
        unit={itUnit}
        lang="en"
        isQualityManager={false}
        isRepresentative={true}
        audits={[]}
      />
    );

    expect(screen.getByTestId('dedicated-workspace-FAC_IT')).toBeInTheDocument();
    expect(screen.getByText('Faculty of Information Technology')).toBeInTheDocument();

    fireEvent.click(screen.getByTestId('v2-subtab-checklist'));
    await waitFor(() => {
      expect(api.fetchEntityRequirementsGuide).toHaveBeenCalledWith('FAC_IT');
      expect(screen.getByText(/COM-01-Q01/)).toBeInTheDocument();
    });
  });

  it('QmCommandCenter search never falls back to HEALTH_CENTER for an unmapped unit', async () => {
    vi.mocked(api.fetchV2InstitutionalOverview).mockResolvedValue({
      totalSupportedEntities: 1,
      totalColleges: 0,
      totalAdminAndServiceEntities: 1,
      activeAudits: 0,
      draftAudits: 0,
      auditsAwaitingAction: 0,
      auditsInProgress: 0,
      completedAudits: 0,
      institutionalComplianceRate: 0,
      pendingSubmissions: 0,
      incomingSubmissions: 0,
      pendingReviews: 0,
      verifiedEvidence: 0,
      missingEvidence: 0,
      openFindings: 0,
      correctiveActionsInProgress: 0,
      overdueCorrectiveActions: 0,
      policiesCount: 0,
      auditsByStatus: {
        draft: 0,
        ready: 0,
        evidenceCollection: 0,
        assessment: 0,
        qualityReview: 0,
        correctiveActions: 0,
        capPlanRequired: 0,
        readyForClosure: 0,
        closed: 0
      },
      submissions: {
        totalRequests: 0,
        pendingUnitAction: 0,
        incomingSubmittedForReview: 0,
        underReview: 0,
        returnedForCorrection: 0,
        acceptedForAuditReview: 0
      },
      entities: [],
      recentlyCompletedActivities: []
    });
    vi.mocked(api.fetchV2Findings).mockResolvedValue([]);
    vi.mocked(api.fetchV2EvidenceOverview).mockResolvedValue({
      totalDocuments: 0,
      totalVerifiedVersions: 0,
      totalMissingQuestions: 0,
      documents: [],
      missingEvidenceAudits: []
    });
    vi.mocked(api.fetchV2Reports).mockResolvedValue([]);
    vi.mocked(api.searchV2Institutional).mockResolvedValue({
      query: 'UNMAPPED',
      totalResults: 1,
      items: [
        {
          itemType: 'Entity',
          id: 'unmapped-1',
          unitId: 'unmapped-1',
          unitCode: 'UNMAPPED_UNIT',
          unitNameAr: 'وحدة غير معرفة',
          unitNameEn: 'Unmapped Unit',
          titleAr: 'وحدة غير معرفة',
          titleEn: 'Unmapped Unit',
          status: 'Active'
        }
      ]
    });

    const onOpenEntityWorkspace = vi.fn();
    render(
      <QmCommandCenter
        isRtl={false}
        audits={[]}
        onNavigateTab={vi.fn()}
        onDrilldownAudits={vi.fn()}
        onOpenEntityWorkspace={onOpenEntityWorkspace}
        onScheduleAudit={vi.fn()}
        onOpenAuditDetails={vi.fn()}
        onOpenEvidenceWorkspace={vi.fn()}
        onOpenFindings={vi.fn()}
        onOpenReport={vi.fn()}
      />
    );

    const searchInput = screen.getByTestId('qm-global-search-input');
    fireEvent.change(searchInput, { target: { value: 'UNMAPPED' } });
    fireEvent.submit(searchInput.closest('form')!);

    await waitFor(() => {
      expect(screen.getAllByText('Unmapped Unit').length).toBeGreaterThan(0);
    });

    fireEvent.click(screen.getAllByText('Unmapped Unit')[0]);
    expect(onOpenEntityWorkspace).not.toHaveBeenCalled();
  });
});
