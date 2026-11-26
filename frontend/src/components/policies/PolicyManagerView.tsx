import React, { useEffect, useState } from 'react';
import {
  FileText,
  Plus,
  Pencil,
  Archive,
  Search,
  RefreshCw,
  X,
  CheckCircle2,
  AlertCircle,
  Eye,
  Upload,
  Download,
  Link2,
  GitBranch,
  ShieldAlert
} from 'lucide-react';
import type {
  AuditItem,
  IsoRequirementCatalogDto,
  IsoStandard,
  OrganizationalUnit,
  PolicyDetailDto,
  PolicyDto,
  SavePolicyRequest
} from '../../types/api';
import { isOperationalEntityUnit } from '../../entities/entityExperiences';
import {
  fetchPolicies,
  fetchPolicyById,
  createPolicy,
  updatePolicy,
  createPolicyVersion,
  uploadPolicyDocument,
  downloadPolicyVersionDocument,
  linkPolicyRequirements,
  linkPolicyAudit,
  archivePolicy,
  fetchStandardCatalog
} from '../../services/api';

interface PolicyManagerViewProps {
  isQualityManager: boolean;
  isRtl: boolean;
  audits?: AuditItem[];
  standards?: IsoStandard[];
  units?: OrganizationalUnit[];
  assignedUnitCode?: string | null;
}

const EMPTY_FORM: SavePolicyRequest = {
  policyCode: '',
  titleAr: '',
  titleEn: '',
  category: 'QualityPolicy',
  unitCode: '',
  isoClauseReference: '',
  version: '1.0',
  status: 'Active',
  effectiveDate: '',
  reviewDueDate: '',
  ownerNameAr: '',
  ownerNameEn: '',
  summaryAr: '',
  summaryEn: '',
  documentReference: '',
  changeNotes: ''
};

export const PolicyManagerView: React.FC<PolicyManagerViewProps> = ({
  isQualityManager,
  isRtl,
  audits = [],
  standards = [],
  units = [],
  assignedUnitCode = null
}) => {
  const [policies, setPolicies] = useState<PolicyDto[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState<string>('');
  const [unitFilter, setUnitFilter] = useState<string>(assignedUnitCode || '');
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [categoryFilter, setCategoryFilter] = useState<string>('');

  const operationalUnits = units.filter(u => isOperationalEntityUnit(u.code, u.unitType));

  // Create/Edit modal
  const [modalOpen, setModalOpen] = useState<boolean>(false);
  const [editingPolicy, setEditingPolicy] = useState<PolicyDto | null>(null);
  const [form, setForm] = useState<SavePolicyRequest>(EMPTY_FORM);
  const [saving, setSaving] = useState<boolean>(false);
  const [formError, setFormError] = useState<string | null>(null);

  // Archive modal
  const [archiveTarget, setArchiveTarget] = useState<PolicyDto | null>(null);
  const [archiveReason, setArchiveReason] = useState<string>('');
  const [archiving, setArchiving] = useState<boolean>(false);

  // Detail / Versions / Attachments / Links modal
  const [detailPolicy, setDetailPolicy] = useState<PolicyDetailDto | null>(null);
  const [detailLoading, setDetailLoading] = useState<boolean>(false);
  const [detailTab, setDetailTab] = useState<'versions' | 'links'>('versions');

  // New version form inside detail modal
  const [newVerLabel, setNewVerLabel] = useState('');
  const [newVerTitleAr, setNewVerTitleAr] = useState('');
  const [newVerTitleEn, setNewVerTitleEn] = useState('');
  const [newVerSummaryAr, setNewVerSummaryAr] = useState('');
  const [newVerSummaryEn, setNewVerSummaryEn] = useState('');
  const [newVerStatus, setNewVerStatus] = useState('Active');
  const [newVerNotes, setNewVerNotes] = useState('');
  const [creatingVer, setCreatingVer] = useState(false);

  // Attachment upload inside detail modal
  const [attachFile, setAttachFile] = useState<File | null>(null);
  const [attachTargetVerId, setAttachTargetVerId] = useState<string>('');
  const [attachNotes, setAttachNotes] = useState<string>('');
  const [uploadingFile, setUploadingFile] = useState(false);

  // Link requirements & audits
  const [selectedStdForLink, setSelectedStdForLink] = useState<string>('');
  const [catalogReqs, setCatalogReqs] = useState<IsoRequirementCatalogDto[]>([]);
  const [selectedReqIds, setSelectedReqIds] = useState<string[]>([]);
  const [reqLinkNotes, setReqLinkNotes] = useState('');
  const [linkingReqs, setLinkingReqs] = useState(false);

  const [selectedAuditForLink, setSelectedAuditForLink] = useState('');
  const [auditLinkNotes, setAuditLinkNotes] = useState('');
  const [linkingAudit, setLinkingAudit] = useState(false);

  const loadPolicies = async () => {
    setLoading(true);
    setError(null);
    try {
      const items = await fetchPolicies({
        unitCode: unitFilter || undefined,
        status: statusFilter || undefined,
        category: categoryFilter || undefined,
        search: searchTerm || undefined
      });
      setPolicies(items);
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحميل سجل السياسات.' : 'Failed to load policies.'));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void loadPolicies();
  }, [unitFilter, statusFilter, categoryFilter]);

  useEffect(() => {
    if (standards.length > 0 && !selectedStdForLink) {
      const preferred = standards.find(s => s.requirementsCount > 0) || standards[0];
      setSelectedStdForLink(preferred.id);
    }
  }, [standards, selectedStdForLink]);

  useEffect(() => {
    if (!selectedStdForLink) return;
    fetchStandardCatalog(selectedStdForLink)
      .then(cat => setCatalogReqs(cat.clauses.flatMap(c => c.requirements)))
      .catch(() => setCatalogReqs([]));
  }, [selectedStdForLink]);

  const openCreateModal = () => {
    setEditingPolicy(null);
    setForm({ ...EMPTY_FORM, unitCode: unitFilter || '' });
    setFormError(null);
    setModalOpen(true);
  };

  const openEditModal = (policy: PolicyDto) => {
    setEditingPolicy(policy);
    setForm({
      policyCode: policy.policyCode,
      titleAr: policy.titleAr,
      titleEn: policy.titleEn,
      category: policy.category,
      unitCode: policy.unitCode,
      isoClauseReference: policy.isoClauseReference || '',
      version: policy.version,
      status: policy.status,
      effectiveDate: policy.effectiveDate ? policy.effectiveDate.slice(0, 10) : '',
      reviewDueDate: policy.reviewDueDate ? policy.reviewDueDate.slice(0, 10) : '',
      ownerNameAr: policy.ownerNameAr,
      ownerNameEn: policy.ownerNameEn || '',
      summaryAr: policy.summaryAr,
      summaryEn: policy.summaryEn || '',
      documentReference: policy.documentReference || '',
      changeNotes: ''
    });
    setFormError(null);
    setModalOpen(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setFormError(null);
    setNotice(null);
    try {
      const payload: SavePolicyRequest = {
        ...form,
        effectiveDate: form.effectiveDate ? form.effectiveDate : null,
        reviewDueDate: form.reviewDueDate ? form.reviewDueDate : null,
        isoClauseReference: form.isoClauseReference || null,
        documentReference: form.documentReference || null,
        changeNotes: form.changeNotes || null
      };
      if (editingPolicy) {
        await updatePolicy(editingPolicy.id, payload);
        setNotice(isRtl ? 'تم تحديث بيانات السياسة وإصدار سجل التغيير.' : 'Policy updated successfully.');
      } else {
        await createPolicy(payload);
        setNotice(isRtl ? 'تم تسجيل السياسة / الإجراء الجديد في السجل.' : 'New policy registered successfully.');
      }
      setModalOpen(false);
      await loadPolicies();
    } catch (err: any) {
      setFormError(err.message || (isRtl ? 'فشل حفظ بيانات السياسة.' : 'Failed to save policy.'));
    } finally {
      setSaving(false);
    }
  };

  const handleConfirmArchive = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!archiveTarget) return;
    if (archiveReason.trim().length < 5) {
      setError(isRtl ? 'سبب الأرشفة إلزامي ويجب ألا يقل عن 5 أحرف.' : 'Archive reason must be at least 5 characters.');
      return;
    }
    setArchiving(true);
    setError(null);
    setNotice(null);
    try {
      await archivePolicy(archiveTarget.id, { reason: archiveReason.trim() });
      setArchiveTarget(null);
      setArchiveReason('');
      setNotice(isRtl ? 'تمت أرشفة السياسة مع الحفاظ على سجل الإصدارات التاريخي.' : 'Policy archived preserving version history.');
      await loadPolicies();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشلت أرشفة السياسة.' : 'Failed to archive policy.'));
    } finally {
      setArchiving(false);
    }
  };

  const openDetailModal = async (policyId: string) => {
    setDetailLoading(true);
    setError(null);
    try {
      const full = await fetchPolicyById(policyId);
      setDetailPolicy(full);
      setDetailTab('versions');
      setNewVerLabel(`${(full.versionNumber || 1) + 1}.0`);
      setNewVerTitleAr(full.titleAr);
      setNewVerTitleEn(full.titleEn);
      setNewVerSummaryAr(full.summaryAr);
      setNewVerSummaryEn(full.summaryEn || '');
      setAttachTargetVerId(full.currentVersionId || full.versions[0]?.id || '');
      const scopedPolicyAudits = audits.filter(a => a.organizationalUnitCode === full.unitCode);
      if (scopedPolicyAudits.length > 0 && !selectedAuditForLink) {
        setSelectedAuditForLink(scopedPolicyAudits[0].id);
      }
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحميل تفاصيل السياسة.' : 'Failed to load policy details.'));
    } finally {
      setDetailLoading(false);
    }
  };

  const handleCreateVersion = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detailPolicy) return;
    setCreatingVer(true);
    setError(null);
    try {
      await createPolicyVersion(detailPolicy.id, {
        versionLabel: newVerLabel.trim(),
        titleAr: newVerTitleAr.trim(),
        titleEn: newVerTitleEn.trim(),
        summaryAr: newVerSummaryAr.trim(),
        summaryEn: newVerSummaryEn.trim(),
        isoClauseReference: detailPolicy.isoClauseReference || undefined,
        lifecycleStatus: newVerStatus,
        changeNotes: newVerNotes.trim() || undefined
      });
      setNewVerNotes('');
      await openDetailModal(detailPolicy.id);
      await loadPolicies();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر إنشاء الإصدار الجديد.' : 'Failed to create version.'));
    } finally {
      setCreatingVer(false);
    }
  };

  const handleUploadAttachment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detailPolicy || !attachFile) return;
    setUploadingFile(true);
    setError(null);
    try {
      await uploadPolicyDocument(detailPolicy.id, attachFile, attachTargetVerId || undefined, attachNotes.trim() || undefined);
      setAttachFile(null);
      setAttachNotes('');
      await openDetailModal(detailPolicy.id);
      await loadPolicies();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر رفع مرفق السياسة.' : 'Failed to upload policy attachment.'));
    } finally {
      setUploadingFile(false);
    }
  };

  const handleLinkRequirements = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detailPolicy || selectedReqIds.length === 0) return;
    setLinkingReqs(true);
    setError(null);
    try {
      const updated = await linkPolicyRequirements(detailPolicy.id, {
        isoRequirementIds: selectedReqIds,
        notes: reqLinkNotes.trim() || undefined
      });
      setDetailPolicy(prev => (prev && prev.id === updated.id ? updated : null));
      setSelectedReqIds([]);
      setReqLinkNotes('');
      await loadPolicies();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل ربط السياسة بالمتطلبات.' : 'Failed to link requirements.'));
    } finally {
      setLinkingReqs(false);
    }
  };

  const handleLinkAudit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detailPolicy || !selectedAuditForLink) return;
    setLinkingAudit(true);
    setError(null);
    try {
      const updated = await linkPolicyAudit(detailPolicy.id, {
        auditId: selectedAuditForLink,
        notes: auditLinkNotes.trim() || undefined
      });
      setDetailPolicy(prev => (prev && prev.id === updated.id ? updated : null));
      setAuditLinkNotes('');
      await loadPolicies();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل ربط السياسة بالتدقيق.' : 'Failed to link audit.'));
    } finally {
      setLinkingAudit(false);
    }
  };

  const hcAudits = detailPolicy
    ? audits.filter(a => a.organizationalUnitCode === detailPolicy.unitCode)
    : audits;

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-lg font-bold text-zu-text">
            {isRtl ? 'إدارة السياسات والإجراءات المعتمدة' : 'Approved Policies & Procedures'}
          </h2>
          <p className="text-xs text-zu-text-muted">
            {isRtl
              ? 'السجل المؤسسي الموحد لسياسات وبروتوكولات الجامعة والجهات التابعة المرتبطة ببنود المعيار كمرجعيات رسمية للتدقيق والتقارير.'
              : 'University-wide quality policies & procedures scoped by institutional entity for audit & official reporting.'}
          </p>
        </div>

        {isQualityManager && (
          <button
            onClick={openCreateModal}
            className="flex items-center gap-1.5 px-4 py-2 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs"
          >
            <Plus className="w-4 h-4" />
            <span>{isRtl ? 'إضافة سياسة / إجراء جديد' : 'Add Policy / Procedure'}</span>
          </button>
        )}
      </div>

      {/* Filter Bar */}
      <div className="bg-white rounded-xl border border-zu-border p-4 shadow-xs flex flex-wrap items-center gap-3 text-xs">
        <div className="flex-1 min-w-52 relative">
          <Search className="w-3.5 h-3.5 text-zu-text-muted absolute top-2.5 start-3" />
          <input
            type="text"
            value={searchTerm}
            onChange={e => setSearchTerm(e.target.value)}
            onKeyDown={e => e.key === 'Enter' && loadPolicies()}
            placeholder={isRtl ? 'ابحث برمز السياسة أو العنوان أو بند ISO...' : 'Search by code, title, or ISO clause...'}
            className="w-full ps-8 pe-3 py-2 rounded-lg border border-zu-border focus:outline-zu-primary"
          />
        </div>
        <select
          data-testid="policy-unit-filter"
          value={unitFilter}
          onChange={e => setUnitFilter(e.target.value)}
          disabled={!isQualityManager && Boolean(assignedUnitCode)}
          className="p-2 rounded-lg border border-zu-border bg-white font-medium disabled:opacity-60"
        >
          {isQualityManager && (
            <option value="">{isRtl ? '— جميع الجهات والكليات —' : '— All Entities & Colleges —'}</option>
          )}
          {operationalUnits.map(u => (
            <option key={u.id} value={u.code}>
              {isRtl ? `${u.nameAr} (${u.code})` : `${u.nameEn || u.nameAr} (${u.code})`}
            </option>
          ))}
        </select>
        <select
          value={categoryFilter}
          onChange={e => setCategoryFilter(e.target.value)}
          className="p-2 rounded-lg border border-zu-border bg-white font-medium"
        >
          <option value="">{isRtl ? '— جميع التصنيفات —' : '— All Categories —'}</option>
          <option value="HealthCenterProtocol">HealthCenterProtocol</option>
          <option value="QualityPolicy">QualityPolicy</option>
          <option value="Procedure">Procedure</option>
          <option value="Guideline">Guideline</option>
          <option value="Form">Form</option>
        </select>
        <select
          value={statusFilter}
          onChange={e => setStatusFilter(e.target.value)}
          className="p-2 rounded-lg border border-zu-border bg-white font-medium"
        >
          <option value="">{isRtl ? '— جميع الحالات —' : '— All Statuses —'}</option>
          <option value="Active">{isRtl ? 'معتمدة وسارية (Active)' : 'Active'}</option>
          <option value="UnderReview">{isRtl ? 'قيد المراجعة (UnderReview)' : 'UnderReview'}</option>
          <option value="Draft">{isRtl ? 'مسودة (Draft)' : 'Draft'}</option>
          <option value="Archived">{isRtl ? 'مؤرشفة (Archived)' : 'Archived'}</option>
        </select>
        <button
          onClick={loadPolicies}
          className="px-3 py-2 rounded-lg border border-zu-border bg-zu-subtle hover:bg-slate-200/70 font-semibold flex items-center gap-1"
        >
          <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
          <span>{isRtl ? 'تحديث' : 'Refresh'}</span>
        </button>
      </div>

      {error && (
        <div className="p-3 bg-rose-50 border border-rose-200 rounded-xl text-rose-800 text-xs flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {notice && (
        <div className="p-3 bg-emerald-50 border border-emerald-200 rounded-xl text-emerald-800 text-xs flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0" />
          <span>{notice}</span>
        </div>
      )}

      {/* Table */}
      <div className="bg-white rounded-xl border border-zu-border shadow-xs overflow-hidden">
        {loading ? (
          <div className="p-10 text-center text-xs text-zu-text-muted">
            <RefreshCw className="w-5 h-5 animate-spin mx-auto mb-2 text-zu-primary" />
            {isRtl ? 'جاري تحميل سجل السياسات...' : 'Loading policies...'}
          </div>
        ) : policies.length === 0 ? (
          <div className="p-10 text-center space-y-2">
            <FileText className="w-10 h-10 text-zu-text-muted mx-auto" />
            <h3 className="text-sm font-bold text-zu-text">
              {isRtl ? 'لا توجد سياسات مسجلة بعد' : 'No Policies Registered Yet'}
            </h3>
            <p className="text-xs text-zu-text-muted">
              {isRtl
                ? 'أضف السياسات والإجراءات المعتمدة للجهة ليتم تضمينها في نطاقات التدقيق والتقارير الرسمية.'
                : 'Add approved institutional policies so they are referenced in official audit scopes and reports.'}
            </p>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-xs text-right border-collapse">
              <thead>
                <tr className="bg-zu-subtle border-b border-zu-border text-zu-text-muted">
                  <th className="p-3 font-semibold">{isRtl ? 'الرمز والإصدار' : 'Code & Ver'}</th>
                  <th className="p-3 font-semibold">{isRtl ? 'العنوان الرسمي' : 'Title'}</th>
                  <th className="p-3 font-semibold">{isRtl ? 'التصنيف' : 'Category'}</th>
                  <th className="p-3 font-semibold">{isRtl ? 'بند ISO المرجعي' : 'ISO Clause'}</th>
                  <th className="p-3 font-semibold">{isRtl ? 'الحالة' : 'Status'}</th>
                  <th className="p-3 font-semibold">{isRtl ? 'المسؤول والروابط' : 'Owner & Links'}</th>
                  <th className="p-3 font-semibold text-center">{isRtl ? 'إجراءات' : 'Actions'}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-zu-border">
                {policies.map(p => (
                  <tr key={p.id} className="hover:bg-zu-subtle/40 transition-colors">
                    <td className="p-3">
                      <span className="font-mono font-bold text-zu-primary block" dir="ltr">{p.policyCode}</span>
                      <span className="font-mono text-[10px] text-zu-text-muted" dir="ltr">v{p.version}</span>
                    </td>
                    <td className="p-3 max-w-xs">
                      <span className="font-semibold text-zu-text block">{isRtl ? p.titleAr : p.titleEn || p.titleAr}</span>
                      {p.summaryAr && <span className="text-[11px] text-zu-text-muted line-clamp-2">{p.summaryAr}</span>}
                    </td>
                    <td className="p-3">
                      <span className="px-2 py-0.5 rounded bg-slate-100 text-slate-700 text-[10px] font-medium block w-fit">
                        {p.category}
                      </span>
                      <span className="font-mono text-[10px] text-indigo-700 mt-0.5 block" dir="ltr">
                        {p.unitCode}
                      </span>
                    </td>
                    <td className="p-3 font-mono text-[11px]" dir="ltr">{p.isoClauseReference || '—'}</td>
                    <td className="p-3">
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${
                          p.status === 'Active'
                            ? 'bg-emerald-50 text-emerald-700 border-emerald-200'
                            : p.status === 'UnderReview'
                            ? 'bg-amber-50 text-amber-800 border-amber-200'
                            : 'bg-slate-100 text-slate-700 border-slate-200'
                        }`}
                      >
                        {p.status}
                      </span>
                    </td>
                    <td className="p-3 text-[11px]">
                      <div>{p.ownerNameAr || '—'}</div>
                      <div className="text-[10px] text-zu-text-muted font-mono" dir="ltr">
                        v:{p.versionsCount ?? 1} · req:{p.linkedRequirementsCount ?? 0} · aud:{p.linkedAuditsCount ?? 0}
                      </div>
                    </td>
                    <td className="p-3 text-center">
                      <div className="flex items-center justify-center gap-1.5">
                        <button
                          onClick={() => openDetailModal(p.id)}
                          className="p-1.5 rounded-lg border border-zu-border hover:bg-slate-100 text-zu-text"
                          title={isRtl ? 'الإصدارات والمرفقات والروابط' : 'Versions, Attachments & Links'}
                        >
                          <Eye className="w-3.5 h-3.5" />
                        </button>
                        {isQualityManager && p.status !== 'Archived' && (
                          <>
                            <button
                              onClick={() => openEditModal(p)}
                              className="p-1.5 rounded-lg border border-zu-border hover:bg-blue-50 text-zu-primary"
                              title={isRtl ? 'تعديل' : 'Edit'}
                            >
                              <Pencil className="w-3.5 h-3.5" />
                            </button>
                            <button
                              onClick={() => {
                                setArchiveTarget(p);
                                setArchiveReason('');
                              }}
                              className="p-1.5 rounded-lg border border-amber-200 hover:bg-amber-50 text-amber-700"
                              title={isRtl ? 'أرشفة السياسة' : 'Archive Policy'}
                            >
                              <Archive className="w-3.5 h-3.5" />
                            </button>
                          </>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Archive Confirmation Modal */}
      {archiveTarget && (
        <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
          <form onSubmit={handleConfirmArchive} className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-md p-5 space-y-3 text-xs">
            <div className="flex items-center justify-between">
              <h3 className="font-bold text-sm text-amber-800 flex items-center gap-1.5">
                <ShieldAlert className="w-4 h-4" />
                <span>{isRtl ? 'أرشفة السياسة (سجل غير إتلافي)' : 'Archive Policy (Non-Destructive)'}</span>
              </h3>
              <button type="button" onClick={() => setArchiveTarget(null)} className="text-gray-400 hover:text-gray-600">
                <X className="w-4 h-4" />
              </button>
            </div>
            <p className="text-zu-text-muted">
              {isRtl
                ? `يُحظر الحذف الإتلافي؛ ستُحوَّل السياسة "${archiveTarget.titleAr}" إلى Archived مع بقاء سجلها التاريخي وارتباطاتها.`
                : `Destructive delete is forbidden; "${archiveTarget.policyCode}" will be archived while preserving all history.`}
            </p>
            <div>
              <label className="block font-semibold mb-1">{isRtl ? 'سبب الأرشفة * (≥ 5 أحرف)' : 'Archive Reason * (>= 5 chars)'}</label>
              <textarea
                rows={2}
                required
                value={archiveReason}
                onChange={e => setArchiveReason(e.target.value)}
                className="w-full p-2 rounded-lg border border-zu-border"
              />
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setArchiveTarget(null)} className="px-3 py-1.5 rounded-lg border border-zu-border">
                {isRtl ? 'إلغاء' : 'Cancel'}
              </button>
              <button type="submit" disabled={archiving} className="px-4 py-1.5 rounded-lg bg-amber-600 text-white font-bold disabled:opacity-50">
                {archiving ? (isRtl ? 'جاري الأرشفة...' : 'Archiving...') : (isRtl ? 'تأكيد الأرشفة' : 'Confirm Archive')}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Detail / Versions / File Upload / Links Modal */}
      {(detailPolicy || detailLoading) && (
        <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-xs flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl shadow-2xl border border-zu-border w-full max-w-4xl max-h-[92vh] flex flex-col overflow-hidden">
            <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
              <div>
                <h3 className="text-sm font-bold text-zu-text flex items-center gap-2">
                  <GitBranch className="w-4 h-4 text-zu-primary" />
                  <span>{detailPolicy ? `${detailPolicy.policyCode} — ${detailPolicy.titleAr}` : isRtl ? 'جاري التحميل...' : 'Loading...'}</span>
                </h3>
                {detailPolicy && (
                  <p className="text-[11px] text-zu-text-muted mt-0.5">
                    {detailPolicy.titleEn} · {detailPolicy.status} · v{detailPolicy.version}
                  </p>
                )}
              </div>
              <button onClick={() => setDetailPolicy(null)} className="p-1.5 rounded-lg hover:bg-gray-100">
                <X className="w-4 h-4" />
              </button>
            </div>

            {detailLoading || !detailPolicy ? (
              <div className="p-10 text-center text-xs text-zu-text-muted">{isRtl ? 'جاري تحميل السجل...' : 'Loading details...'}</div>
            ) : (
              <div className="p-5 overflow-y-auto space-y-4 text-xs flex-1">
                {detailPolicy.archiveReason && (
                  <div className="p-3 rounded-lg bg-amber-50 border border-amber-200 text-amber-800">
                    <strong>{isRtl ? 'سبب الأرشفة:' : 'Archive Reason:'}</strong> {detailPolicy.archiveReason}
                  </div>
                )}

                <div className="flex gap-2 border-b border-zu-border pb-2">
                  <button
                    type="button"
                    onClick={() => setDetailTab('versions')}
                    className={`px-3 py-1.5 rounded-lg font-bold ${detailTab === 'versions' ? 'bg-zu-primary text-white' : 'bg-gray-100 text-gray-700'}`}
                  >
                    {isRtl ? 'سجل الإصدارات والمرفقات' : 'Versions & Attachments'} ({detailPolicy.versions.length})
                  </button>
                  <button
                    type="button"
                    onClick={() => setDetailTab('links')}
                    className={`px-3 py-1.5 rounded-lg font-bold ${detailTab === 'links' ? 'bg-zu-primary text-white' : 'bg-gray-100 text-gray-700'}`}
                  >
                    {isRtl ? 'الربط بالمعايير والتدقيق' : 'Requirement & Audit Links'} ({detailPolicy.linkedRequirements.length + detailPolicy.linkedAudits.length})
                  </button>
                </div>

                {detailTab === 'versions' && (
                  <div className="space-y-4">
                    <div className="space-y-2">
                      {detailPolicy.versions.map(v => (
                        <div key={v.id} className="border border-zu-border rounded-xl p-3 bg-white flex flex-col sm:flex-row sm:items-center justify-between gap-2">
                          <div className="space-y-1">
                            <div className="flex items-center gap-2">
                              <span className="font-mono font-bold text-zu-primary" dir="ltr">
                                v{v.versionLabel} (#{v.versionNumber})
                              </span>
                              <span className="px-2 py-0.5 rounded bg-slate-100 text-slate-700 text-[10px] font-bold">
                                {v.lifecycleStatus}
                              </span>
                            </div>
                            <div className="font-semibold text-zu-text">{v.titleAr}</div>
                            {v.changeNotes && <div className="text-[11px] text-zu-text-muted">{v.changeNotes}</div>}
                            {v.originalFileName && (
                              <div className="font-mono text-[10px] text-emerald-700" dir="ltr">
                                File: {v.originalFileName} {v.sha256Hash ? `· SHA256: ${v.sha256Hash.slice(0, 16)}...` : ''}
                              </div>
                            )}
                          </div>
                          {v.originalFileName && (
                            <button
                              type="button"
                              onClick={() => downloadPolicyVersionDocument(detailPolicy.id, v.id, v.originalFileName || undefined)}
                              className="px-3 py-1.5 rounded-lg border border-zu-border hover:bg-gray-100 font-bold flex items-center gap-1 shrink-0"
                            >
                              <Download className="w-3.5 h-3.5" />
                              <span>{isRtl ? 'تنزيل المرفق' : 'Download File'}</span>
                            </button>
                          )}
                        </div>
                      ))}
                    </div>

                    {isQualityManager && detailPolicy.status !== 'Archived' && (
                      <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                        <form onSubmit={handleCreateVersion} className="border border-zu-border rounded-xl p-3.5 bg-zu-surface/50 space-y-2">
                          <div className="font-bold text-zu-text">{isRtl ? 'إصدار نسخة جديدة للسياسة' : 'Create New Policy Version'}</div>
                          <div className="grid grid-cols-2 gap-2">
                            <input
                              required
                              value={newVerLabel}
                              onChange={e => setNewVerLabel(e.target.value)}
                              placeholder="2.0"
                              className="p-2 border border-zu-border rounded-lg bg-white font-mono"
                              dir="ltr"
                            />
                            <select
                              value={newVerStatus}
                              onChange={e => setNewVerStatus(e.target.value)}
                              className="p-2 border border-zu-border rounded-lg bg-white"
                            >
                              <option value="Active">Active</option>
                              <option value="UnderReview">UnderReview</option>
                              <option value="Draft">Draft</option>
                            </select>
                          </div>
                          <input
                            required
                            value={newVerTitleAr}
                            onChange={e => setNewVerTitleAr(e.target.value)}
                            placeholder={isRtl ? 'عنوان الإصدار الجديد' : 'Arabic Title'}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          />
                          <input
                            value={newVerNotes}
                            onChange={e => setNewVerNotes(e.target.value)}
                            placeholder={isRtl ? 'ملاحظات التغيير...' : 'Change notes...'}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          />
                          <button
                            type="submit"
                            disabled={creatingVer}
                            className="w-full py-1.5 rounded-lg bg-zu-primary text-white font-bold disabled:opacity-50"
                          >
                            {creatingVer ? (isRtl ? 'جاري الإنشاء...' : 'Creating...') : (isRtl ? 'اعتماد إصدار جديد' : 'Create Version')}
                          </button>
                        </form>

                        <form onSubmit={handleUploadAttachment} className="border border-zu-border rounded-xl p-3.5 bg-zu-surface/50 space-y-2">
                          <div className="font-bold text-zu-text flex items-center gap-1.5">
                            <Upload className="w-3.5 h-3.5 text-zu-primary" />
                            <span>{isRtl ? 'رفع وثيقة السياسة (PDF / DOCX)' : 'Upload Policy Document (PDF / DOCX)'}</span>
                          </div>
                          <select
                            value={attachTargetVerId}
                            onChange={e => setAttachTargetVerId(e.target.value)}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          >
                            {detailPolicy.versions.map(v => (
                              <option key={v.id} value={v.id}>
                                v{v.versionLabel} (#{v.versionNumber})
                              </option>
                            ))}
                          </select>
                          <input
                            type="file"
                            accept=".pdf,.docx"
                            onChange={e => setAttachFile(e.target.files?.[0] || null)}
                            className="w-full p-1.5 border border-zu-border rounded-lg bg-white"
                          />
                          <input
                            value={attachNotes}
                            onChange={e => setAttachNotes(e.target.value)}
                            placeholder={isRtl ? 'ملاحظات المرفق...' : 'Attachment notes...'}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          />
                          <button
                            type="submit"
                            disabled={!attachFile || uploadingFile}
                            className="w-full py-1.5 rounded-lg bg-amber-600 text-white font-bold disabled:opacity-50"
                          >
                            {uploadingFile ? (isRtl ? 'جاري الرفع...' : 'Uploading...') : (isRtl ? 'رفع المرفق وحساب SHA-256' : 'Upload Attachment')}
                          </button>
                        </form>
                      </div>
                    )}
                  </div>
                )}

                {detailTab === 'links' && (
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <div className="border border-zu-border rounded-xl p-3.5 space-y-3">
                      <div className="font-bold flex items-center gap-1.5">
                        <Link2 className="w-4 h-4 text-zu-primary" />
                        <span>{isRtl ? 'المتطلبات المعيارية المرتبطة' : 'Linked ISO Requirements'}</span>
                      </div>
                      <div className="space-y-1.5 max-h-40 overflow-y-auto">
                        {detailPolicy.linkedRequirements.length === 0 ? (
                          <p className="text-zu-text-muted">{isRtl ? 'لا توجد متطلبات مرتبطة بعد.' : 'No linked requirements yet.'}</p>
                        ) : (
                          detailPolicy.linkedRequirements.map(r => (
                            <div key={r.linkId} className="p-2 rounded bg-zu-surface border border-zu-border">
                              <span className="font-mono font-bold text-zu-primary" dir="ltr">{r.requirementCode}</span> — {r.descriptionAr}
                            </div>
                          ))
                        )}
                      </div>
                      {isQualityManager && detailPolicy.status !== 'Archived' && standards.length > 0 && (
                        <form onSubmit={handleLinkRequirements} className="space-y-2 border-t border-zu-border pt-2">
                          <select
                            value={selectedStdForLink}
                            onChange={e => setSelectedStdForLink(e.target.value)}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          >
                            {standards.map(s => (
                              <option key={s.id} value={s.id}>{s.code} ({s.requirementsCount})</option>
                            ))}
                          </select>
                          <select
                            multiple
                            value={selectedReqIds}
                            onChange={e => setSelectedReqIds(Array.from(e.target.selectedOptions, o => o.value))}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white h-24"
                          >
                            {catalogReqs.map(r => (
                              <option key={r.requirementId} value={r.requirementId}>
                                {r.requirementCode} — {r.descriptionAr.slice(0, 50)}
                              </option>
                            ))}
                          </select>
                          <input
                            value={reqLinkNotes}
                            onChange={e => setReqLinkNotes(e.target.value)}
                            placeholder={isRtl ? 'ملاحظات الربط...' : 'Link notes...'}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          />
                          <button
                            type="submit"
                            disabled={linkingReqs || selectedReqIds.length === 0}
                            className="w-full py-1.5 rounded-lg bg-zu-primary text-white font-bold disabled:opacity-50"
                          >
                            {linkingReqs ? (isRtl ? 'جاري الربط...' : 'Linking...') : (isRtl ? 'ربط المتطلبات المحددة' : 'Link Selected Requirements')}
                          </button>
                        </form>
                      )}
                    </div>

                    <div className="border border-zu-border rounded-xl p-3.5 space-y-3">
                      <div className="font-bold flex items-center gap-1.5">
                        <Link2 className="w-4 h-4 text-emerald-600" />
                        <span>{isRtl ? 'عمليات التدقيق المرتبطة' : 'Linked Audits'}</span>
                      </div>
                      <div className="space-y-1.5 max-h-40 overflow-y-auto">
                        {detailPolicy.linkedAudits.length === 0 ? (
                          <p className="text-zu-text-muted">{isRtl ? 'غير مرتبطة بعملية تدقيق بعد.' : 'Not linked to any audit yet.'}</p>
                        ) : (
                          detailPolicy.linkedAudits.map(a => (
                            <div key={a.linkId} className="p-2 rounded bg-zu-surface border border-zu-border flex justify-between">
                              <span className="font-mono" dir="ltr">{a.auditId.slice(0, 8)}... (v{a.pinnedVersionLabel || detailPolicy.version})</span>
                              <span className="font-bold">{a.auditStatus}</span>
                            </div>
                          ))
                        )}
                      </div>
                      {isQualityManager && detailPolicy.status !== 'Archived' && hcAudits.length > 0 && (
                        <form onSubmit={handleLinkAudit} className="space-y-2 border-t border-zu-border pt-2">
                          <select
                            value={selectedAuditForLink}
                            onChange={e => setSelectedAuditForLink(e.target.value)}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          >
                            {hcAudits.map(a => (
                              <option key={a.id} value={a.id}>
                                {a.standardCode} ({a.currentStatus}) — {a.startDate.slice(0, 10)}
                              </option>
                            ))}
                          </select>
                          <input
                            value={auditLinkNotes}
                            onChange={e => setAuditLinkNotes(e.target.value)}
                            placeholder={isRtl ? 'ملاحظات ربط التدقيق...' : 'Audit link notes...'}
                            className="w-full p-2 border border-zu-border rounded-lg bg-white"
                          />
                          <button
                            type="submit"
                            disabled={linkingAudit}
                            className="w-full py-1.5 rounded-lg bg-emerald-600 text-white font-bold disabled:opacity-50"
                          >
                            {linkingAudit ? (isRtl ? 'جاري التثبيت...' : 'Pinning...') : (isRtl ? 'ربط وتثبيت النسخة بالتدقيق' : 'Link & Pin to Audit')}
                          </button>
                        </form>
                      )}
                    </div>
                  </div>
                )}
              </div>
            )}
          </div>
        </div>
      )}

      {/* Create/Edit Modal */}
      {modalOpen && (
        <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-2xl overflow-hidden flex flex-col max-h-[90vh]">
            <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
              <h3 className="text-sm font-bold text-zu-text">
                {editingPolicy
                  ? (isRtl ? 'تعديل سياسة / إجراء معتمد' : 'Edit Policy / Procedure')
                  : (isRtl ? 'إضافة سياسة / إجراء جديد' : 'New Policy / Procedure')}
              </h3>
              <button onClick={() => setModalOpen(false)} className="p-1 text-zu-text-muted hover:text-zu-text">
                <X className="w-4 h-4" />
              </button>
            </div>
            <form onSubmit={handleSave} className="p-5 overflow-y-auto space-y-3 text-xs">
              {formError && (
                <div className="p-2.5 bg-rose-50 border border-rose-200 rounded-lg text-rose-800">{formError}</div>
              )}
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'رمز السياسة *' : 'Policy Code *'}</label>
                  <input
                    required
                    value={form.policyCode}
                    onChange={e => setForm({ ...form, policyCode: e.target.value })}
                    placeholder="ZU-HC-POL-001"
                    className="w-full p-2 rounded-lg border border-zu-border font-mono"
                    dir="ltr"
                  />
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الإصدار *' : 'Version *'}</label>
                  <input
                    required
                    value={form.version}
                    onChange={e => setForm({ ...form, version: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border font-mono"
                    dir="ltr"
                  />
                </div>
              </div>
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'العنوان الرسمي بالعربية *' : 'Arabic Title *'}</label>
                  <input
                    required
                    value={form.titleAr}
                    onChange={e => setForm({ ...form, titleAr: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border"
                  />
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'العنوان الرسمي بالإنجليزية' : 'English Title'}</label>
                  <input
                    value={form.titleEn || ''}
                    onChange={e => setForm({ ...form, titleEn: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border"
                    dir="ltr"
                  />
                </div>
              </div>
              <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الجهة / الوحدة التنظيمية *' : 'Institutional Entity *'}</label>
                  <select
                    required
                    data-testid="policy-form-unit-select"
                    value={form.unitCode}
                    onChange={e => setForm({ ...form, unitCode: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border bg-white"
                  >
                    <option value="">{isRtl ? '— اختر الجهة —' : '— Select Entity —'}</option>
                    {operationalUnits.map(u => (
                      <option key={u.id} value={u.code}>
                        {isRtl ? `${u.nameAr} (${u.code})` : `${u.nameEn || u.nameAr} (${u.code})`}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'التصنيف' : 'Category'}</label>
                  <select
                    value={form.category}
                    onChange={e => setForm({ ...form, category: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border bg-white"
                  >
                    <option value="QualityPolicy">QualityPolicy</option>
                    <option value="Procedure">Procedure</option>
                    <option value="HealthCenterProtocol">HealthCenterProtocol</option>
                    <option value="Guideline">Guideline</option>
                    <option value="Form">Form</option>
                  </select>
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الحالة' : 'Status'}</label>
                  <select
                    value={form.status}
                    onChange={e => setForm({ ...form, status: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border bg-white"
                  >
                    <option value="Active">Active</option>
                    <option value="UnderReview">UnderReview</option>
                    <option value="Draft">Draft</option>
                  </select>
                </div>
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'بند ISO المرجعي' : 'ISO Clause Ref'}</label>
                  <input
                    value={form.isoClauseReference || ''}
                    onChange={e => setForm({ ...form, isoClauseReference: e.target.value })}
                    placeholder="ISO 21001:2025 - 8.5.1"
                    className="w-full p-2 rounded-lg border border-zu-border font-mono"
                    dir="ltr"
                  />
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'مرجع الوثيقة الورقية / الرقمي' : 'Document Reference'}</label>
                  <input
                    value={form.documentReference || ''}
                    onChange={e => setForm({ ...form, documentReference: e.target.value })}
                    placeholder="REF-HC-2026-01"
                    className="w-full p-2 rounded-lg border border-zu-border font-mono"
                    dir="ltr"
                  />
                </div>
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'تاريخ السريان' : 'Effective Date'}</label>
                  <input
                    type="date"
                    value={form.effectiveDate || ''}
                    onChange={e => setForm({ ...form, effectiveDate: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border"
                    dir="ltr"
                  />
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'موعد المراجعة الدورية' : 'Review Due Date'}</label>
                  <input
                    type="date"
                    value={form.reviewDueDate || ''}
                    onChange={e => setForm({ ...form, reviewDueDate: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border"
                    dir="ltr"
                  />
                </div>
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الجهة / المالك (عربي)' : 'Owner (AR)'}</label>
                  <input
                    value={form.ownerNameAr || ''}
                    onChange={e => setForm({ ...form, ownerNameAr: e.target.value })}
                    placeholder="مدير المركز الصحي"
                    className="w-full p-2 rounded-lg border border-zu-border"
                  />
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الجهة / المالك (إنجليزي)' : 'Owner (EN)'}</label>
                  <input
                    value={form.ownerNameEn || ''}
                    onChange={e => setForm({ ...form, ownerNameEn: e.target.value })}
                    placeholder="Health Center Director"
                    className="w-full p-2 rounded-lg border border-zu-border"
                    dir="ltr"
                  />
                </div>
              </div>
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الملخص والضوابط التشغيلية (عربي)' : 'Summary & Operational Controls (AR)'}</label>
                  <textarea
                    rows={3}
                    value={form.summaryAr || ''}
                    onChange={e => setForm({ ...form, summaryAr: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border"
                  />
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الملخص بالإنجليزية' : 'Summary (EN)'}</label>
                  <textarea
                    rows={3}
                    value={form.summaryEn || ''}
                    onChange={e => setForm({ ...form, summaryEn: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border"
                    dir="ltr"
                  />
                </div>
              </div>
              {editingPolicy && (
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'ملاحظات التعديل (تُحفظ مع الإصدار)' : 'Change Notes'}</label>
                  <input
                    value={form.changeNotes || ''}
                    onChange={e => setForm({ ...form, changeNotes: e.target.value })}
                    className="w-full p-2 rounded-lg border border-zu-border"
                  />
                </div>
              )}
              <div className="pt-2 flex justify-end gap-2 border-t border-zu-border">
                <button
                  type="button"
                  onClick={() => setModalOpen(false)}
                  className="px-4 py-2 rounded-lg border border-zu-border bg-white font-semibold"
                >
                  {isRtl ? 'إلغاء' : 'Cancel'}
                </button>
                <button
                  type="submit"
                  disabled={saving}
                  className="px-4 py-2 rounded-lg bg-zu-primary text-white font-semibold flex items-center gap-1.5 disabled:opacity-50"
                >
                  <CheckCircle2 className="w-4 h-4" />
                  <span>{saving ? (isRtl ? 'جاري الحفظ...' : 'Saving...') : (isRtl ? 'حفظ السياسة' : 'Save Policy')}</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
};
