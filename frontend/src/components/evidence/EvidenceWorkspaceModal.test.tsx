import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { EvidenceWorkspaceModal } from './EvidenceWorkspaceModal';
import { QualityManagerAuditList } from '../audits/QualityManagerAuditList';
import type {
  AuditItem,
  UserProfile,
  AuditEvidenceSummaryDto,
  EvidenceDocumentDto,
  EvidenceRequirementMappingDto,
  EvidenceVersionDto,
} from '../../types/api';
import * as api from '../../services/api';

vi.mock('../../services/api', () => ({
  fetchAuditEvidenceSummary: vi.fn(),
  fetchEvidenceDocuments: vi.fn(),
  fetchAuditEvidenceVersions: vi.fn().mockResolvedValue([]),
  fetchStandardCatalog: vi.fn().mockResolvedValue(null),
  downloadEvidenceVersion: vi.fn(),
  createEvidenceDocument: vi.fn(),
  uploadEvidenceVersion: vi.fn(),
  evaluateEvidenceSufficiency: vi.fn(),
  mapEvidenceRequirement: vi.fn(),
  supersedeEvidenceVersion: vi.fn(),
  revokeEvidenceVersion: vi.fn(),
}));

describe('Stage 6.3.1.2 — Evidence Workspace & Role Authorization', () => {
  const qmUser: UserProfile = {
    id: 'user-qm-1',
    username: 'qm.dev',
    fullNameAr: 'د. أحمد الزعبي [مدير الجودة]',
    fullNameEn: 'Dr. Ahmad Al-Zoubi',
    email: 'qm@zu.edu.jo',
    roles: ['ROLE_QUALITY_MANAGER'],
    assignedUnitId: null,
  };

  const leadAuditorUser: UserProfile = {
    id: 'user-auditor-1',
    username: 'auditor.lead',
    fullNameAr: 'أ. سارة القضاة [المدقق الرئيس]',
    fullNameEn: 'Sara Al-Qudah',
    email: 'auditor@zu.edu.jo',
    roles: ['ROLE_LEAD_AUDITOR'],
    assignedUnitId: null,
  };

  const otherAuditorUser: UserProfile = {
    id: 'user-auditor-2',
    username: 'auditor.other',
    fullNameAr: 'د. محمد الحنيطي [مدقق آخر]',
    fullNameEn: 'Dr. Mohammad Hneiti',
    email: 'other.auditor@zu.edu.jo',
    roles: ['ROLE_LEAD_AUDITOR'],
    assignedUnitId: null,
  };

  const qualityOfficerUser: UserProfile = {
    id: 'user-qo-1',
    username: 'qo.it',
    fullNameAr: 'م. عمر العبادي [مسؤول جودة IT]',
    fullNameEn: 'Eng. Omar Al-Abbadi',
    email: 'qo.it@zu.edu.jo',
    roles: ['ROLE_QUALITY_OFFICER'],
    assignedUnitId: 'unit-it-1',
    assignedUnitNameAr: 'كلية تكنولوجيا المعلومات',
  };

  const mockAuditInEvidenceCollection: AuditItem = {
    id: 'audit-guid-evidence-col',
    auditCycleId: 'cycle-1',
    auditCycleCode: 'CYCLE_2026_A',
    organizationalUnitId: 'unit-it-1',
    organizationalUnitCode: 'FAC_IT',
    organizationalUnitNameAr: 'كلية تكنولوجيا المعلومات',
    organizationalUnitNameEn: 'Faculty of Information Technology',
    unitType: 'Faculty',
    isoStandardId: 'std-9001',
    standardCode: 'ISO_9001_2015',
    standardTitleAr: 'أنظمة إدارة الجودة',
    currentStatus: 'EvidenceCollection',
    startDate: '2026-11-01',
    endDate: '2026-11-10',
    leadAuditorUserId: 'user-auditor-1',
    leadAuditorNameAr: 'أ. سارة القضاة',
    leadAuditorEmail: 'auditor@zu.edu.jo',
    createdAtUtc: '2026-10-30T10:00:00Z',
  };

  const mockAuditInReady: AuditItem = {
    ...mockAuditInEvidenceCollection,
    id: 'audit-guid-ready',
    currentStatus: 'Ready',
  };

  const mockDocuments: EvidenceDocumentDto[] = [
    {
      id: 'doc-1',
      organizationalUnitId: 'unit-it-1',
      organizationalUnitCode: 'FAC_IT',
      organizationalUnitNameAr: 'كلية تكنولوجيا المعلومات',
      documentCode: 'DOC-IT-SEC-01',
      title: 'دليل سياسات أمن المعلومات',
      category: 'سياسات وإجراءات',
      isActive: true,
      createdAtUtc: '2026-10-31T08:00:00Z',
      latestVersionNumber: 1,
      totalVersionsCount: 1,
    },
  ];

  const mockMapping: EvidenceRequirementMappingDto = {
    id: 'mapping-1',
    auditId: 'audit-guid-evidence-col',
    isoRequirementId: 'req-1',
    requirementCode: 'REQ-9001-4.1-A',
    requirementDescriptionAr: 'تحديد القضايا الداخلية والخارجية ذات الصلة بغرض المنظمة',
    evidenceVersionId: 'ver-1',
    evidenceDocumentId: 'doc-1',
    documentCode: 'DOC-IT-SEC-01',
    documentTitle: 'دليل سياسات أمن المعلومات',
    versionNumber: 1,
    originalFileName: 'IT_Security_Policy_v1.pdf',
    fileSizeBytes: 2048576, // ~2 MB
    mimeType: 'application/pdf',
    sha256Hash: 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855',
    sufficiencyStatus: 'NotEvaluated',
    reviewedByUserId: null,
    reviewedByNameAr: null,
    reviewedAtUtc: null,
    auditorComments: null,
    createdAtUtc: '2026-10-31T09:00:00Z',
  };

  const mockSummary: AuditEvidenceSummaryDto = {
    auditId: 'audit-guid-evidence-col',
    currentStatus: 'EvidenceCollection',
    organizationalUnitId: 'unit-it-1',
    organizationalUnitNameAr: 'كلية تكنولوجيا المعلومات',
    totalEvidenceCount: 1,
    totalFileSizeBytes: 2048576,
    mappings: [mockMapping],
  };

  const getStatusBadgeMock = (status: string) => {
    switch (status) {
      case 'Draft':
        return { label: 'مسودة', bg: 'bg-slate-100' };
      case 'Ready':
        return { label: 'جاهز للبدء', bg: 'bg-blue-100' };
      case 'EvidenceCollection':
        return { label: 'جمع الأدلة', bg: 'bg-amber-100' };
      default:
        return { label: status, bg: 'bg-slate-100' };
    }
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.fetchAuditEvidenceSummary).mockResolvedValue(mockSummary);
    vi.mocked(api.fetchEvidenceDocuments).mockResolvedValue(mockDocuments);
    vi.mocked(api.downloadEvidenceVersion).mockResolvedValue(undefined);
  });

  // 1. Inactive rendering
  it('1. Does not render when isOpen is false or audit is null', () => {
    const { container: c1 } = render(
      <EvidenceWorkspaceModal
        isOpen={false}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );
    expect(c1.firstChild).toBeNull();

    const { container: c2 } = render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={null}
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );
    expect(c2.firstChild).toBeNull();
  });

  // 2. Mandatory Security Limitation Notice
  it('2. Renders the mandatory security banner explaining absence of integrated malware scanner', async () => {
    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('إشعار أمني وضوابط الفحص الفني للأدلة التدقيقية')).toBeInTheDocument();
    });
    expect(
      screen.getByText(/لا يتضمن فاحص فيروسات مدمج \(Integrated Malware Scanner\)/i)
    ).toBeInTheDocument();
  });

  // 3. Entry point from Audit List for all roles
  it('3. Renders the Evidence Workspace entry action button in QualityManagerAuditList for all roles', () => {
    const onOpenEvidenceWorkspace = vi.fn();
    render(
      <QualityManagerAuditList
        audits={[mockAuditInEvidenceCollection]}
        loading={false}
        units={[]}
        standards={[]}
        filterUnitId=""
        filterStandardId=""
        filterStatus=""
        hasActiveFilters={false}
        onUnitFilterChange={vi.fn()}
        onStandardFilterChange={vi.fn()}
        onStatusFilterChange={vi.fn()}
        onResetFilters={vi.fn()}
        onOpenScheduleModal={vi.fn()}
        onOpenAuditDetails={vi.fn()}
        onOpenEvidenceWorkspace={onOpenEvidenceWorkspace}
        isQualityManager={false} // Even if not Quality Manager (e.g. Lead Auditor or Quality Officer)
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    const evidenceBtn = screen.getByRole('button', { name: /الأدلة/i });
    expect(evidenceBtn).toBeInTheDocument();
    fireEvent.click(evidenceBtn);
    expect(onOpenEvidenceWorkspace).toHaveBeenCalledWith(mockAuditInEvidenceCollection);
  });

  // 4. Quality Manager full operational authority in V1
  it('4. Quality Manager has full operational authority in V1 (define, upload, evaluate)', async () => {
    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('دليل سياسات أمن المعلومات')).toBeInTheDocument();
    });

    // Verify Quality Manager can define document and upload version
    expect(screen.getByRole('button', { name: /تعريف وثيقة/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /رفع نسخة دليل/i })).toBeInTheDocument();

    // Switch to Requirements Sufficiency Matrix tab
    const mappingsTab = screen.getByRole('button', { name: /مصفوفة المتطلبات وتقييم الكفاية/i });
    fireEvent.click(mappingsTab);

    // Verify mapping is rendered
    expect(screen.getByText('REQ-9001-4.1-A')).toBeInTheDocument();

    // Verify Evaluation action button IS accessible to Quality Manager in V1
    expect(screen.getByTitle('تقييم كفاية الدليل')).toBeInTheDocument();
  });

  // 5. Lead Auditor and Quality Officer are restricted to view-only mode in V1
  it('5. Lead Auditor and Quality Officer are restricted to view-only mode in V1', async () => {
    const { unmount } = render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={leadAuditorUser} // Lead Auditor
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('دليل سياسات أمن المعلومات')).toBeInTheDocument();
    });

    // Lead Auditor cannot define document or upload version
    expect(screen.queryByRole('button', { name: /تعريف وثيقة/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /رفع نسخة دليل/i })).not.toBeInTheDocument();

    // Switch to Mappings tab
    const mappingsTab = screen.getByRole('button', { name: /مصفوفة المتطلبات/i });
    fireEvent.click(mappingsTab);

    await waitFor(() => {
      expect(screen.getByText('REQ-9001-4.1-A')).toBeInTheDocument();
    });

    // Lead Auditor cannot evaluate sufficiency (view-only badge shown)
    expect(screen.queryByTitle('تقييم كفاية الدليل')).not.toBeInTheDocument();
    expect(screen.getByText('مشاهدة فقط')).toBeInTheDocument();

    unmount();

    // Now verify Quality Officer is also view-only
    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qualityOfficerUser} // Quality Officer
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('دليل سياسات أمن المعلومات')).toBeInTheDocument();
    });

    // Quality Officer cannot define document or upload version
    expect(screen.queryByRole('button', { name: /تعريف وثيقة/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /رفع نسخة دليل/i })).not.toBeInTheDocument();
  });

  // 6. Quality Manager can open evaluation modal and submit technical sufficiency judgment
  it('6. Quality Manager can open evaluation modal and submit technical sufficiency judgment in V1', async () => {
    vi.mocked(api.evaluateEvidenceSufficiency).mockResolvedValue({
      ...mockMapping,
      sufficiencyStatus: 'Sufficient',
      reviewedByNameAr: 'د. أحمد الزعبي',
      auditorComments: 'تم التحقق من السياسة ومطابقتها للمعيار بواسطة مدير الجودة',
    });

    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qmUser} // Quality Manager
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    // Switch to Mappings tab
    const mappingsTab = screen.getByRole('button', { name: /مصفوفة المتطلبات/i });
    fireEvent.click(mappingsTab);

    await waitFor(() => {
      expect(screen.getByText('REQ-9001-4.1-A')).toBeInTheDocument();
    });

    // Evaluate button MUST be visible and active for Quality Manager in V1
    const evalBtn = screen.getByTitle('تقييم كفاية الدليل');
    expect(evalBtn).toBeInTheDocument();
    fireEvent.click(evalBtn);

    // Evaluate Sufficiency Modal opens
    expect(screen.getByText('التقييم الفني لكفاية الدليل التدقيقي')).toBeInTheDocument();
    expect(screen.getByText('صلاحية حصرية لمدير الجودة في الإصدار الأول')).toBeInTheDocument();

    // Enter evaluation comments
    const commentsInput = screen.getByPlaceholderText(/أدخل تبرير الحكم الفني/i);
    fireEvent.change(commentsInput, { target: { value: 'تم التحقق من السياسة ومطابقتها للمعيار بواسطة مدير الجودة' } });

    // Submit evaluation
    const submitBtn = screen.getByRole('button', { name: /اعتماد التقييم الفني/i });
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(api.evaluateEvidenceSufficiency).toHaveBeenCalledWith('mapping-1', {
        sufficiencyStatus: 'Sufficient',
        auditorComments: 'تم التحقق من السياسة ومطابقتها للمعيار بواسطة مدير الجودة',
      });
    });
  });

  // 7. Quality Manager upload disabled when audit is NOT in EvidenceCollection
  it('7. Quality Manager upload button is disabled with explanatory alert when audit is in Ready state', async () => {
    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInReady} // In Ready status (T-02 not activated)
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText(/رفع الأدلة التدقيقية وتحديثها متاح/i)).toBeInTheDocument();
    });

    // Upload button is disabled
    const uploadBtn = screen.getByRole('button', { name: /رفع نسخة دليل/i });
    expect(uploadBtn).toBeDisabled();
  });

  // 8. Quality Manager upload active when audit IS in EvidenceCollection
  it('8. Quality Manager upload button is enabled and submits upload when audit is in EvidenceCollection', async () => {
    const mockUploadedVersion: EvidenceVersionDto = {
      id: 'ver-2',
      evidenceDocumentId: 'doc-1',
      documentCode: 'DOC-IT-SEC-01',
      documentTitle: 'دليل سياسات أمن المعلومات',
      versionNumber: 2,
      sha256Hash: 'a1b2c3d4e5f60000000000000000000000000000000000000000000000000000',
      fileSizeBytes: 1024000,
      mimeType: 'application/pdf',
      originalFileName: 'Security_Policy_v2.pdf',
      uploadedByUserId: 'user-qm-1',
      uploadedByNameAr: 'د. أحمد الزعبي',
      uploadedAtUtc: '2026-10-31T12:00:00Z',
      revisionReason: 'تحديث سياسة كلمات المرور وتأكيد الحماية السنوية',
      technicalValidationStatus: 'Passed',
    };
    vi.mocked(api.uploadEvidenceVersion).mockResolvedValue(mockUploadedVersion);

    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('دليل سياسات أمن المعلومات')).toBeInTheDocument();
    });

    const uploadBtn = screen.getByRole('button', { name: /رفع نسخة دليل/i });
    expect(uploadBtn).not.toBeDisabled();
    fireEvent.click(uploadBtn);

    // Upload modal opens
    expect(screen.getByText('رفع نسخة دليل تدقيقي جديدة')).toBeInTheDocument();

    // File selection simulation
    const file = new File(['mock content'], 'Security_Policy_v2.pdf', { type: 'application/pdf' });
    const fileInput = document.getElementById('evidence-file-input') as HTMLInputElement;
    fireEvent.change(fileInput, { target: { files: [file] } });

    // Enter revision reason (>= 3 chars)
    const reasonInput = screen.getByPlaceholderText(/أدخل مبرر رفع هذه النسخة/i);
    fireEvent.change(reasonInput, { target: { value: 'تحديث سياسة كلمات المرور وتأكيد الحماية السنوية' } });

    // Submit upload
    const submitBtn = screen.getByRole('button', { name: /رفع النسخة واعتمادها/i });
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(api.uploadEvidenceVersion).toHaveBeenCalled();
    });
  });

  // 9. Blob download trigger
  it('9. Triggers streaming file download when clicking download button', async () => {
    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText('دليل سياسات أمن المعلومات')).toBeInTheDocument();
    });

    const mappingsTab = screen.getByRole('button', { name: /مصفوفة المتطلبات/i });
    fireEvent.click(mappingsTab);

    await waitFor(() => {
      expect(screen.getByText('IT_Security_Policy_v1.pdf')).toBeInTheDocument();
    });

    const downloadBtn = screen.getByTitle('تنزيل ملف الدليل');
    fireEvent.click(downloadBtn);

    await waitFor(() => {
      expect(api.downloadEvidenceVersion).toHaveBeenCalledWith('ver-1', 'IT_Security_Policy_v1.pdf');
    });
  });

  // 10. Error banner on API failure
  it('10. Renders an error message when API request fails', async () => {
    vi.mocked(api.fetchAuditEvidenceSummary).mockRejectedValue(new Error('صلاحية الوصول غير كافية (HTTP 403)'));

    render(
      <EvidenceWorkspaceModal
        isOpen={true}
        onClose={vi.fn()}
        audit={mockAuditInEvidenceCollection}
        currentUser={qmUser}
        getStatusBadge={getStatusBadgeMock}
        isRtl={true}
      />
    );

    await waitFor(() => {
      expect(screen.getByText(/صلاحية الوصول غير كافية/i)).toBeInTheDocument();
    });
  });
});
