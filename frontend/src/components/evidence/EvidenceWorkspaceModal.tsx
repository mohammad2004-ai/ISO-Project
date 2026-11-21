import React, { useState, useEffect } from 'react';
import {
  X,
  ShieldCheck,
  FolderArchive,
  Upload,
  FilePlus,
  Download,
  CheckSquare,
  AlertCircle,
  AlertTriangle,
  RefreshCw,
  FileText,
  Layers,
  Copy,
  Check,
  HardDrive,
  Link2,
  Ban,
  ArrowRightLeft
} from 'lucide-react';
import {
  fetchAuditEvidenceSummary,
  fetchEvidenceDocuments,
  fetchAuditEvidenceVersions,
  fetchStandardCatalog,
  downloadEvidenceVersion,
  mapEvidenceRequirement,
  supersedeEvidenceVersion,
  revokeEvidenceVersion
} from '../../services/api';
import type {
  AuditItem,
  UserProfile,
  AuditEvidenceSummaryDto,
  EvidenceDocumentDto,
  EvidenceRequirementMappingDto,
  EvidenceVersionDto,
  IsoRequirementCatalogDto
} from '../../types/api';
import { CreateEvidenceDocumentModal } from './CreateEvidenceDocumentModal';
import { UploadEvidenceModal } from './UploadEvidenceModal';
import { EvaluateSufficiencyModal } from './EvaluateSufficiencyModal';

interface EvidenceWorkspaceModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  currentUser: UserProfile | null;
  getStatusBadge: (status: string) => { label: string; bg: string };
  isRtl: boolean;
}

const MAX_CUMULATIVE_BYTES = 250 * 1024 * 1024; // 250 MB institutional audit limit

type EvidenceWorkspaceModalContentProps = Omit<
  EvidenceWorkspaceModalProps,
  'audit'
> & {
  audit: AuditItem;
};

export const EvidenceWorkspaceModal: React.FC<EvidenceWorkspaceModalProps> = (
  props
) => {
  if (!props.isOpen || !props.audit) {
    return null;
  }

  return (
    <EvidenceWorkspaceModalContent
      key={props.audit.id}
      {...props}
      audit={props.audit}
    />
  );
};

const EvidenceWorkspaceModalContent: React.FC<
  EvidenceWorkspaceModalContentProps
> = ({
  onClose,
  audit,
  currentUser,
  getStatusBadge,
  isRtl,
}) => {

  const [activeTab, setActiveTab] = useState<'documents' | 'mappings'>('documents');
  const [summary, setSummary] = useState<AuditEvidenceSummaryDto | null>(null);
  const [documents, setDocuments] = useState<EvidenceDocumentDto[]>([]);
  const [versions, setVersions] = useState<EvidenceVersionDto[]>([]);
  const [catalogRequirements, setCatalogRequirements] = useState<IsoRequirementCatalogDto[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [lifecycleNotice, setLifecycleNotice] = useState<string | null>(null);
  const [downloadingId, setDownloadingId] = useState<string | null>(null);
  const [copiedAuditId, setCopiedAuditId] = useState<boolean>(false);

  // Sub-modals state
  const [createDocModalOpen, setCreateDocModalOpen] = useState<boolean>(false);
  const [uploadModalOpen, setUploadModalOpen] = useState<boolean>(false);
  const [selectedDocIdForUpload, setSelectedDocIdForUpload] = useState<string | undefined>(undefined);
  const [evaluateModalOpen, setEvaluateModalOpen] = useState<boolean>(false);
  const [selectedMappingForEval, setSelectedMappingForEval] = useState<EvidenceRequirementMappingDto | null>(null);

  // Map / Supersede / Revoke modal state
  const [mapModalVersion, setMapModalVersion] = useState<EvidenceVersionDto | null>(null);
  const [mapReqId, setMapReqId] = useState<string>('');
  const [mapSubmitting, setMapSubmitting] = useState<boolean>(false);

  const [supersedeOldVersion, setSupersedeOldVersion] = useState<EvidenceVersionDto | null>(null);
  const [supersedeNewVersionId, setSupersedeNewVersionId] = useState<string>('');
  const [supersedeReason, setSupersedeReason] = useState<string>('');
  const [supersedeSubmitting, setSupersedeSubmitting] = useState<boolean>(false);

  const [revokeTargetVersion, setRevokeTargetVersion] = useState<EvidenceVersionDto | null>(null);
  const [revokeReason, setRevokeReason] = useState<string>('');
  const [revokeSubmitting, setRevokeSubmitting] = useState<boolean>(false);

  // Authorization checks
  const isQualityManager = currentUser?.roles.includes('ROLE_QUALITY_MANAGER') ?? false;
  const isLeadAuditor = currentUser?.roles.includes('ROLE_LEAD_AUDITOR') ?? false;
  const isQualityOfficer = currentUser?.roles.includes('ROLE_QUALITY_OFFICER') ?? false;
  const isEvidenceCollection = audit.currentStatus === 'EvidenceCollection';

  const loadEvidenceData = async () => {
    setLoading(true);
    setError(null);
    try {
      const [sumData, docsData, versionsData, catalogData] = await Promise.all([
        fetchAuditEvidenceSummary(audit.id).catch((err: any) => {
          // If no evidence summary exists yet, return empty object
          if (err.status === 404) {
            return {
              auditId: audit.id,
              currentStatus: audit.currentStatus,
              organizationalUnitId: audit.organizationalUnitId,
              organizationalUnitNameAr: audit.organizationalUnitNameAr,
              totalEvidenceCount: 0,
              totalFileSizeBytes: 0,
              mappings: []
            } as AuditEvidenceSummaryDto;
          }
          throw err;
        }),
        fetchEvidenceDocuments(isQualityManager ? audit.organizationalUnitId : undefined).catch(() => [] as EvidenceDocumentDto[]),
        fetchAuditEvidenceVersions(audit.id).catch(() => [] as EvidenceVersionDto[]),
        fetchStandardCatalog(audit.isoStandardId).catch(() => null)
      ]);

      setSummary(sumData);
      setDocuments(prev => {
        const fetchedIds = new Set(docsData.map(d => d.id));
        const optimisticOnly = prev.filter(d => !fetchedIds.has(d.id));
        return [...optimisticOnly, ...docsData];
      });
      setVersions(versionsData);
      const reqs = catalogData?.clauses.flatMap(c => c.requirements) ?? [];
      setCatalogRequirements(reqs);
      if (reqs.length > 0 && !mapReqId) {
        setMapReqId(reqs[0].requirementId);
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : (isRtl ? 'تعذر استرجاع بيانات ساحة الأدلة' : 'Failed to load evidence data');
      setError(msg);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadEvidenceData();
  }, [audit.id]);

  const handleCopyId = () => {
    navigator.clipboard.writeText(audit.id);
    setCopiedAuditId(true);
    setTimeout(() => setCopiedAuditId(false), 2000);
  };

  const handleDownload = async (versionId: string, filename?: string) => {
    setDownloadingId(versionId);
    try {
      await downloadEvidenceVersion(versionId, filename);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : (isRtl ? 'تعذر تنزيل الملف' : 'Download failed');
      alert(msg);
    } finally {
      setDownloadingId(null);
    }
  };

  const handleDocumentCreated = (newDoc: EvidenceDocumentDto) => {
    setDocuments(prev => [newDoc, ...prev]);
  };

  const handleVersionUploaded = async (_uploadedVersion: EvidenceVersionDto) => {
    await loadEvidenceData();
  };

  const handleSufficiencyEvaluated = (updated: EvidenceRequirementMappingDto) => {
    if (summary) {
      const updatedMappings = summary.mappings.map(m => (m.id === updated.id ? updated : m));
      setSummary({ ...summary, mappings: updatedMappings });
    }
  };

  const openUploadForDocument = (docId?: string) => {
    setSelectedDocIdForUpload(docId);
    setUploadModalOpen(true);
  };

  const openEvaluationForMapping = (mapping: EvidenceRequirementMappingDto) => {
    setSelectedMappingForEval(mapping);
    setEvaluateModalOpen(true);
  };

  const handleConfirmMapVersion = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!mapModalVersion || !mapReqId) return;
    setMapSubmitting(true);
    setError(null);
    setLifecycleNotice(null);
    try {
      await mapEvidenceRequirement({
        auditId: audit.id,
        isoRequirementId: mapReqId,
        evidenceVersionId: mapModalVersion.id
      });
      setLifecycleNotice(isRtl ? 'تم ربط نسخة الدليل بالمتطلب بنجاح.' : 'Evidence version mapped to requirement.');
      setMapModalVersion(null);
      await loadEvidenceData();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل ربط الدليل بالمتطلب.' : 'Failed to map requirement.'));
    } finally {
      setMapSubmitting(false);
    }
  };

  const handleConfirmSupersede = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!supersedeOldVersion || !supersedeNewVersionId || supersedeReason.trim().length < 3) return;
    setSupersedeSubmitting(true);
    setError(null);
    setLifecycleNotice(null);
    try {
      await supersedeEvidenceVersion({
        oldVersionId: supersedeOldVersion.id,
        newVersionId: supersedeNewVersionId,
        reason: supersedeReason.trim()
      });
      setLifecycleNotice(isRtl ? 'تم استبدال نسخة الدليل بنجاح.' : 'Evidence version superseded.');
      setSupersedeOldVersion(null);
      setSupersedeReason('');
      await loadEvidenceData();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل استبدال النسخة.' : 'Failed to supersede version.'));
    } finally {
      setSupersedeSubmitting(false);
    }
  };

  const handleConfirmRevoke = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!revokeTargetVersion || revokeReason.trim().length < 3) return;
    setRevokeSubmitting(true);
    setError(null);
    setLifecycleNotice(null);
    try {
      await revokeEvidenceVersion({
        versionId: revokeTargetVersion.id,
        reason: revokeReason.trim()
      });
      setLifecycleNotice(isRtl ? 'تم إلغاء نسخة الدليل وتعطيل ارتباطاتها بنجاح.' : 'Evidence version revoked successfully.');
      setRevokeTargetVersion(null);
      setRevokeReason('');
      await loadEvidenceData();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل إلغاء النسخة.' : 'Failed to revoke version.'));
    } finally {
      setRevokeSubmitting(false);
    }
  };

  const statusBadge = getStatusBadge(audit.currentStatus);

  // Cumulative bytes percentage
  const totalSizeBytes = summary?.totalFileSizeBytes ?? 0;
  const cumulativePct = Math.min(100, (totalSizeBytes / MAX_CUMULATIVE_BYTES) * 100);

  // Sufficiency statistics
  const mappings = summary?.mappings ?? [];
  const sufficientCount = mappings.filter(m => m.sufficiencyStatus === 'Sufficient').length;
  const partialCount = mappings.filter(m => m.sufficiencyStatus === 'PartiallySufficient').length;
  const insufficientCount = mappings.filter(m => m.sufficiencyStatus === 'Insufficient').length;
  const notEvaluatedCount = mappings.filter(m => m.sufficiencyStatus === 'NotEvaluated' || !m.sufficiencyStatus).length;

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-xs flex items-center justify-center p-3 sm:p-5">
      <div className="bg-white rounded-2xl shadow-2xl border border-zu-border w-full max-w-5xl overflow-hidden animate-in fade-in zoom-in-95 duration-150 flex flex-col max-h-[92vh]">
        {/* 1. Modal Top Bar */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/60 flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="p-2.5 bg-amber-100 rounded-xl text-amber-800 shadow-xs">
              <FolderArchive className="w-5 h-5" />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <h2 className="text-base font-bold text-zu-text">
                  {isRtl ? 'ساحة الأدلة التدقيقية' : 'Evidence Workspace'}
                </h2>
                <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${statusBadge.bg}`}>
                  {statusBadge.label}
                </span>
              </div>
              <p className="text-xs text-zu-text-muted">
                {isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn} ({audit.organizationalUnitCode}) —{' '}
                <span className="font-mono font-bold text-zu-primary" dir="ltr">{audit.standardCode}</span>
              </p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            {/* Authenticated Role Indicator Pill */}
            <div className="hidden sm:flex items-center gap-1.5 px-3 py-1 bg-white border border-slate-200 rounded-lg text-xs shadow-2xs">
              <span className="w-2 h-2 rounded-full bg-zu-primary" />
              <span className="font-semibold text-zu-text">
                {isQualityManager
                  ? (isRtl ? 'مدير الجودة (إدارة الأدلة والتقييم)' : 'Quality Manager (Full Operational)')
                  : isLeadAuditor
                  ? (isRtl ? 'المدقق الرئيس (اطلاع)' : 'Lead Auditor (View Only)')
                  : isQualityOfficer
                  ? (isRtl ? 'مسؤول جودة الوحدة (اطلاع)' : 'Quality Officer (View Only)')
                  : (isRtl ? 'مشاهدة فقط' : 'Observer')}
              </span>
            </div>

            <button
              onClick={onClose}
              className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-slate-100 transition-colors"
              title={isRtl ? 'إغلاق' : 'Close'}
            >
              <X className="w-5 h-5" />
            </button>
          </div>
        </div>

        {/* 2. Scrollable Body */}
        <div className="p-5 overflow-y-auto flex-1 space-y-4 text-xs">
          {error && (
            <div className="p-3.5 rounded-xl bg-red-50 border border-red-200 text-red-800 flex items-start gap-2.5">
              <AlertCircle className="w-4 h-4 text-red-600 shrink-0 mt-0.5" />
              <div className="flex-1">
                <span className="font-bold block">{isRtl ? 'خطأ في الاتصال بالخدمة:' : 'Error:'}</span>
                <span>{error}</span>
              </div>
            </div>
          )}

          {/* Mandatory Security Limitation Banner */}
          <div className="p-3.5 rounded-xl border border-amber-200 bg-amber-50/80 text-amber-900 text-xs flex items-start gap-3 shadow-2xs">
            <AlertTriangle className="w-5 h-5 text-amber-600 shrink-0 mt-0.5" />
            <div className="space-y-1">
              <p className="font-bold">
                {isRtl ? 'إشعار أمني وضوابط الفحص الفني للأدلة التدقيقية' : 'Security Notice & Technical Evidence Verification'}
              </p>
              <p className="text-[11px] text-amber-800 leading-relaxed">
                {isRtl 
                  ? 'تخضع كافة الأدلة التدقيقية المرفوعة لفحص البصمة التشفيرية (SHA-256)، والتحقق من البايتات السحرية، والفحص الهيكلي العميق لحزم OpenXML و PDF ضد الماكرو والبرمجيات التنفيذية والقنابل المضغوطة. يرجى العلم بأن النظام لا يتضمن فاحص فيروسات مدمج (Integrated Malware Scanner)، ولا يمثل الفحص الهيكلي حماية كاملة ضد البرمجيات الخبيثة؛ وتبقى حماية بيئة التشغيل مسؤولية حلول الحماية المعتمدة على مستوى أجهزة المستخدمين وشبكة الجامعة.'
                  : 'All uploaded evidence files undergo cryptographic SHA-256 hashing, magic-bytes verification, and deep OpenXML/PDF structural analysis against macros, embedded binaries, and zip bombs. Note that the system does not include an integrated malware scanner, and structural verification does not constitute complete malware protection. Endpoint and network protection remain required.'}
              </p>
            </div>
          </div>

          {/* Audit Lifecycle State Alert if outside EvidenceCollection */}
          {!isEvidenceCollection && (
            <div className="p-3 rounded-xl border border-blue-200 bg-blue-50/70 text-blue-900 text-xs flex items-center justify-between">
              <div className="flex items-center gap-2">
                <span className="w-2 h-2 rounded-full bg-blue-600" />
                <span className="font-bold">
                  {isRtl ? `حالة التدقيق الحالية: ${statusBadge.label}` : `Audit Status: ${statusBadge.label}`}
                </span>
                <span className="text-zu-text-muted">
                  {isRtl 
                    ? '— رفع الأدلة التدقيقية وتحديثها متاح لمدير الجودة حصرياً عند انتقال التدقيق لمرحلة "جمع الأدلة" (EvidenceCollection).' 
                    : '— Evidence uploading is exclusively permitted during the EvidenceCollection phase by the Quality Manager.'}
                </span>
              </div>
              <span className="font-mono text-[10px] bg-blue-100 text-blue-800 px-2 py-0.5 rounded font-semibold border border-blue-200">
                {audit.currentStatus}
              </span>
            </div>
          )}

          {/* 3. KPI Summary Cards */}
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
            {/* Card 1: Total Evidence Files */}
            <div className="bg-white p-3.5 rounded-xl border border-zu-border shadow-xs">
              <div className="flex items-center justify-between text-zu-text-muted mb-1.5">
                <span className="text-[11px] font-semibold">{isRtl ? 'إجمالي ملفات الأدلة' : 'Total Files'}</span>
                <FileText className="w-4 h-4 text-zu-primary" />
              </div>
              <div className="text-xl font-bold text-zu-text">
                {summary ? summary.totalEvidenceCount : (loading ? '—' : 0)}
              </div>
              <span className="text-[10px] text-zu-text-muted">
                {documents.length} {isRtl ? 'وثائق معرّفة' : 'documents defined'}
              </span>
            </div>

            {/* Card 2: Cumulative Size & Budget Bar */}
            <div className="bg-white p-3.5 rounded-xl border border-zu-border shadow-xs">
              <div className="flex items-center justify-between text-zu-text-muted mb-1.5">
                <span className="text-[11px] font-semibold">{isRtl ? 'الحجم التراكمي المستهلك' : 'Cumulative Size'}</span>
                <HardDrive className="w-4 h-4 text-amber-600" />
              </div>
              <div className="text-xl font-bold text-zu-text" dir="ltr">
                {(totalSizeBytes / (1024 * 1024)).toFixed(2)} MB
              </div>
              <div className="mt-1.5">
                <div className="w-full bg-slate-100 rounded-full h-1.5 overflow-hidden">
                  <div
                    className={`h-full ${cumulativePct > 90 ? 'bg-red-500' : cumulativePct > 70 ? 'bg-amber-500' : 'bg-zu-primary'}`}
                    style={{ width: `${cumulativePct}%` }}
                  />
                </div>
                <div className="flex justify-between text-[9px] text-zu-text-muted mt-0.5" dir="ltr">
                  <span>{cumulativePct.toFixed(1)}%</span>
                  <span>Max 250 MB</span>
                </div>
              </div>
            </div>

            {/* Card 3: Standard Requirement Mappings */}
            <div className="bg-white p-3.5 rounded-xl border border-zu-border shadow-xs">
              <div className="flex items-center justify-between text-zu-text-muted mb-1.5">
                <span className="text-[11px] font-semibold">{isRtl ? 'المتطلبات المربوطة' : 'Mapped Requirements'}</span>
                <Layers className="w-4 h-4 text-indigo-600" />
              </div>
              <div className="text-xl font-bold text-zu-text">
                {mappings.length}
              </div>
              <span className="text-[10px] text-zu-text-muted">
                {isRtl ? 'متطلبات معيار الأيزو' : 'ISO Standard requirements'}
              </span>
            </div>

            {/* Card 4: Sufficiency Evaluation Breakdown */}
            <div className="bg-white p-3.5 rounded-xl border border-zu-border shadow-xs flex flex-col justify-between">
              <div className="flex items-center justify-between text-zu-text-muted mb-1">
                <span className="text-[11px] font-semibold">{isRtl ? 'حالة كفاية الأدلة' : 'Sufficiency Status'}</span>
                <ShieldCheck className="w-4 h-4 text-status-success" />
              </div>
              <div className="grid grid-cols-4 gap-1 text-center pt-1">
                <div className="bg-emerald-50 text-emerald-800 p-1 rounded border border-emerald-200">
                  <span className="text-[10px] block font-semibold">{isRtl ? 'مستوفٍ' : 'Suff.'}</span>
                  <span className="font-bold text-xs">{sufficientCount}</span>
                </div>
                <div className="bg-amber-50 text-amber-800 p-1 rounded border border-amber-200">
                  <span className="text-[10px] block font-semibold">{isRtl ? 'جزئي' : 'Part.'}</span>
                  <span className="font-bold text-xs">{partialCount}</span>
                </div>
                <div className="bg-rose-50 text-rose-800 p-1 rounded border border-rose-200">
                  <span className="text-[10px] block font-semibold">{isRtl ? 'غير كافٍ' : 'Insuff.'}</span>
                  <span className="font-bold text-xs">{insufficientCount}</span>
                </div>
                <div className="bg-slate-50 text-slate-700 p-1 rounded border border-slate-200">
                  <span className="text-[10px] block font-semibold">{isRtl ? 'قيد التقييم' : 'Pending'}</span>
                  <span className="font-bold text-xs">{notEvaluatedCount}</span>
                </div>
              </div>
            </div>
          </div>

          {/* 4. Navigation Sub-Tabs */}
          <div className="border-b border-zu-border flex items-center justify-between">
            <div className="flex gap-2">
              <button
                onClick={() => setActiveTab('documents')}
                className={`px-4 py-2 text-xs font-semibold border-b-2 transition-colors flex items-center gap-1.5 ${
                  activeTab === 'documents'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <FileText className="w-3.5 h-3.5" />
                <span>{isRtl ? 'سجل وثائق الأدلة والإصدارات' : 'Documents & Versions Registry'}</span>
                <span className="text-[10px] bg-slate-100 text-slate-700 px-1.5 py-0.2 rounded-full font-bold">
                  {documents.length}
                </span>
              </button>

              <button
                onClick={() => setActiveTab('mappings')}
                className={`px-4 py-2 text-xs font-semibold border-b-2 transition-colors flex items-center gap-1.5 ${
                  activeTab === 'mappings'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <CheckSquare className="w-3.5 h-3.5" />
                <span>{isRtl ? 'مصفوفة المتطلبات وتقييم الكفاية' : 'Requirements Sufficiency Matrix'}</span>
                <span className="text-[10px] bg-indigo-50 text-indigo-700 px-1.5 py-0.2 rounded-full font-bold">
                  {mappings.length}
                </span>
              </button>
            </div>

            {/* Quick Action Buttons */}
            <div className="flex items-center gap-2 pb-1">
              <button
                onClick={loadEvidenceData}
                disabled={loading}
                className="p-1.5 rounded-lg border border-zu-border hover:bg-slate-100 text-zu-text-muted transition-colors"
                title={isRtl ? 'تحديث البيانات' : 'Refresh'}
              >
                <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
              </button>

              {/* Create Document Container: Quality Manager in V1 */}
              {isQualityManager && (
                <button
                  onClick={() => setCreateDocModalOpen(true)}
                  className="flex items-center gap-1 px-3 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-zu-subtle text-zu-text text-xs font-semibold transition-colors shadow-2xs"
                >
                  <FilePlus className="w-3.5 h-3.5 text-zu-primary" />
                  <span>{isRtl ? 'تعريف وثيقة' : 'Define Document'}</span>
                </button>
              )}

              {/* Upload Evidence Version: ONLY for Quality Manager and ONLY during EvidenceCollection */}
              {isQualityManager && (
                <button
                  onClick={() => openUploadForDocument()}
                  disabled={!isEvidenceCollection || documents.length === 0}
                  className={`flex items-center gap-1 px-3 py-1.5 rounded-lg text-xs font-semibold transition-colors shadow-2xs ${
                    isEvidenceCollection && documents.length > 0
                      ? 'bg-amber-600 hover:bg-amber-700 text-white'
                      : 'bg-slate-100 text-slate-400 border border-slate-200 cursor-not-allowed'
                  }`}
                  title={
                    !isEvidenceCollection
                      ? (isRtl ? 'مرحلة جمع الأدلة غير نشطة' : 'EvidenceCollection phase not active')
                      : (isRtl ? 'رفع نسخة دليل جديدة' : 'Upload Evidence Version')
                  }
                >
                  <Upload className="w-3.5 h-3.5" />
                  <span>{isRtl ? 'رفع نسخة دليل' : 'Upload Version'}</span>
                </button>
              )}
            </div>
          </div>

          {/* 5. Tab Content 1: Documents & Versions Registry */}
          {activeTab === 'documents' && (
            <div className="space-y-3">
              {loading ? (
                <div className="p-12 text-center bg-zu-subtle/40 rounded-xl border border-zu-border">
                  <RefreshCw className="w-6 h-6 text-zu-primary animate-spin mx-auto mb-2" />
                  <p className="text-xs text-zu-text-muted">{isRtl ? 'جاري استرجاع سجل الأدلة...' : 'Loading evidence records...'}</p>
                </div>
              ) : documents.length === 0 ? (
                <div className="p-10 text-center bg-white rounded-xl border border-dashed border-zu-border">
                  <FolderArchive className="w-10 h-10 text-zu-text-muted mx-auto mb-2" />
                  <h4 className="text-sm font-bold text-zu-text mb-1">
                    {isRtl ? 'لا توجد وثائق أدلة مسجلة لهذه الوحدة حتى الآن' : 'No evidence documents registered yet'}
                  </h4>
                  <p className="text-xs text-zu-text-muted max-w-md mx-auto mb-3">
                    {isRtl
                      ? 'يمكن لمدير الجودة تعريف وثائق الأدلة ورفع ملفات النسخ المعتمدة في الإصدار الأول.'
                      : 'The Quality Manager can define evidence documents and upload versions in V1.'}
                  </p>
                  {isQualityManager && (
                    <button
                      onClick={() => setCreateDocModalOpen(true)}
                      className="inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors"
                    >
                      <FilePlus className="w-3.5 h-3.5" />
                      <span>{isRtl ? 'تعريف أول وثيقة الآن' : 'Define First Document'}</span>
                    </button>
                  )}
                </div>
              ) : (
                <div className="bg-white rounded-xl border border-zu-border shadow-xs overflow-hidden">
                  <div className="overflow-x-auto">
                    <table className="w-full text-xs text-right border-collapse">
                      <thead>
                        <tr className="bg-zu-subtle border-b border-zu-border text-zu-text-muted">
                          <th className="p-3 font-semibold">{isRtl ? 'رمز الوثيقة' : 'Code'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'عنوان الوثيقة' : 'Title'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'التصنيف' : 'Category'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'أحدث إصدار' : 'Version'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'تاريخ الإنشاء' : 'Created'}</th>
                          <th className="p-3 font-semibold text-center">{isRtl ? 'الإجراءات' : 'Actions'}</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-zu-border">
                        {documents.map(d => (
                          <tr key={d.id} className="hover:bg-zu-subtle/40 transition-colors">
                            <td className="p-3 font-mono text-[11px] font-bold text-zu-primary" dir="ltr">
                              {d.documentCode}
                            </td>
                            <td className="p-3 font-semibold text-zu-text">
                              {d.title}
                            </td>
                            <td className="p-3">
                              <span className="px-2 py-0.5 rounded text-[10px] font-medium bg-slate-100 text-slate-700">
                                {d.category}
                              </span>
                            </td>
                            <td className="p-3">
                              <span className="font-mono text-[10px] font-bold px-2 py-0.5 rounded bg-blue-50 text-blue-800 border border-blue-200" dir="ltr">
                                v{d.latestVersionNumber} ({d.totalVersionsCount} {isRtl ? 'نسخ' : 'revs'})
                              </span>
                            </td>
                            <td className="p-3 text-zu-text-muted text-[11px]">
                              {new Date(d.createdAtUtc).toLocaleDateString(isRtl ? 'ar-JO' : 'en-US')}
                            </td>
                            <td className="p-3 text-center">
                              <div className="flex items-center justify-center gap-1.5">
                                {/* Upload button for this specific document */}
                                {isQualityManager && isEvidenceCollection && (
                                  <button
                                    onClick={() => openUploadForDocument(d.id)}
                                    className="px-2.5 py-1 rounded-lg border border-amber-300 bg-amber-50 hover:bg-amber-100 text-amber-800 text-[11px] font-semibold transition-colors flex items-center gap-1"
                                    title={isRtl ? 'رفع إصدار جديد لهذه الوثيقة' : 'Upload new version'}
                                  >
                                    <Upload className="w-3 h-3 text-amber-600" />
                                    <span>{isRtl ? 'رفع إصدار' : 'Upload'}</span>
                                  </button>
                                )}
                              </div>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </div>
              )}

              {lifecycleNotice && (
                <div className="p-3 rounded-lg bg-emerald-50 border border-emerald-200 text-emerald-800 text-xs">
                  {lifecycleNotice}
                </div>
              )}

              {/* Uploaded Versions & Security Scan / SHA-256 / Map / Supersede / Revoke */}
              {versions.length > 0 && (
                <div className="bg-white rounded-xl border border-zu-border shadow-xs overflow-hidden">
                  <div className="px-4 py-2.5 bg-zu-subtle border-b border-zu-border text-xs font-bold text-zu-text flex items-center justify-between">
                    <span>{isRtl ? 'النسخ المرفوعة لهذه العملية (SHA-256 وحالة الفحص الأمني)' : 'Uploaded Evidence Versions (SHA-256 & Security Scan)'}</span>
                    <span className="font-mono text-[11px]">{versions.length}</span>
                  </div>
                  <div className="overflow-x-auto">
                    <table className="w-full text-xs text-right border-collapse">
                      <thead>
                        <tr className="bg-slate-50 border-b border-zu-border text-zu-text-muted">
                          <th className="p-2.5 font-semibold">{isRtl ? 'الوثيقة / النسخة' : 'Doc / Ver'}</th>
                          <th className="p-2.5 font-semibold">{isRtl ? 'الملف و SHA-256' : 'File & SHA-256'}</th>
                          <th className="p-2.5 font-semibold">{isRtl ? 'الفحص الأمني والدورة' : 'Scan & Lifecycle'}</th>
                          <th className="p-2.5 font-semibold text-center">{isRtl ? 'الإجراءات' : 'Actions'}</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-zu-border">
                        {versions.map(v => {
                          const canSupersede =
                            isQualityManager &&
                            v.lifecycleStatus === 'Active' &&
                            versions.some(other => other.evidenceDocumentId === v.evidenceDocumentId && other.id !== v.id && other.lifecycleStatus === 'Active');
                          return (
                            <tr key={v.id} className="hover:bg-zu-subtle/30">
                              <td className="p-2.5">
                                <span className="font-mono font-bold text-zu-primary block" dir="ltr">
                                  {v.documentCode} v{v.versionNumber}
                                </span>
                                <span className="text-[11px] text-zu-text">{v.documentTitle}</span>
                              </td>
                              <td className="p-2.5 max-w-[230px]">
                                <span className="font-mono text-[11px] block truncate" dir="ltr" title={v.originalFileName}>
                                  {v.originalFileName}
                                </span>
                                <span className="font-mono text-[10px] text-zu-text-muted block truncate" dir="ltr" title={v.sha256Hash}>
                                  SHA256: {v.sha256Hash.slice(0, 18)}...
                                </span>
                              </td>
                              <td className="p-2.5 space-y-1">
                                <span
                                  className={`inline-block px-2 py-0.5 rounded-full text-[10px] font-bold border ${
                                    v.fileSecurityScanStatus === 'Passed'
                                      ? 'bg-emerald-50 text-emerald-800 border-emerald-200'
                                      : v.fileSecurityScanStatus === 'PendingScan'
                                      ? 'bg-amber-50 text-amber-800 border-amber-200'
                                      : 'bg-rose-50 text-rose-800 border-rose-200'
                                  }`}
                                >
                                  {v.fileSecurityScanStatus}
                                </span>
                                <span className="block text-[10px] font-semibold text-zu-text-muted" dir="ltr">
                                  {v.lifecycleStatus} · {v.technicalValidationStatus}
                                </span>
                              </td>
                              <td className="p-2.5 text-center">
                                <div className="flex flex-wrap items-center justify-center gap-1">
                                  <button
                                    type="button"
                                    onClick={() => handleDownload(v.id, v.originalFileName)}
                                    disabled={downloadingId === v.id}
                                    className="px-2 py-1 rounded border border-zu-border hover:bg-slate-100 text-[10px] font-semibold flex items-center gap-1"
                                  >
                                    <Download className="w-3 h-3" />
                                    <span>{isRtl ? 'تنزيل' : 'Download'}</span>
                                  </button>
                                  {isQualityManager && v.lifecycleStatus === 'Active' && catalogRequirements.length > 0 && (
                                    <button
                                      type="button"
                                      onClick={() => {
                                        setMapModalVersion(v);
                                        if (!mapReqId && catalogRequirements.length > 0) {
                                          setMapReqId(catalogRequirements[0].requirementId);
                                        }
                                      }}
                                      className="px-2 py-1 rounded border border-indigo-300 bg-indigo-50 text-indigo-800 hover:bg-indigo-100 text-[10px] font-semibold flex items-center gap-1"
                                    >
                                      <Link2 className="w-3 h-3" />
                                      <span>{isRtl ? 'ربط بمتطلب' : 'Map'}</span>
                                    </button>
                                  )}
                                  {canSupersede && (
                                    <button
                                      type="button"
                                      onClick={() => {
                                        const candidate = versions.find(
                                          other => other.evidenceDocumentId === v.evidenceDocumentId && other.id !== v.id && other.lifecycleStatus === 'Active'
                                        );
                                        setSupersedeOldVersion(v);
                                        setSupersedeNewVersionId(candidate?.id || '');
                                        setSupersedeReason('');
                                      }}
                                      className="px-2 py-1 rounded border border-amber-300 bg-amber-50 text-amber-800 hover:bg-amber-100 text-[10px] font-semibold flex items-center gap-1"
                                    >
                                      <ArrowRightLeft className="w-3 h-3" />
                                      <span>{isRtl ? 'استبدال' : 'Supersede'}</span>
                                    </button>
                                  )}
                                  {isQualityManager && v.lifecycleStatus === 'Active' && (
                                    <button
                                      type="button"
                                      onClick={() => {
                                        setRevokeTargetVersion(v);
                                        setRevokeReason('');
                                      }}
                                      className="px-2 py-1 rounded border border-rose-300 bg-rose-50 text-rose-800 hover:bg-rose-100 text-[10px] font-semibold flex items-center gap-1"
                                    >
                                      <Ban className="w-3 h-3" />
                                      <span>{isRtl ? 'إلغاء' : 'Revoke'}</span>
                                    </button>
                                  )}
                                </div>
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                </div>
              )}
            </div>
          )}

          {/* 6. Tab Content 2: Requirement Mappings & Sufficiency Matrix */}
          {activeTab === 'mappings' && (
            <div className="space-y-3">
              {loading ? (
                <div className="p-12 text-center bg-zu-subtle/40 rounded-xl border border-zu-border">
                  <RefreshCw className="w-6 h-6 text-zu-primary animate-spin mx-auto mb-2" />
                  <p className="text-xs text-zu-text-muted">{isRtl ? 'جاري استرجاع مصفوفة المتطلبات...' : 'Loading mappings...'}</p>
                </div>
              ) : mappings.length === 0 ? (
                <div className="p-10 text-center bg-white rounded-xl border border-dashed border-zu-border">
                  <Layers className="w-10 h-10 text-zu-text-muted mx-auto mb-2" />
                  <h4 className="text-sm font-bold text-zu-text mb-1">
                    {isRtl ? 'لم يتم ربط أدلة تدقيقية بمتطلبات المعيار بعد' : 'No requirements mapped yet'}
                  </h4>
                  <p className="text-xs text-zu-text-muted max-w-md mx-auto">
                    {isRtl
                      ? 'يتم ربط إصدارات الأدلة بمتطلبات المعيار المرجعي، ويقوم مدير الجودة بتقييم كفايتها الفنية في الإصدار الأول.'
                      : 'Evidence versions are mapped to ISO requirements and evaluated by the Quality Manager in V1.'}
                  </p>
                </div>
              ) : (
                <div className="bg-white rounded-xl border border-zu-border shadow-xs overflow-hidden">
                  <div className="overflow-x-auto">
                    <table className="w-full text-xs text-right border-collapse">
                      <thead>
                        <tr className="bg-zu-subtle border-b border-zu-border text-zu-text-muted">
                          <th className="p-3 font-semibold">{isRtl ? 'المتطلب التدقيقي' : 'Requirement'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'وثيقة الدليل والإصدار' : 'Evidence Document'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'الملف والحجم' : 'File'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'قرار الكفاية الفني' : 'Sufficiency'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'المدقق المراجع والملاحظات' : 'Reviewer & Comments'}</th>
                          <th className="p-3 font-semibold text-center">{isRtl ? 'الإجراءات' : 'Actions'}</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-zu-border">
                        {mappings.map(m => {
                          const isSufficient = m.sufficiencyStatus === 'Sufficient';
                          const isPartial = m.sufficiencyStatus === 'PartiallySufficient';
                          const isInsuff = m.sufficiencyStatus === 'Insufficient';

                          return (
                            <tr key={m.id} className="hover:bg-zu-subtle/40 transition-colors">
                              {/* 1. Requirement */}
                              <td className="p-3 max-w-[180px]">
                                <span className="font-mono text-[11px] font-bold text-zu-primary block" dir="ltr">
                                  {m.requirementCode}
                                </span>
                                <span className="text-[11px] text-zu-text line-clamp-2 mt-0.5">
                                  {m.requirementDescriptionAr}
                                </span>
                              </td>

                              {/* 2. Document & Version */}
                              <td className="p-3">
                                <span className="font-semibold text-zu-text block">
                                  {m.documentTitle}
                                </span>
                                <span className="font-mono text-[10px] text-zu-text-muted" dir="ltr">
                                  {m.documentCode} (v{m.versionNumber})
                                </span>
                              </td>

                              {/* 3. File & Size */}
                              <td className="p-3">
                                <span className="font-mono text-[11px] text-zu-text font-medium block truncate max-w-[140px]" dir="ltr" title={m.originalFileName}>
                                  {m.originalFileName}
                                </span>
                                <span className="text-[10px] text-zu-text-muted font-mono" dir="ltr">
                                  {(m.fileSizeBytes / (1024 * 1024)).toFixed(2)} MB
                                </span>
                              </td>

                              {/* 4. Sufficiency & Option B Security Scan Status Badge */}
                              <td className="p-3 space-y-1">
                                <span
                                  className={`px-2.5 py-1 rounded-full text-[10px] font-semibold border inline-block ${
                                    isSufficient
                                      ? 'bg-emerald-50 text-emerald-800 border-emerald-200'
                                      : isPartial
                                      ? 'bg-amber-50 text-amber-800 border-amber-200'
                                      : isInsuff
                                      ? 'bg-rose-50 text-rose-800 border-rose-200'
                                      : 'bg-slate-100 text-slate-700 border-slate-200'
                                  }`}
                                >
                                  {isSufficient
                                    ? (isRtl ? 'مستوفٍ / كافٍ' : 'Sufficient')
                                    : isPartial
                                    ? (isRtl ? 'مستوفٍ جزئياً' : 'Partially Sufficient')
                                    : isInsuff
                                    ? (isRtl ? 'غير مستوفٍ' : 'Insufficient')
                                    : (isRtl ? 'قيد التقييم' : 'Not Evaluated')}
                                </span>
                                {m.isActive === false || (Boolean(m.mappingOperationalStatus) && m.mappingOperationalStatus !== 'Active') ? (
                                  <span
                                    className={`block w-fit px-2 py-0.5 rounded text-[9px] font-semibold border ${
                                      m.mappingOperationalStatus === 'PendingScan'
                                        ? 'bg-amber-50 text-amber-900 border-amber-300'
                                        : 'bg-rose-50 text-rose-800 border-rose-200'
                                    }`}
                                  >
                                    {m.mappingOperationalStatus === 'PendingScan'
                                      ? (isRtl ? 'بانتظار الفحص الأمني (PendingScan)' : 'Awaiting Security Scan')
                                      : m.mappingOperationalStatus}
                                  </span>
                                ) : null}
                              </td>

                              {/* 5. Reviewer & Comments */}
                              <td className="p-3 max-w-[200px]">
                                {m.reviewedByNameAr ? (
                                  <div>
                                    <span className="font-medium text-zu-text block text-[11px]">
                                      {m.reviewedByNameAr}
                                    </span>
                                    {m.auditorComments && (
                                      <p className="text-[10px] text-zu-text-muted italic line-clamp-2 mt-0.5">
                                        "{m.auditorComments}"
                                      </p>
                                    )}
                                  </div>
                                ) : (
                                  <span className="text-zu-text-muted/60 italic text-[11px]">
                                    {isRtl ? 'بانتظار تقييم المدقق' : 'Awaiting review'}
                                  </span>
                                )}
                              </td>

                              {/* 6. Actions */}
                              <td className="p-3 text-center">
                                <div className="flex items-center justify-center gap-1.5">
                                  {/* Download Stream */}
                                  <button
                                    onClick={() => handleDownload(m.evidenceVersionId, m.originalFileName)}
                                    disabled={downloadingId === m.evidenceVersionId}
                                    className="p-1.5 rounded-lg border border-zu-border hover:bg-slate-100 text-zu-text transition-colors shadow-2xs"
                                    title={isRtl ? 'تنزيل ملف الدليل' : 'Download file'}
                                  >
                                    <Download className={`w-3.5 h-3.5 ${downloadingId === m.evidenceVersionId ? 'animate-bounce' : ''}`} />
                                  </button>

                                  {/* Evaluate Sufficiency Action: EXCLUSIVE TO QUALITY MANAGER & REQUIRES ACTIVE PASSED SCAN IN V1 */}
                                  {isQualityManager ? (
                                    (() => {
                                      const isScanBlocked = m.isActive === false || (Boolean(m.mappingOperationalStatus) && m.mappingOperationalStatus !== 'Active');
                                      return (
                                        <button
                                          onClick={() => openEvaluationForMapping(m)}
                                          disabled={isScanBlocked}
                                          className="px-2.5 py-1 rounded-lg border border-indigo-300 bg-indigo-50 hover:bg-indigo-100 text-indigo-800 text-[11px] font-semibold transition-colors flex items-center gap-1 shadow-2xs disabled:opacity-50 disabled:cursor-not-allowed"
                                          title={
                                            isScanBlocked
                                              ? (isRtl ? 'التقييم معطل حتى اجتياز الفحص الأمني (Passed)' : 'Disabled until security scan passes')
                                              : (isRtl ? 'تقييم كفاية الدليل' : 'Evaluate Sufficiency')
                                          }
                                        >
                                          <CheckSquare className="w-3.5 h-3.5 text-indigo-600" />
                                          <span>{isRtl ? 'تقييم الكفاية' : 'Evaluate'}</span>
                                        </button>
                                      );
                                    })()
                                  ) : (
                                    <span
                                      className="text-[10px] text-slate-500 bg-slate-50 px-2 py-0.5 rounded border border-slate-200 italic"
                                      title={isRtl ? 'مشاهدة فقط - تقييم الكفاية محصور بمدير الجودة في V1' : 'Observer Only - Sufficiency evaluation restricted to Quality Manager in V1'}
                                    >
                                      {isRtl ? 'مشاهدة فقط' : 'Observer Only'}
                                    </span>
                                  )}
                                </div>
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                </div>
              )}
            </div>
          )}
        </div>

        {/* 3. Modal Footer */}
        <div className="p-4 border-t border-zu-border bg-zu-subtle/50 flex items-center justify-between text-xs">
          <div className="flex items-center gap-2 text-zu-text-muted">
            <span>{isRtl ? 'معرف التدقيق:' : 'Audit ID:'}</span>
            <span className="font-mono text-[11px] bg-white px-2 py-0.5 rounded border border-slate-200 select-all" dir="ltr">
              {audit.id}
            </span>
            <button
              onClick={handleCopyId}
              className="p-1 rounded hover:bg-slate-200 text-zu-text-muted transition-colors"
              title={isRtl ? 'نسخ المعرف' : 'Copy ID'}
            >
              {copiedAuditId ? <Check className="w-3.5 h-3.5 text-status-success" /> : <Copy className="w-3.5 h-3.5" />}
            </button>
          </div>

          <button
            onClick={onClose}
            className="px-4 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-slate-100 text-zu-text font-semibold transition-colors shadow-2xs"
          >
            {isRtl ? 'إغلاق الساحة' : 'Close Workspace'}
          </button>
        </div>
      </div>

      {/* Sub-Modals */}
      <CreateEvidenceDocumentModal
        isOpen={createDocModalOpen}
        onClose={() => setCreateDocModalOpen(false)}
        onSuccess={handleDocumentCreated}
        organizationalUnitId={audit.organizationalUnitId}
        organizationalUnitName={isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn}
        isRtl={isRtl}
      />

      <UploadEvidenceModal
        isOpen={uploadModalOpen}
        onClose={() => setUploadModalOpen(false)}
        onSuccess={handleVersionUploaded}
        auditId={audit.id}
        documents={documents}
        initialDocumentId={selectedDocIdForUpload}
        requirements={catalogRequirements}
        isRtl={isRtl}
      />

      {/* Map Existing Version to Requirement Modal */}
      {mapModalVersion && (
        <div className="fixed inset-0 z-[60] bg-slate-900/50 flex items-center justify-center p-4">
          <form onSubmit={handleConfirmMapVersion} className="bg-white rounded-xl border border-zu-border shadow-xl w-full max-w-md p-5 space-y-3 text-xs">
            <h4 className="font-bold text-sm text-zu-text">
              {isRtl ? 'ربط نسخة الدليل بمتطلب الأيزو' : 'Map Evidence Version to ISO Requirement'}
            </h4>
            <p className="text-zu-text-muted font-mono" dir="ltr">
              {mapModalVersion.documentCode} v{mapModalVersion.versionNumber} — {mapModalVersion.originalFileName}
            </p>
            <div>
              <label className="block font-semibold mb-1">{isRtl ? 'متطلب المعيار *' : 'ISO Requirement *'}</label>
              <select
                value={mapReqId}
                onChange={e => setMapReqId(e.target.value)}
                required
                className="w-full p-2 rounded-lg border border-zu-border bg-white"
              >
                {catalogRequirements.map(r => (
                  <option key={r.requirementId} value={r.requirementId}>
                    {r.requirementCode} — {isRtl ? r.descriptionAr : r.descriptionEn}
                  </option>
                ))}
              </select>
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setMapModalVersion(null)} className="px-3 py-1.5 rounded-lg border border-zu-border">
                {isRtl ? 'إلغاء' : 'Cancel'}
              </button>
              <button type="submit" disabled={mapSubmitting} className="px-3 py-1.5 rounded-lg bg-zu-primary text-white font-bold disabled:opacity-50">
                {mapSubmitting ? (isRtl ? 'جاري الربط...' : 'Mapping...') : (isRtl ? 'تأكيد الربط' : 'Confirm Map')}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Supersede Version Modal */}
      {supersedeOldVersion && (
        <div className="fixed inset-0 z-[60] bg-slate-900/50 flex items-center justify-center p-4">
          <form onSubmit={handleConfirmSupersede} className="bg-white rounded-xl border border-zu-border shadow-xl w-full max-w-md p-5 space-y-3 text-xs">
            <h4 className="font-bold text-sm text-zu-text">
              {isRtl ? 'استبدال نسخة دليل بنسخة أحدث' : 'Supersede Evidence Version'}
            </h4>
            <div>
              <label className="block font-semibold mb-1">{isRtl ? 'النسخة البديلة *' : 'Replacement Active Version *'}</label>
              <select
                value={supersedeNewVersionId}
                onChange={e => setSupersedeNewVersionId(e.target.value)}
                required
                className="w-full p-2 rounded-lg border border-zu-border bg-white"
              >
                {versions
                  .filter(o => o.evidenceDocumentId === supersedeOldVersion.evidenceDocumentId && o.id !== supersedeOldVersion.id && o.lifecycleStatus === 'Active')
                  .map(o => (
                    <option key={o.id} value={o.id}>
                      {o.documentCode} v{o.versionNumber} ({o.originalFileName})
                    </option>
                  ))}
              </select>
            </div>
            <div>
              <label className="block font-semibold mb-1">{isRtl ? 'مبرر الاستبدال *' : 'Reason *'}</label>
              <textarea
                rows={2}
                required
                value={supersedeReason}
                onChange={e => setSupersedeReason(e.target.value)}
                className="w-full p-2 rounded-lg border border-zu-border"
              />
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setSupersedeOldVersion(null)} className="px-3 py-1.5 rounded-lg border border-zu-border">
                {isRtl ? 'إلغاء' : 'Cancel'}
              </button>
              <button type="submit" disabled={supersedeSubmitting} className="px-3 py-1.5 rounded-lg bg-amber-600 text-white font-bold disabled:opacity-50">
                {supersedeSubmitting ? (isRtl ? 'جاري الاستبدال...' : 'Superseding...') : (isRtl ? 'تأكيد الاستبدال' : 'Confirm Supersede')}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Revoke Version Modal */}
      {revokeTargetVersion && (
        <div className="fixed inset-0 z-[60] bg-slate-900/50 flex items-center justify-center p-4">
          <form onSubmit={handleConfirmRevoke} className="bg-white rounded-xl border border-zu-border shadow-xl w-full max-w-md p-5 space-y-3 text-xs">
            <h4 className="font-bold text-sm text-rose-700">
              {isRtl ? 'إلغاء نسخة الدليل (Revoke)' : 'Revoke Evidence Version'}
            </h4>
            <p className="text-zu-text-muted font-mono" dir="ltr">
              {revokeTargetVersion.documentCode} v{revokeTargetVersion.versionNumber}
            </p>
            <div>
              <label className="block font-semibold mb-1">{isRtl ? 'سبب الإلغاء *' : 'Revocation Reason *'}</label>
              <textarea
                rows={2}
                required
                value={revokeReason}
                onChange={e => setRevokeReason(e.target.value)}
                className="w-full p-2 rounded-lg border border-zu-border"
              />
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setRevokeTargetVersion(null)} className="px-3 py-1.5 rounded-lg border border-zu-border">
                {isRtl ? 'إلغاء' : 'Cancel'}
              </button>
              <button type="submit" disabled={revokeSubmitting} className="px-3 py-1.5 rounded-lg bg-rose-600 text-white font-bold disabled:opacity-50">
                {revokeSubmitting ? (isRtl ? 'جاري الإلغاء...' : 'Revoking...') : (isRtl ? 'تأكيد الإلغاء' : 'Confirm Revoke')}
              </button>
            </div>
          </form>
        </div>
      )}

      <EvaluateSufficiencyModal
        isOpen={evaluateModalOpen}
        onClose={() => setEvaluateModalOpen(false)}
        onSuccess={handleSufficiencyEvaluated}
        mapping={selectedMappingForEval}
        isRtl={isRtl}
      />
    </div>
  );
};
