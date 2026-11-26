import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import App from './App';
import { StandardsCatalogView } from './components/standards/StandardsCatalogView';
import { AuditScopeModal } from './components/audits/AuditScopeModal';
import { AuditFindingsCapModal } from './components/audits/AuditFindingsCapModal';
import { EvidenceWorkspaceModal } from './components/evidence/EvidenceWorkspaceModal';
import { PolicyManagerView } from './components/policies/PolicyManagerView';
import { AuditReportModal } from './components/audits/AuditReportModal';
import * as api from './services/api';
import type {
  AuditItem,
  AuditDetail,
  AuditScopeDto,
  AuditFindingItemDto,
  CapProjectionDto,
  CapEventItemDto,
  DashboardMetrics,
  EvidenceDocumentDto,
  EvidenceVersionDto,
  IsoStandard,
  IsoStandardCatalogDto,
  OfficialAuditReportDto,
  OrganizationalUnit,
  PolicyDetailDto,
  PolicyDto,
  UserProfile,
} from './types/api';

vi.mock('./services/api', async () => {
  const actual = await vi.importActual<typeof import('./services/api')>('./services/api');
  return {
    ...actual,
    getAuthToken: vi.fn(),
    getCurrentUser: vi.fn(),
    fetchHealth: vi.fn(),
    fetchDashboardMetrics: vi.fn(),
    fetchOrganizationalUnits: vi.fn(),
    fetchQualityOfficers: vi.fn(),
    fetchCandidateUsers: vi.fn(),
    fetchStandards: vi.fn(),
    fetchStandardCatalog: vi.fn(),
    ratifyStandardCatalog: vi.fn(),
    fetchAudits: vi.fn(),
    fetchAuditCycles: vi.fn(),
    fetchAuditScope: vi.fn(),
    upsertAuditScopeClassifications: vi.fn(),
    authorizeScopeExemption: vi.fn(),
    ratifyAuditScope: vi.fn(),
    fetchAuditFindings: vi.fn(),
    logAuditFinding: vi.fn(),
    fetchCapProjection: vi.fn(),
    rebuildCapProjection: vi.fn(),
    fetchCapEvents: vi.fn(),
    submitCapEvent: vi.fn(),
    fetchAuditEvidenceSummary: vi.fn(),
    fetchEvidenceDocuments: vi.fn(),
    fetchAuditEvidenceVersions: vi.fn(),
    mapEvidenceRequirement: vi.fn(),
    supersedeEvidenceVersion: vi.fn(),
    revokeEvidenceVersion: vi.fn(),
    downloadEvidenceVersion: vi.fn(),
    fetchPolicies: vi.fn(),
    fetchPolicyById: vi.fn(),
    createPolicyVersion: vi.fn(),
    uploadPolicyDocument: vi.fn(),
    downloadPolicyVersionDocument: vi.fn(),
    linkPolicyRequirements: vi.fn(),
    linkPolicyAudit: vi.fn(),
    archivePolicy: vi.fn(),
    fetchOfficialAuditReport: vi.fn(),
    previewOfficialAuditReportWithOverrides: vi.fn(),
    finalizeOfficialAuditReport: vi.fn(),
    exportOfficialAuditReport: vi.fn(),
    assignLeadAuditor: vi.fn(),
  };
});

const qmUser: UserProfile = {
  id: 'qm-1',
  username: 'qm.zarqa',
  fullNameAr: 'د. مدير الجودة',
  fullNameEn: 'Dr. Quality Manager',
  email: 'qm@zu.edu.jo',
  roles: ['ROLE_QUALITY_MANAGER'],
  assignedUnitId: null,
};

const hcAudit: AuditItem = {
  id: 'audit-hc-1',
  auditCycleId: 'cycle-2026',
  auditCycleCode: 'CYCLE_2026',
  organizationalUnitId: 'unit-hc',
  organizationalUnitCode: 'HEALTH_CENTER',
  organizationalUnitNameAr: 'المركز الصحي',
  organizationalUnitNameEn: 'Health Center',
  unitType: 'Administrative',
  isoStandardId: 'std-21001',
  standardCode: 'ISO_21001_2025',
  standardTitleAr: 'نظم إدارة المؤسسات التعليمية',
  currentStatus: 'Assessment',
  startDate: '2026-11-01',
  endDate: '2026-11-15',
  leadAuditorUserId: 'aud-1',
  leadAuditorNameAr: 'أ. المدقق الرئيس',
  leadAuditorEmail: 'lead@zu.edu.jo',
  createdAtUtc: '2026-10-20T08:00:00Z',
};

const seededCatalog: IsoStandardCatalogDto = {
  standardId: 'std-21001',
  code: 'ISO_21001_2025',
  titleAr: 'نظم إدارة المؤسسات التعليمية ISO 21001:2025',
  titleEn: 'Educational Organizations Management Systems ISO 21001:2025',
  versionYear: 2025,
  clausesCount: 1,
  requirementsCount: 2,
  catalogSha256Fingerprint: 'a'.repeat(64),
  ratification: null,
  clauses: [
    {
      clauseId: 'cl-4',
      clauseNumber: '4.1',
      titleAr: 'فهم المؤسسة وسياقها',
      titleEn: 'Understanding the organization and its context',
      requirements: [
        {
          requirementId: 'req-1',
          clauseId: 'cl-4',
          clauseNumber: '4.1',
          requirementCode: 'REQ-4.1.1',
          descriptionAr: 'تحديد القضايا الداخلية والخارجية للمركز الصحي',
          descriptionEn: 'Determine internal and external issues',
          isMandatory: true,
        },
        {
          requirementId: 'req-2',
          clauseId: 'cl-4',
          clauseNumber: '4.1',
          requirementCode: 'REQ-4.1.2',
          descriptionAr: 'تحديد متطلبات المتلقين للخدمات الصحية',
          descriptionEn: 'Determine stakeholder requirements',
          isMandatory: true,
        },
      ],
    },
  ],
};

const emptyCatalog: IsoStandardCatalogDto = {
  standardId: 'std-empty',
  code: 'ISO_9001_2015',
  titleAr: 'معيار غير محمل',
  titleEn: 'Unseeded Standard',
  versionYear: 2015,
  clausesCount: 0,
  requirementsCount: 0,
  catalogSha256Fingerprint: 'b'.repeat(64),
  ratification: null,
  clauses: [],
};

describe('V1 Quality Manager UI Completion Workflows', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.getAuthToken).mockReturnValue('token-123');
    vi.mocked(api.getCurrentUser).mockReturnValue(qmUser);
  });

  it('1. StandardsCatalogView shows honest empty state when requirementsCount is 0 and ratifies populated catalog', async () => {
    const stds: IsoStandard[] = [
      {
        id: 'std-empty',
        code: 'ISO_9001_2015',
        titleAr: 'معيار غير محمل',
        titleEn: 'Unseeded Standard',
        versionYear: 2015,
        clausesCount: 0,
        requirementsCount: 0,
      },
      {
        id: 'std-21001',
        code: 'ISO_21001_2025',
        titleAr: 'نظم إدارة المؤسسات التعليمية',
        titleEn: 'EOMS',
        versionYear: 2025,
        clausesCount: 1,
        requirementsCount: 2,
      },
    ];

    vi.mocked(api.fetchStandardCatalog).mockImplementation(async (id: string) =>
      id === 'std-empty' ? emptyCatalog : seededCatalog
    );
    vi.mocked(api.ratifyStandardCatalog).mockResolvedValue({
      id: 'rat-1',
      catalogSha256Fingerprint: 'a'.repeat(64),
      matchesCurrentCatalog: true,
      ratificationStatus: 'Ratified',
      ratificationDecreeRef: 'DEC-QM-2026-01',
      ratifiedByUserId: 'qm-1',
      ratifiedByNameAr: 'د. مدير الجودة',
      ratifiedAtUtc: '2026-11-12T10:00:00Z',
    });

    const onRefreshStandards = vi.fn();
    render(
      <StandardsCatalogView
        standards={stds}
        isRtl={true}
        isQualityManager={true}
        onRefreshStandards={onRefreshStandards}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('REQ-4.1.1')).toBeInTheDocument();
    });

    fireEvent.change(screen.getByPlaceholderText(/DEC-QM-2026-01/i), {
      target: { value: 'DEC-QM-2026-01' },
    });
    fireEvent.click(screen.getByRole('button', { name: /اعتماد الكتالوج رسمياً/i }));

    await waitFor(() => {
      expect(api.ratifyStandardCatalog).toHaveBeenCalledWith('std-21001', {
        ratificationDecreeRef: 'DEC-QM-2026-01',
      });
    });

    // Switch to empty standard and confirm honest zero-requirements notice without fabricated clauses
    fireEvent.click(screen.getByRole('button', { name: /ISO_9001_2015/i }));
    await waitFor(() => {
      expect(
        screen.getByText('كتالوج بنود ومتطلبات هذا المعيار غير مُدرج في قاعدة البيانات بعد')
      ).toBeInTheDocument();
    });
  });

  it('2. AuditScopeModal validates NotApplicable justification, saves classifications, and ratifies snapshot', async () => {
    const scopeDto: AuditScopeDto = {
      auditId: 'audit-hc-1',
      isoStandardId: 'std-21001',
      standardCode: 'ISO_21001_2025',
      currentStatus: 'Assessment',
      isScopeLocked: false,
      isScopeRatified: false,
      isComplete: true,
      totalRequirementsCount: 2,
      classifiedCount: 2,
      applicableCount: 1,
      notApplicableCount: 1,
      unclassifiedCount: 0,
      missingRequirementCodes: [],
      catalogRatification: {
        id: 'rat-1',
        catalogSha256Fingerprint: 'a'.repeat(64),
        matchesCurrentCatalog: true,
        ratificationStatus: 'Ratified',
        ratificationDecreeRef: 'DEC-1',
        ratifiedByUserId: 'qm-1',
        ratifiedByNameAr: 'د. مدير الجودة',
        ratifiedAtUtc: '2026-11-10T10:00:00Z',
      },
      snapshot: null,
      exemption: null,
      classifications: [
        {
          isoRequirementId: 'req-1',
          clauseNumber: '4.1',
          clauseTitleAr: 'السياق',
          requirementCode: 'REQ-4.1.1',
          descriptionAr: 'تحديد القضايا الداخلية',
          descriptionEn: 'Issues',
          isMandatory: true,
          applicabilityStatus: 'Applicable',
          nonApplicabilityJustification: null,
          classifiedByNameAr: 'د. مدير الجودة',
          classifiedAtUtc: '2026-11-10T10:00:00Z',
        },
        {
          isoRequirementId: 'req-2',
          clauseNumber: '4.1',
          clauseTitleAr: 'السياق',
          requirementCode: 'REQ-4.1.2',
          descriptionAr: 'متطلبات إضافية',
          descriptionEn: 'Extra',
          isMandatory: false,
          applicabilityStatus: 'NotApplicable',
          nonApplicabilityJustification: 'خارج نطاق الخدمات السريرية المباشرة',
          classifiedByNameAr: 'د. مدير الجودة',
          classifiedAtUtc: '2026-11-10T10:00:00Z',
        },
      ],
    };

    vi.mocked(api.fetchAuditScope).mockResolvedValue(scopeDto);
    vi.mocked(api.upsertAuditScopeClassifications).mockResolvedValue(scopeDto);
    vi.mocked(api.ratifyAuditScope).mockResolvedValue({
      id: 'snap-1',
      auditId: 'audit-hc-1',
      catalogSha256Fingerprint: 'a'.repeat(64),
      scopeSnapshotSha256: 'c'.repeat(64),
      totalRequirementsCount: 2,
      applicableCount: 1,
      notApplicableCount: 1,
      ratifiedByUserId: 'qm-1',
      ratifiedByNameAr: 'د. مدير الجودة',
      ratifiedAtUtc: '2026-11-12T10:00:00Z',
      snapshotPayloadJson: '{}',
    });

    render(
      <AuditScopeModal
        isOpen={true}
        onClose={vi.fn()}
        audit={hcAudit}
        isRtl={true}
        isQualityManager={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('REQ-4.1.1')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /حفظ تصنيفات النطاق/i }));
    await waitFor(() => {
      expect(api.upsertAuditScopeClassifications).toHaveBeenCalledTimes(1);
    });

    fireEvent.click(screen.getByRole('button', { name: /اعتماد وتجميد لقطة النطاق/i }));
    await waitFor(() => {
      expect(api.ratifyAuditScope).toHaveBeenCalledWith('audit-hc-1', { ratificationNotes: undefined });
    });
  });

  it('3. AuditFindingsCapModal logs findings and loads/submits CAP events ledger', async () => {
    const finding1: AuditFindingItemDto = {
      id: 'find-1',
      auditId: 'audit-hc-1',
      isoRequirementId: 'req-1',
      requirementCode: 'REQ-4.1.1',
      clauseNumber: '4.1',
      findingType: 'MinorNonConformance',
      description: 'نقص في تحديث سجل التعقيم اليومي',
      status: 'Open',
      loggedByUserId: 'qm-1',
      loggedByNameAr: 'د. مدير الجودة',
      loggedAtUtc: '2026-11-12T08:00:00Z',
      responseDueDate: '2026-12-01',
      correctiveActionResponse: null,
    };

    const proj: CapProjectionDto = {
      findingId: 'find-1',
      auditId: 'audit-hc-1',
      currentActionState: 'NotAssigned',
      assignedToUserId: null,
      latestSequenceNumber: 0,
      lastEventId: null,
      updatedAtUtc: '2026-11-12T08:05:00Z',
    };

    const capEvents: CapEventItemDto[] = [
      {
        eventId: 'evt-1',
        findingId: 'find-1',
        auditId: 'audit-hc-1',
        sequenceNumber: 1,
        eventType: 'ActionAssigned',
        actorUserId: 'qm-1',
        actorNameAr: 'د. مدير الجودة',
        occurredAtUtc: '2026-11-12T09:00:00Z',
        idempotencyKey: 'k-1',
      },
    ];

    vi.mocked(api.fetchAuditFindings).mockResolvedValue([finding1]);
    vi.mocked(api.fetchStandardCatalog).mockResolvedValue(seededCatalog);
    vi.mocked(api.fetchAuditEvidenceVersions).mockResolvedValue([]);
    vi.mocked(api.fetchCapProjection).mockResolvedValue(proj);
    vi.mocked(api.fetchCapEvents).mockResolvedValue(capEvents);
    vi.mocked(api.submitCapEvent).mockResolvedValue({
      eventId: 'evt-2',
      findingId: 'find-1',
      auditId: 'audit-hc-1',
      sequenceNumber: 1,
      eventType: 'ActionAssigned',
      previousState: 'NotAssigned',
      currentState: 'Assigned',
      actorUserId: 'qm-1',
      assignedToUserId: 'aud-1',
      occurredAtUtc: '2026-11-12T09:05:00Z',
      isIdempotentReplay: false,
    });

    render(
      <AuditFindingsCapModal
        isOpen={true}
        onClose={vi.fn()}
        audit={hcAudit}
        isRtl={true}
        isQualityManager={true}
        candidateUsers={[
          {
            id: 'aud-1',
            username: 'lead.auditor',
            fullNameAr: 'أ. المدقق الرئيس',
            fullNameEn: 'Lead Auditor',
            email: 'lead@zu.edu.jo',
          },
        ]}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('نقص في تحديث سجل التعقيم اليومي')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /إدارة الإجراء التصحيحي \(CAP\)/i }));

    await waitFor(() => {
      expect(api.fetchCapProjection).toHaveBeenCalledWith('find-1', 'audit-hc-1');
      expect(api.fetchCapEvents).toHaveBeenCalledWith('find-1', 'audit-hc-1');
    });

    fireEvent.click(screen.getByRole('button', { name: /اعتماد الحدث/i }));
    await waitFor(() => {
      expect(api.submitCapEvent).toHaveBeenCalledWith(
        expect.objectContaining({
          findingId: 'find-1',
          auditId: 'audit-hc-1',
          eventType: 'ActionAssigned',
        })
      );
    });
  });

  it('4. EvidenceWorkspaceModal lists uploaded versions, gates PendingScan evaluation, and maps Passed version', async () => {
    const doc1: EvidenceDocumentDto = {
      id: 'doc-1',
      documentCode: 'EV-HC-01',
      title: 'بروتوكول التعقيم الطبي',
      category: 'HealthCenterProtocol',
      isActive: true,
      latestVersionNumber: 2,
      totalVersionsCount: 2,
      organizationalUnitId: 'unit-hc',
      organizationalUnitCode: 'HEALTH_CENTER',
      organizationalUnitNameAr: 'المركز الصحي',
      createdAtUtc: '2026-11-10T09:00:00Z',
    };
    const verPassed: EvidenceVersionDto = {
      id: 'ver-passed',
      evidenceDocumentId: 'doc-1',
      documentCode: 'EV-HC-01',
      documentTitle: 'بروتوكول التعقيم الطبي',
      versionNumber: 1,
      originalFileName: 'sterilization_v1.pdf',
      mimeType: 'application/pdf',
      fileSizeBytes: 102400,
      sha256Hash: 'deadbeef'.repeat(8),
      lifecycleStatus: 'Active',
      fileSecurityScanStatus: 'Passed',
      technicalValidationStatus: 'Passed',
      uploadedByUserId: 'qm-1',
      uploadedByNameAr: 'د. مدير الجودة',
      uploadedAtUtc: '2026-11-10T09:05:00Z',
    };
    const verPending: EvidenceVersionDto = {
      ...verPassed,
      id: 'ver-pending',
      versionNumber: 2,
      originalFileName: 'sterilization_v2.pdf',
      fileSecurityScanStatus: 'PendingScan',
    };

    vi.mocked(api.fetchAuditEvidenceSummary).mockResolvedValue({
      auditId: 'audit-hc-1',
      currentStatus: 'EvidenceCollection',
      organizationalUnitId: 'unit-hc',
      organizationalUnitNameAr: 'المركز الصحي',
      totalEvidenceCount: 1,
      totalFileSizeBytes: 204800,
      mappings: [
        {
          id: 'map-pending',
          auditId: 'audit-hc-1',
          isoRequirementId: 'req-2',
          requirementCode: 'REQ-4.1.2',
          requirementDescriptionAr: 'متطلبات المستفيدين',
          evidenceVersionId: 'ver-pending',
          evidenceDocumentId: 'doc-1',
          documentCode: 'EV-HC-01',
          documentTitle: 'بروتوكول التعقيم الطبي',
          versionNumber: 2,
          originalFileName: 'sterilization_v2.pdf',
          fileSizeBytes: 102400,
          sufficiencyStatus: 'NotEvaluated',
          mappingOperationalStatus: 'PendingSecurityScan',
          isActive: false,
          mappedAtUtc: '2026-11-10T09:06:00Z',
        },
      ],
    });
    vi.mocked(api.fetchEvidenceDocuments).mockResolvedValue([doc1]);
    vi.mocked(api.fetchAuditEvidenceVersions).mockResolvedValue([verPassed, verPending]);
    vi.mocked(api.fetchStandardCatalog).mockResolvedValue(seededCatalog);
    vi.mocked(api.mapEvidenceRequirement).mockResolvedValue({
      id: 'map-passed',
      auditId: 'audit-hc-1',
      isoRequirementId: 'req-1',
      requirementCode: 'REQ-4.1.1',
      requirementDescriptionAr: 'تحديد القضايا',
      evidenceVersionId: 'ver-passed',
      evidenceDocumentId: 'doc-1',
      documentCode: 'EV-HC-01',
      documentTitle: 'بروتوكول التعقيم الطبي',
      versionNumber: 1,
      originalFileName: 'sterilization_v1.pdf',
      fileSizeBytes: 102400,
      sufficiencyStatus: 'NotEvaluated',
      mappingOperationalStatus: 'Active',
      isActive: true,
      mappedAtUtc: '2026-11-10T09:10:00Z',
    });

    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={{ ...hcAudit, currentStatus: 'EvidenceCollection' }}
        currentUser={qmUser}
        getStatusBadge={(s: string) => ({ label: s, bg: 'bg-amber-100' })}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('sterilization_v1.pdf')).toBeInTheDocument();
      expect(screen.getByText('sterilization_v2.pdf')).toBeInTheDocument();
    });

    // Map ver-passed to req-1
    const mapButtons = screen.getAllByRole('button', { name: /ربط بمتطلب/i });
    fireEvent.click(mapButtons[0]);
    fireEvent.click(screen.getByRole('button', { name: /تأكيد الربط/i }));

    await waitFor(() => {
      expect(api.mapEvidenceRequirement).toHaveBeenCalledWith({
        auditId: 'audit-hc-1',
        isoRequirementId: 'req-1',
        evidenceVersionId: 'ver-passed',
      });
    });

    // Switch to mappings tab and confirm PendingScan mapping blocks Evaluate button
    fireEvent.click(screen.getByRole('button', { name: /مصفوفة المتطلبات/i }));
    await waitFor(() => {
      const evalBtn = screen.getByTitle('التقييم معطل حتى اجتياز الفحص الأمني (Passed)');
      expect(evalBtn).toBeDisabled();
    });
  });

  it('5. PolicyManagerView supports non-destructive archive, immutable versions drawer, and links', async () => {
    const policySummary: PolicyDto = {
      id: 'pol-1',
      policyCode: 'ZU-HC-POL-01',
      titleAr: 'سياسة مكافحة العدوى',
      titleEn: 'Infection Control Policy',
      category: 'HealthCenterProtocol',
      unitCode: 'HEALTH_CENTER',
      isoClauseReference: '8.5.1',
      version: '1.0',
      versionNumber: 1,
      currentVersionId: 'pv-1',
      status: 'Active',
      ownerNameAr: 'د. مدير الجودة',
      summaryAr: 'ملخص السياسة',
      versionsCount: 1,
      linkedRequirementsCount: 0,
      linkedAuditsCount: 0,
      createdAtUtc: '2026-11-01T10:00:00Z',
      updatedAtUtc: '2026-11-01T10:00:00Z',
    };
    const policyDetail: PolicyDetailDto = {
      ...policySummary,
      versions: [
        {
          id: 'pv-1',
          qualityPolicyId: 'pol-1',
          versionNumber: 1,
          versionLabel: '1.0',
          titleAr: 'سياسة مكافحة العدوى',
          titleEn: 'Infection Control Policy',
          summaryAr: 'ملخص السياسة',
          summaryEn: 'Policy Summary',
          lifecycleStatus: 'Active',
          createdByUserId: 'qm-1',
          createdByNameAr: 'د. مدير الجودة',
          createdAtUtc: '2026-11-01T10:00:00Z',
        },
      ],
      linkedRequirements: [],
      linkedAudits: [],
    };

    vi.mocked(api.fetchPolicies).mockResolvedValue([policySummary]);
    vi.mocked(api.fetchPolicyById).mockResolvedValue(policyDetail);
    vi.mocked(api.fetchStandardCatalog).mockResolvedValue(seededCatalog);
    vi.mocked(api.archivePolicy).mockResolvedValue({ ...policySummary, status: 'Archived' });

    render(
      <PolicyManagerView
        isQualityManager={true}
        isRtl={true}
        audits={[hcAudit]}
        standards={[
          {
            id: 'std-21001',
            code: 'ISO_21001_2025',
            titleAr: 'معيار',
            titleEn: 'Std',
            versionYear: 2025,
            clausesCount: 1,
            requirementsCount: 2,
          },
        ]}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('ZU-HC-POL-01')).toBeInTheDocument();
    });

    // Open details/versions modal
    fireEvent.click(screen.getByTitle('الإصدارات والمرفقات والروابط'));
    await waitFor(() => {
      expect(screen.getByText(/سجل الإصدارات والمرفقات/i)).toBeInTheDocument();
    });
    fireEvent.click(screen.getAllByRole('button').find(b => b.querySelector('svg.lucide-x'))!);

    // Trigger non-destructive Archive confirmation
    fireEvent.click(screen.getByTitle('أرشفة السياسة'));
    expect(screen.getByText('أرشفة السياسة (سجل غير إتلافي)')).toBeInTheDocument();
    const reasonBox = document.querySelector('form textarea')!;
    fireEvent.change(reasonBox, { target: { value: 'استبدال بإصدار محدث للدورة القادمة' } });
    fireEvent.click(screen.getByRole('button', { name: /تأكيد الأرشفة/i }));

    await waitFor(() => {
      expect(api.archivePolicy).toHaveBeenCalledWith('pol-1', {
        reason: 'استبدال بإصدار محدث للدورة القادمة',
      });
    });
  });

  it('6. AuditReportModal renders 10 sections, incomplete data warning, overrides preview, finalize, and PDF/DOCX export', async () => {
    const mockReport: OfficialAuditReportDto = {
      reportNumber: 'RPT-2026-HC-001',
      reportStatus: 'DraftPreview',
      generatedAtUtc: '2026-11-12T11:00:00Z',
      generatedByNameAr: 'د. مدير الجودة',
      audit: {
        ...hcAudit,
        scopeDescription: 'النطاق',
        transitions: [],
      } as AuditDetail,
      totalCatalogRequirements: 2,
      classifiedRequirementsCount: 1,
      applicableRequirementsCount: 1,
      notApplicableRequirementsCount: 0,
      totalEvidenceDocuments: 1,
      activePassedEvidenceVersions: 0,
      pendingScanEvidenceVersions: 1,
      failedOrQuarantinedVersions: 0,
      sufficientMappingsCount: 0,
      applicablePolicies: [],
      officialFindings: [],
      reviewedAiDrafts: [],
      evidenceCoveragePercentage: 0,
      overallStatementAr: 'بيان إجمالي',
      section1GeneralInfo: {
        auditedEntityAr: 'المركز الصحي',
        auditedEntityEn: 'Health Center',
        auditedEntityCode: 'HEALTH_CENTER',
        auditTypeCode: 'Periodic',
        auditTypeAr: 'دوري',
        auditTypeEn: 'Periodic',
        auditStartDate: '2026-11-01',
        auditEndDate: '2026-11-15',
        auditorNameAr: 'أ. المدقق الرئيس',
        auditorNameEn: 'Lead Auditor',
        referenceStandardAr: 'ISO 21001:2025',
        referenceStandardEn: 'ISO 21001:2025',
        manualReferenceNoteAr: 'مرجع',
        manualReferenceNoteEn: 'Ref',
        reportNumber: 'RPT-2026-HC-001',
        auditCycleCode: 'CYCLE_2026',
        currentAuditStatus: 'Assessment',
      },
      section2AuditScope: {
        scopeNarrativeAr: 'سرد النطاق بالعربية',
        scopeNarrativeEn: 'Scope narrative EN',
        isScopeRatified: false,
        totalRequirementsCount: 2,
        classifiedRequirementsCount: 1,
        applicableRequirementsCount: 1,
        notApplicableRequirementsCount: 0,
        unclassifiedRequirementsCount: 1,
        requirements: [],
        linkedPolicies: [],
      },
      section3Methodology: {
        standardMethodologyAr: 'منهجية ISO 21001',
        standardMethodologyEn: 'Methodology',
        executionTraceSummaryAr: 'تتبع',
        executionTraceSummaryEn: 'Trace',
        evidenceDocumentsCount: 1,
        activePassedVersionsCount: 0,
        pendingScanVersionsCount: 1,
        failedOrQuarantinedVersionsCount: 0,
        workflowHistory: [],
      },
      section4Strengths: [],
      section5NonConformities: [],
      section6OpportunitiesForImprovement: [],
      section7Recommendations: [],
      section8OverallAssessment: {
        complianceLevelAr: 'ممتثل جزئياً',
        complianceLevelEn: 'PartiallyCompliant',
        compliancePercentageDisplayAr: 'غير محسوب بعد',
        compliancePercentageDisplayEn: 'Not computed yet',
        riskLevelAr: 'متوسط',
        riskLevelEn: 'Medium',
        thresholdPolicyNoteAr: 'سياسة التقييم',
        thresholdPolicyNoteEn: 'Threshold policy',
        hasIncompleteData: true,
        dataCompletenessNoteAr: 'توجد أدلة بانتظار الفحص الأمني ومتطلبات غير مصنفة.',
        dataCompletenessNoteEn: 'Pending evidence scans and unclassified requirements remain.',
      },
      section9Conclusion: {
        conclusionAr: 'خلاصة التقرير بالعربية',
        conclusionEn: 'Conclusion EN',
        missingDataNoticeAr: 'بيانات غير مكتملة',
        missingDataNoticeEn: 'Incomplete data',
      },
      section10Approvals: {
        signatures: [],
        advisoryBoundaryNoticeAr: 'دور الذكاء الاصطناعي استشاري فقط.',
        advisoryBoundaryNoticeEn: 'AI role is strictly advisory.',
      },
    };

    vi.mocked(api.fetchOfficialAuditReport).mockResolvedValue(mockReport);
    vi.mocked(api.previewOfficialAuditReportWithOverrides).mockResolvedValue(mockReport);
    vi.mocked(api.finalizeOfficialAuditReport).mockResolvedValue({ ...mockReport, reportStatus: 'Finalized' });
    vi.mocked(api.exportOfficialAuditReport).mockResolvedValue(undefined);

    render(
      <AuditReportModal
        isOpen={true}
        onClose={vi.fn()}
        audit={hcAudit}
        isRtl={true}
        isQualityManager={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('RPT-2026-HC-001', { exact: false })).toBeInTheDocument();
      expect(screen.getByText(/توجد أدلة بانتظار الفحص الأمني/i)).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: 'PDF' }));
    await waitFor(() => {
      expect(api.exportOfficialAuditReport).toHaveBeenCalledWith('audit-hc-1', 'pdf', 'bilingual');
    });

    fireEvent.click(screen.getByRole('button', { name: 'DOCX' }));
    await waitFor(() => {
      expect(api.exportOfficialAuditReport).toHaveBeenCalledWith('audit-hc-1', 'docx', 'bilingual');
    });

    fireEvent.click(screen.getByRole('button', { name: /معاينة بالتعديلات/i }));
    await waitFor(() => {
      expect(api.previewOfficialAuditReportWithOverrides).toHaveBeenCalledTimes(1);
    });

    fireEvent.click(screen.getByRole('button', { name: /اعتماد وتثبيت التقرير الرسمي/i }));
    await waitFor(() => {
      expect(api.finalizeOfficialAuditReport).toHaveBeenCalledTimes(1);
    });
  });

  it('7. App renders Dashboard CorrectiveActions card and Hierarchical Organizational Units Tree with HEALTH_CENTER V1 Pilot badge', async () => {
    const metrics: DashboardMetrics = {
      activeAudits: 1,
      completedAudits: 0,
      verifiedEvidence: 2,
      openCars: 1,
      urgentActions: 0,
      institutionalComplianceRate: 80,
      auditsByStatus: {
        draft: 0,
        ready: 0,
        evidenceCollection: 0,
        assessment: 1,
        qualityReview: 0,
        correctiveActions: 2,
        capPlanRequired: 0,
        readyForClosure: 0,
        closed: 0,
      },
      recentAudits: [],
      urgentActionItems: [],
    };
    const units: OrganizationalUnit[] = [
      {
        id: 'u-root',
        code: 'PRESIDENCY',
        nameAr: 'رئاسة الجامعة',
        nameEn: 'University Presidency',
        unitType: 'TopManagement',
        parentUnitId: null,
        activeQualityOfficerNameAr: null,
      },
      {
        id: 'u-hc',
        code: 'HEALTH_CENTER',
        nameAr: 'المركز الصحي',
        nameEn: 'Health Center',
        unitType: 'Administrative',
        parentUnitId: 'u-root',
        activeQualityOfficerNameAr: 'د. مسؤول الصحة',
      },
    ];

    vi.mocked(api.fetchHealth).mockResolvedValue({
      status: 'Healthy',
      database: 'Connected',
      serverTimeUtc: '2026-11-12T12:00:00Z',
      system: 'ZU-ISO-System',
    });
    vi.mocked(api.fetchDashboardMetrics).mockResolvedValue(metrics);
    vi.mocked(api.fetchOrganizationalUnits).mockResolvedValue(units);
    vi.mocked(api.fetchQualityOfficers).mockResolvedValue([]);
    vi.mocked(api.fetchCandidateUsers).mockResolvedValue([]);
    vi.mocked(api.fetchStandards).mockResolvedValue([]);
    vi.mocked(api.fetchAudits).mockResolvedValue([hcAudit]);
    vi.mocked(api.fetchAuditCycles).mockResolvedValue([]);

    render(<App />);

    await waitFor(() => {
      expect(screen.getByText('إجراءات تصحيحية')).toBeInTheDocument();
      expect(screen.getByText('80%')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('nav-directory-tab'));
    fireEvent.click(screen.getByTestId('nav-units-hierarchy-tab'));
    await waitFor(() => {
      expect(screen.getByText('رئاسة الجامعة')).toBeInTheDocument();
      expect(screen.getByText('★ الوحدة التجريبية المفعّلة V1')).toBeInTheDocument();
    });
  });
});
