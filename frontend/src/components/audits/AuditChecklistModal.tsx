import React, { useEffect, useMemo, useState } from 'react';
import { isOperationalEntityUnit } from '../../entities/entityExperiences';
import {
  X,
  ClipboardCheck,
  RefreshCw,
  AlertTriangle,
  CheckCircle2,
  ShieldAlert,
  Archive,
  ChevronDown,
  ChevronUp,
  Search,
  FolderArchive
} from 'lucide-react';
import type {
  AuditAuthorizationGateEventDto,
  AuditChecklistWorkspaceDto,
  AuditItem,
  CreateChecklistQuestionFindingRequest,
  EvidenceVersionDto,
  LinkChecklistEvidenceRequest,
  UpdateChecklistEvidenceObservationRequest,
  UpdateChecklistQuestionAssessmentRequest
} from '../../types/api';
import {
  createChecklistQuestionFinding,
  fetchAuditAuthorizationGateHistory,
  fetchAuditChecklistWorkspace,
  fetchAuditEvidenceVersions,
  linkChecklistEvidenceVersion,
  unlinkChecklistEvidenceVersion,
  updateAuditAuthorizationGate,
  updateChecklistEvidenceObservation,
  updateChecklistQuestionAssessment
} from '../../services/api';
import { ChecklistQuestionCard } from './ChecklistQuestionCard';
import { ChecklistEvidenceSlotCard } from './ChecklistEvidenceSlotCard';

export interface AuditChecklistModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  isRtl: boolean;
  isQualityManager: boolean;
  onOpenEvidenceWorkspace?: (audit: AuditItem) => void;
  onUpdated?: () => Promise<void> | void;
}

type ChecklistFilterMode = 'all' | 'Shared' | 'UnitSpecific' | 'NotAssessed' | 'مطابق' | 'غير مطابق';

export const AuditChecklistModal: React.FC<AuditChecklistModalProps> = ({
  isOpen,
  onClose,
  audit,
  isRtl,
  isQualityManager,
  onOpenEvidenceWorkspace,
  onUpdated
}) => {
  const [workspace, setWorkspace] = useState<AuditChecklistWorkspaceDto | null>(null);
  const [auditVersions, setAuditVersions] = useState<EvidenceVersionDto[]>([]);
  const [loading, setLoading] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [filterMode, setFilterMode] = useState<ChecklistFilterMode>('all');
  const [searchTerm, setSearchTerm] = useState<string>('');
  const [expandedDomains, setExpandedDomains] = useState<Record<string, boolean>>({});
  const [showHistorical, setShowHistorical] = useState<boolean>(false);

  // Authorization Gate & Provenance controls
  const [authStatus, setAuthStatus] = useState<string>('PendingCurrentAuthorization');
  const [authProgrammeRef, setAuthProgrammeRef] = useState<string>('');
  const [authCycleLabel, setAuthCycleLabel] = useState<string>('');
  const [authIssuingAuthority, setAuthIssuingAuthority] = useState<string>('');
  const [authDocumentTitle, setAuthDocumentTitle] = useState<string>('');
  const [authIssueDate, setAuthIssueDate] = useState<string>('');
  const [authUnitCode, setAuthUnitCode] = useState<string>('HEALTH_CENTER');
  const [authSourceDocumentId, setAuthSourceDocumentId] = useState<string>('');
  const [authSourceDocumentSha256, setAuthSourceDocumentSha256] = useState<string>('');
  const [authQmAttested, setAuthQmAttested] = useState<boolean>(false);
  const [authAttestationStatement, setAuthAttestationStatement] = useState<string>('');
  const [authChangeReason, setAuthChangeReason] = useState<string>('');
  const [authNotes, setAuthNotes] = useState<string>('');
  const [gateHistory, setGateHistory] = useState<AuditAuthorizationGateEventDto[]>([]);
  const [showGateHistory, setShowGateHistory] = useState<boolean>(false);
  const [savingGate, setSavingGate] = useState<boolean>(false);

  const loadWorkspace = async () => {
    if (!audit) return;
    setLoading(true);
    setError(null);
    try {
      const historyPromise = typeof fetchAuditAuthorizationGateHistory === 'function'
        ? fetchAuditAuthorizationGateHistory(audit.id).catch(() => [])
        : Promise.resolve([]);
      const [ws, versions, history] = await Promise.all([
        fetchAuditChecklistWorkspace(audit.id),
        fetchAuditEvidenceVersions(audit.id).catch(() => []),
        historyPromise
      ]);
      setWorkspace(ws);
      setAuditVersions(versions);
      setGateHistory(history);
      setAuthStatus(ws.authorizationGate.authorizationStatus || 'PendingCurrentAuthorization');
      setAuthProgrammeRef(ws.authorizationGate.programmeReferenceCode || '');
      setAuthCycleLabel(ws.authorizationGate.cycleLabel || '');
      setAuthIssuingAuthority(ws.authorizationGate.issuingAuthority || '');
      setAuthDocumentTitle(ws.authorizationGate.documentTitle || '');
      setAuthIssueDate(ws.authorizationGate.issueDate ? String(ws.authorizationGate.issueDate).slice(0, 10) : '');
      setAuthUnitCode(ws.authorizationGate.applicableUnitCode || ws.unitCode || 'HEALTH_CENTER');
      setAuthSourceDocumentId(ws.authorizationGate.sourceDocumentId || '');
      setAuthSourceDocumentSha256(ws.authorizationGate.sourceDocumentSha256 || '');
      setAuthQmAttested(
        ws.authorizationGate.provenanceStatus === 'QmAttestedWithSupportingDocument'
      );
      setAuthAttestationStatement(ws.authorizationGate.attestationStatement || '');
      setAuthNotes(ws.authorizationGate.notes || '');
      setExpandedDomains(prev => {
        if (Object.keys(prev).length > 0) return prev;
        const init: Record<string, boolean> = {};
        ws.domains.forEach((d, idx) => {
          init[d.domainCode] = idx < 2 || d.domainScope === 'UnitSpecific';
        });
        return init;
      });
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحميل قائمة التحقق المؤسسية.' : 'Failed to load official checklist.'));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isOpen && audit) {
      setNotice(null);
      void loadWorkspace();
    }
  }, [isOpen, audit?.id]);

  const filteredDomains = useMemo(() => {
    if (!workspace) return [];
    const q = searchTerm.trim().toLowerCase();
    return workspace.domains
      .filter(d => {
        if (filterMode === 'Shared' && d.domainScope !== 'Shared') return false;
        if (filterMode === 'UnitSpecific' && d.domainScope !== 'UnitSpecific') return false;
        return true;
      })
      .map(d => {
        const filteredQuestions = d.questions.filter(qu => {
          if (filterMode === 'NotAssessed' || filterMode === 'مطابق' || filterMode === 'غير مطابق') {
            if (qu.assessmentStatus !== filterMode) return false;
          }
          if (!q) return true;
          return (
            qu.questionCode.toLowerCase().includes(q) ||
            qu.questionTextAr.toLowerCase().includes(q) ||
            qu.questionTextEn.toLowerCase().includes(q) ||
            d.domainCode.toLowerCase().includes(q) ||
            d.titleAr.toLowerCase().includes(q)
          );
        });
        return { ...d, questions: filteredQuestions };
      })
      .filter(d => {
        if (filterMode === 'NotAssessed' || filterMode === 'مطابق' || filterMode === 'غير مطابق' || q) {
          return d.questions.length > 0;
        }
        return true;
      });
  }, [workspace, filterMode, searchTerm]);

  if (!isOpen || !audit) return null;

  const isHealthCenter = isOperationalEntityUnit(audit.organizationalUnitCode);
  const canMutate = isQualityManager && isHealthCenter && audit.currentStatus !== 'Closed';
  const activeCycle = workspace?.authorizationGate.activeAcademicCycle || '2026/2027';
  const hasHistoricalTop0365Conflict =
    authProgrammeRef.toUpperCase().includes('TOP-0365') ||
    authCycleLabel.includes('2025/2026') ||
    authCycleLabel.includes('2025-2026') ||
    authCycleLabel.includes('2024/2025');

  const handleSaveAssessment = async (questionId: string, req: UpdateChecklistQuestionAssessmentRequest) => {
    await updateChecklistQuestionAssessment(audit.id, questionId, req);
    setNotice(isRtl ? 'تم حفظ تقييم السؤال المؤسسي.' : 'Question assessment saved.');
    await loadWorkspace();
    if (onUpdated) await onUpdated();
  };

  const handleCreateFinding = async (questionId: string, req: CreateChecklistQuestionFindingRequest) => {
    await createChecklistQuestionFinding(audit.id, questionId, req);
    setNotice(isRtl ? 'تم تسجيل الملاحظة وربطها بالسؤال في قائمة التحقق.' : 'Finding logged and linked to checklist question.');
    await loadWorkspace();
    if (onUpdated) await onUpdated();
  };

  const handleSaveSlot = async (itemId: string, req: UpdateChecklistEvidenceObservationRequest) => {
    await updateChecklistEvidenceObservation(audit.id, itemId, req);
    setNotice(isRtl ? 'تم حفظ حالة الدليل المطلوب.' : 'Evidence slot state saved.');
    await loadWorkspace();
  };

  const handleLinkEvidence = async (itemId: string, req: LinkChecklistEvidenceRequest) => {
    await linkChecklistEvidenceVersion(audit.id, itemId, req);
    setNotice(isRtl ? 'تم ربط نسخة الدليل بالدليل المطلوب.' : 'Evidence version linked to required slot.');
    await loadWorkspace();
  };

  const handleUnlinkEvidence = async (linkId: string) => {
    await unlinkChecklistEvidenceVersion(audit.id, linkId);
    setNotice(isRtl ? 'تم فك ارتباط نسخة الدليل.' : 'Evidence link removed.');
    await loadWorkspace();
  };

  const handleSaveAuthorizationGate = async () => {
    setSavingGate(true);
    setError(null);
    setNotice(null);
    try {
      await updateAuditAuthorizationGate(audit.id, {
        authorizationStatus: authStatus,
        programmeReferenceCode: authProgrammeRef.trim() || null,
        cycleLabel: authCycleLabel.trim() || null,
        issuingAuthority: authIssuingAuthority.trim() || null,
        documentTitle: authDocumentTitle.trim() || null,
        issueDate: authIssueDate.trim() || null,
        applicableUnitCode: authUnitCode.trim() || null,
        sourceDocumentId: authSourceDocumentId.trim() || null,
        sourceDocumentSha256: authSourceDocumentSha256.trim() || null,
        qmAttestationConfirmed: authQmAttested,
        attestationStatement: authAttestationStatement.trim() || null,
        changeReason: authChangeReason.trim() || null,
        notes: authNotes.trim() || null
      });
      setAuthChangeReason('');
      setNotice(isRtl ? 'تم تحديث بوابة التفويض المعتمد وتوثيق سجل المراجعة.' : 'Audit authorization gate and provenance audit log updated.');
      await loadWorkspace();
      if (onUpdated) await onUpdated();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تم رفض تحديث بوابة التفويض.' : 'Authorization gate update rejected.'));
    } finally {
      setSavingGate(false);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-xs flex items-center justify-center p-4"
      dir={isRtl ? 'rtl' : 'ltr'}
      data-testid="audit-checklist-modal"
    >
      <div className="bg-white rounded-2xl shadow-2xl border border-zu-border w-full max-w-6xl max-h-[92vh] overflow-hidden flex flex-col">
        {/* Modal Header */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/60 flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <div className="p-2 rounded-xl bg-indigo-100 text-indigo-800">
              <ClipboardCheck className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl
                  ? 'قائمة التحقق المؤسسية المعتمدة للتدقيق الداخلي — جامعة الزرقاء'
                  : 'Official Zarqa University Internal Audit Checklist'}
              </h3>
              <p className="text-[11px] text-zu-text-muted">
                {isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn} ·{' '}
                {workspace
                  ? `${workspace.checklistCode} v${workspace.checklistVersion} (${workspace.sharedDomainsCount} ${isRtl ? 'مشتركة' : 'Shared'} + ${workspace.unitSpecificDomainsCount} ${isRtl ? 'خاصة بالوحدة' : 'Unit-Specific'} · ${workspace.totalQuestions} ${isRtl ? 'سؤالاً' : 'Qs'} · ${workspace.totalRequiredEvidenceItems} ${isRtl ? 'دليلاً' : 'Evidence'})`
                  : audit.standardCode}
              </p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            {onOpenEvidenceWorkspace && (
              <button
                type="button"
                onClick={() => onOpenEvidenceWorkspace(audit)}
                className="px-3 py-1.5 rounded-lg border border-amber-300 bg-amber-50 hover:bg-amber-100 text-amber-800 text-xs font-bold flex items-center gap-1"
              >
                <FolderArchive className="w-3.5 h-3.5" />
                <span>{isRtl ? 'رفع / إدارة الأدلة' : 'Evidence Workspace'}</span>
              </button>
            )}
            <button
              type="button"
              onClick={loadWorkspace}
              disabled={loading}
              className="p-1.5 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-zu-text-muted"
              title={isRtl ? 'تحديث' : 'Refresh'}
            >
              <RefreshCw className={`w-4 h-4 ${loading ? 'animate-spin' : ''}`} />
            </button>
            <button onClick={onClose} className="p-1.5 rounded-lg hover:bg-slate-200/70 text-zu-text-muted">
              <X className="w-4 h-4" />
            </button>
          </div>
        </div>

        <div className="p-5 overflow-y-auto space-y-4 flex-1 text-xs">
          {error && (
            <div className="p-3 rounded-xl bg-rose-50 border border-rose-300 text-rose-800 flex items-center gap-2 font-semibold">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>{error}</span>
            </div>
          )}

          {notice && (
            <div className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-800 flex items-center gap-2 font-semibold">
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>{notice}</span>
            </div>
          )}

          {loading && !workspace ? (
            <div className="p-10 text-center text-zu-text-muted">
              <RefreshCw className="w-6 h-6 animate-spin mx-auto mb-2 text-indigo-600" />
              {isRtl ? 'جاري تحميل قائمة التحقق الرسمية...' : 'Loading official checklist...'}
            </div>
          ) : workspace ? (
            <>
              {/* Honest Metrics Summary Bar */}
              <div className="grid grid-cols-2 sm:grid-cols-6 gap-2.5">
                <div className="p-2.5 rounded-xl bg-indigo-50 border border-indigo-200 text-center">
                  <div className="text-base font-bold text-indigo-900">
                    {workspace.totalDomains} ({workspace.sharedDomainsCount}+{workspace.unitSpecificDomainsCount})
                  </div>
                  <div className="text-[10px] text-indigo-700">{isRtl ? 'المجالات (مشتركة+خاصة)' : 'Domains (Shared+Unit)'}</div>
                </div>
                <div className="p-2.5 rounded-xl bg-slate-50 border border-zu-border text-center">
                  <div className="text-base font-bold text-slate-900">
                    {workspace.assessedCount} / {workspace.totalQuestions}
                  </div>
                  <div className="text-[10px] text-zu-text-muted">{isRtl ? 'مُقيّم / الإجمالي' : 'Assessed / Total Qs'}</div>
                </div>
                <div className="p-2.5 rounded-xl bg-emerald-50 border border-emerald-200 text-center">
                  <div className="text-base font-bold text-emerald-800">{workspace.compliantCount}</div>
                  <div className="text-[10px] text-emerald-700">{isRtl ? 'مطابق' : 'Compliant'}</div>
                </div>
                <div className="p-2.5 rounded-xl bg-rose-50 border border-rose-200 text-center">
                  <div className="text-base font-bold text-rose-800">{workspace.nonCompliantCount}</div>
                  <div className="text-[10px] text-rose-700">{isRtl ? 'غير مطابق' : 'Non-Compliant'}</div>
                </div>
                <div className="p-2.5 rounded-xl bg-amber-50 border border-amber-200 text-center">
                  <div className="text-base font-bold text-amber-900">{workspace.notAssessedCount}</div>
                  <div className="text-[10px] text-amber-800">{isRtl ? 'غير مُقيّم (NotAssessed)' : 'NotAssessed'}</div>
                </div>
                <div className="p-2.5 rounded-xl bg-blue-50 border border-blue-200 text-center">
                  <div className="text-base font-bold text-blue-900">
                    {workspace.coveredRequiredEvidenceItems} / {workspace.totalRequiredEvidenceItems}
                  </div>
                  <div className="text-[10px] text-blue-700">{isRtl ? 'الأدلة المغطاة' : 'Evidence Covered'}</div>
                </div>
              </div>

              <div className="p-2.5 rounded-lg bg-slate-900 text-white text-[11px] flex flex-wrap items-center justify-between gap-2">
                <span>
                  {isRtl
                    ? 'ضابط الحوكمة: قائمة التحقق المؤسسية مستقلة تماماً عن بنود مواصفة ISO المعيارية، والبنود غير المقيّمة (NotAssessed) لا تُحتسب كمطابق إطلاقاً.'
                    : 'Governance Rule: Institutional Checklist is strictly separate from ISO normative clauses. NotAssessed items NEVER count as compliant.'}
                </span>
                <span className="font-mono text-emerald-300" dir="ltr">
                  Form: {workspace.sourceFormCode}
                </span>
              </div>

              {/* Current Cycle Authorization Gate */}
              <div className="p-3.5 rounded-xl border border-amber-300 bg-amber-50/40 space-y-2.5">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex items-center gap-1.5 font-bold text-amber-950">
                    <ShieldAlert className="w-4 h-4 text-amber-700" />
                    <span>
                      {isRtl
                        ? 'بوابة تفويض الدورة الحالية (منع الاعتماد على المرجع التاريخي TOP-0365 / 2025-2026)'
                        : 'Current Audit Cycle Authorization Gate (Rejects Historical TOP-0365)'}
                    </span>
                  </div>
                  <div className="flex flex-wrap items-center gap-1.5">
                    <span className="px-2 py-0.5 rounded bg-indigo-50 border border-indigo-300 font-mono text-[10px] font-bold text-indigo-900">
                      {isRtl ? 'الدورة النشطة:' : 'Active Cycle:'} {activeCycle}
                    </span>
                    <span
                      data-testid="auth-provenance-status-badge"
                      className="px-2 py-0.5 rounded bg-slate-100 border border-slate-300 font-mono text-[10px] font-bold text-slate-800"
                    >
                      {workspace.authorizationGate.provenanceStatus || 'Unverified'}
                    </span>
                    <span className="px-2 py-0.5 rounded bg-white border border-amber-300 font-mono text-[10px] font-bold">
                      {workspace.authorizationGate.authorizationStatus}
                    </span>
                  </div>
                </div>

                <div className="p-2 rounded bg-white/80 border border-amber-200 text-[11px] text-amber-950">
                  {isRtl
                    ? (workspace.authorizationGate.verificationDisclosureAr ||
                        'تنويه حوكمة: الاعتماد يستند إلى مرجع وثيقة مُقرّ من مدير الجودة (بيانات وصفية لأرشيف خارجي وإقرار مدير الجودة)؛ ولا يتوفر في الإصدار الأول استرجاع آلي للملف أو فحص بايتاته أو ربط تحقق خارجي مع سجل قرارات الجامعة.')
                    : (workspace.authorizationGate.verificationDisclosureEn ||
                        'Governance Notice: Authorization relies on a QM-attested document reference (externally archived metadata + Quality Manager attestation); automated file retrieval, byte-hash checking, or external university registry verification is not available in V1.')}
                </div>

                <div className="grid grid-cols-1 md:grid-cols-4 gap-2">
                  <select
                    value={authStatus}
                    onChange={e => setAuthStatus(e.target.value)}
                    disabled={!canMutate || savingGate}
                    aria-label="Authorization Gate Status"
                    className="p-1.5 border border-zu-border rounded bg-white"
                  >
                    <option value="PendingCurrentAuthorization">PendingCurrentAuthorization</option>
                    <option value="DiagnosticPreAuditOnly">DiagnosticPreAuditOnly</option>
                    <option value="AuthorizedByReference">AuthorizedByReference</option>
                  </select>
                  <input
                    value={authProgrammeRef}
                    onChange={e => setAuthProgrammeRef(e.target.value)}
                    disabled={!canMutate || savingGate}
                    aria-label="Programme Reference Code"
                    placeholder={isRtl ? 'رقم البرنامج المعتمد للدورة الحالية (مثال: ZU-PRG-2026-Q4)' : 'Current programme ref (e.g. ZU-PRG-2026-Q4)'}
                    className="p-1.5 border border-zu-border rounded bg-white"
                  />
                  <input
                    value={authCycleLabel}
                    onChange={e => setAuthCycleLabel(e.target.value)}
                    disabled={!canMutate || savingGate}
                    aria-label="Academic Cycle Label"
                    placeholder={isRtl ? `الدورة الأكاديمية (${activeCycle})` : `Academic cycle (${activeCycle})`}
                    className="p-1.5 border border-zu-border rounded bg-white"
                  />
                  <input
                    value={authUnitCode}
                    onChange={e => setAuthUnitCode(e.target.value)}
                    disabled={!canMutate || savingGate}
                    aria-label="Applicable Unit"
                    placeholder={isRtl ? 'رمز الوحدة (HEALTH_CENTER)' : 'Applicable unit (HEALTH_CENTER)'}
                    className="p-1.5 border border-zu-border rounded bg-white"
                  />
                </div>

                {authStatus !== 'DiagnosticPreAuditOnly' && (
                  <div className="space-y-2 pt-1 border-t border-amber-200/80">
                    <div className="grid grid-cols-1 md:grid-cols-4 gap-2">
                      <input
                        value={authIssuingAuthority}
                        onChange={e => setAuthIssuingAuthority(e.target.value)}
                        disabled={!canMutate || savingGate}
                        aria-label="Issuing Authority"
                        placeholder={isRtl ? 'الجهة المُصدرة للوثيقة الداعمة' : 'Issuing Authority'}
                        className="p-1.5 border border-zu-border rounded bg-white"
                      />
                      <input
                        value={authDocumentTitle}
                        onChange={e => setAuthDocumentTitle(e.target.value)}
                        disabled={!canMutate || savingGate}
                        aria-label="Document Title"
                        placeholder={isRtl ? 'عنوان قرار / كتاب التفويض' : 'Supporting Document Title'}
                        className="p-1.5 border border-zu-border rounded bg-white"
                      />
                      <input
                        type="date"
                        value={authIssueDate}
                        onChange={e => setAuthIssueDate(e.target.value)}
                        disabled={!canMutate || savingGate}
                        aria-label="Issue Date"
                        className="p-1.5 border border-zu-border rounded bg-white"
                      />
                      <input
                        value={authSourceDocumentId}
                        onChange={e => setAuthSourceDocumentId(e.target.value)}
                        disabled={!canMutate || savingGate}
                        aria-label="Source Document ID"
                        placeholder={isRtl ? 'مرجع الوثيقة المُقرّ من مدير الجودة (معرف الأرشيف الخارجي)' : 'QM-attested document reference (External Archive ID)'}
                        className="p-1.5 border border-zu-border rounded bg-white"
                      />
                    </div>
                    <div className="grid grid-cols-1 md:grid-cols-3 gap-2">
                      <input
                        value={authSourceDocumentSha256}
                        onChange={e => setAuthSourceDocumentSha256(e.target.value)}
                        disabled={!canMutate || savingGate}
                        aria-label="Source Document SHA256"
                        placeholder={isRtl ? 'SHA-256 للوثيقة (اختياري - وصف خارجي غير مفحوص بالبايت)' : 'Doc Ref SHA-256 (optional metadata; not byte-checked)'}
                        className="p-1.5 border border-zu-border rounded bg-white font-mono text-[11px]"
                        dir="ltr"
                      />
                      <input
                        value={authAttestationStatement}
                        onChange={e => setAuthAttestationStatement(e.target.value)}
                        disabled={!canMutate || savingGate}
                        aria-label="Attestation Statement"
                        placeholder={isRtl ? 'نص إقرار مدير الجودة بالوثيقة المرجعية' : 'QM Attestation Statement'}
                        className="p-1.5 border border-zu-border rounded bg-white"
                      />
                      <input
                        value={authChangeReason}
                        onChange={e => setAuthChangeReason(e.target.value)}
                        disabled={!canMutate || savingGate}
                        aria-label="Change Reason"
                        placeholder={isRtl ? 'سبب التحديث / التعديل' : 'Change Reason (audit trail)'}
                        className="p-1.5 border border-zu-border rounded bg-white"
                      />
                    </div>
                    <label className="flex items-center gap-2 text-[11px] font-semibold text-amber-950 cursor-pointer">
                      <input
                        type="checkbox"
                        checked={authQmAttested}
                        onChange={e => setAuthQmAttested(e.target.checked)}
                        disabled={!canMutate || savingGate}
                        aria-label="QM Attestation Confirmed"
                      />
                      <span>
                        {isRtl
                          ? 'أقر بصفتي مدير الجودة بمطابقة الوثيقة المرجعية للدورة النشطة (2026/2027) ونطاق المركز الصحي داخلياً.'
                          : 'Quality Manager Attestation: I attest the referenced university authorization document supports cycle 2026/2027 and HEALTH_CENTER (internal record; no external registry check).'}
                      </span>
                    </label>
                  </div>
                )}

                <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                  <button
                    type="button"
                    onClick={() => setShowGateHistory(!showGateHistory)}
                    className="text-[11px] font-semibold text-indigo-700 hover:underline"
                  >
                    {showGateHistory
                      ? (isRtl ? `إخفاء سجل أحداث التفويض (${gateHistory.length})` : `Hide Authorization History (${gateHistory.length})`)
                      : (isRtl ? `عرض سجل أحداث التفويض (${gateHistory.length})` : `Show Authorization History (${gateHistory.length})`)}
                  </button>
                  {canMutate && (
                    <button
                      type="button"
                      onClick={handleSaveAuthorizationGate}
                      disabled={savingGate}
                      className="px-3 py-1.5 rounded bg-amber-700 hover:bg-amber-800 text-white font-bold disabled:opacity-50"
                    >
                      {savingGate ? '...' : (isRtl ? 'تحديث بوابة التفويض' : 'Update Gate')}
                    </button>
                  )}
                </div>

                {showGateHistory && (
                  <div className="p-2.5 rounded-lg bg-white border border-amber-200 space-y-1.5 max-h-40 overflow-y-auto text-[11px]">
                    {gateHistory.length === 0 ? (
                      <div className="text-zu-text-muted">
                        {isRtl ? 'لا توجد تحديثات مسجلة لبوابة التفويض بعد.' : 'No authorization gate history events recorded yet.'}
                      </div>
                    ) : (
                      gateHistory.map(ev => (
                        <div key={ev.id} className="p-1.5 rounded bg-slate-50 border border-slate-200 flex flex-wrap justify-between gap-2">
                          <span>
                            Rev #{ev.revisionNumber}: {ev.previousAuthorizationStatus || '-'} → <strong>{ev.newAuthorizationStatus}</strong> ({ev.newProvenanceStatus})
                            {ev.programmeReferenceCode ? ` · ${ev.programmeReferenceCode}` : ''}
                            {ev.sourceDocumentId ? ` · Doc: ${ev.sourceDocumentId}` : ''}
                          </span>
                          <span className="text-zu-text-muted font-mono">
                            {new Date(ev.recordedAtUtc).toISOString().slice(0, 19).replace('T', ' ')}
                          </span>
                        </div>
                      ))
                    )}
                  </div>
                )}

                {hasHistoricalTop0365Conflict && (
                  <p className="text-[11px] font-bold text-rose-700">
                    {isRtl
                      ? `تحذير: الدورات التاريخية (2025/2026 / TOP-0365 / 2024/2025) مرفوضة تماماً للدورة النشطة ${activeCycle}.`
                      : `Warning: Historical cycles (TOP-0365 / 2025/2026 / 2024/2025) are strictly rejected for active cycle ${activeCycle}.`}
                  </p>
                )}
              </div>

              {/* Historical Health Center Baseline Accordion */}
              <div className="rounded-xl border border-zu-border bg-slate-50/70">
                <button
                  type="button"
                  onClick={() => setShowHistorical(!showHistorical)}
                  className="w-full p-3 flex items-center justify-between text-start font-bold text-zu-text"
                >
                  <span className="flex items-center gap-2">
                    <Archive className="w-4 h-4 text-slate-600" />
                    <span>
                      {isRtl
                        ? `المرجع التاريخي لملف المركز الصحي (${workspace.historicalBaseline.length} وثائق أرشيفية — استرشادي فقط ولا يملأ التقييمات)`
                        : `Historical Health Center Baseline (${workspace.historicalBaseline.length} Records — Reference Only)`}
                    </span>
                  </span>
                  {showHistorical ? <ChevronUp className="w-4 h-4" /> : <ChevronDown className="w-4 h-4" />}
                </button>
                {showHistorical && (
                  <div className="p-3 pt-0 grid grid-cols-1 md:grid-cols-2 gap-2">
                    {workspace.historicalBaseline.map(hr => (
                      <div key={hr.id} className="p-2.5 rounded-lg bg-white border border-zu-border space-y-1 text-[11px]">
                        <div className="flex items-center justify-between gap-2">
                          <span dir="ltr" className="font-mono font-bold text-indigo-800">
                            {hr.recordCode} {hr.formCode ? `· ${hr.formCode}` : ''}
                          </span>
                          <span className="px-1.5 py-0.5 rounded bg-slate-100 text-slate-700 font-mono text-[10px]">
                            {hr.classification}
                          </span>
                        </div>
                        <div className="font-bold text-zu-text">{isRtl ? hr.documentTitleAr : hr.documentTitleEn}</div>
                        <div className="text-rose-800">{isRtl ? hr.signoffGapSummaryAr : hr.signoffGapSummaryEn}</div>
                        {hr.handwrittenNotesSummaryAr && (
                          <div className="text-zu-text-muted italic">{hr.handwrittenNotesSummaryAr}</div>
                        )}
                      </div>
                    ))}
                  </div>
                )}
              </div>

              {/* Filter & Search Bar */}
              <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                <div className="flex flex-wrap gap-1.5">
                  {([
                    { key: 'all', ar: `الكل (${workspace.totalDomains} مجالاً)`, en: `All (${workspace.totalDomains})` },
                    { key: 'Shared', ar: `المجالات المشتركة (${workspace.sharedDomainsCount})`, en: `Shared (${workspace.sharedDomainsCount})` },
                    { key: 'UnitSpecific', ar: `المركز الصحي (${workspace.unitSpecificDomainsCount})`, en: `Health Center (${workspace.unitSpecificDomainsCount})` },
                    { key: 'NotAssessed', ar: `NotAssessed (${workspace.notAssessedCount})`, en: `NotAssessed (${workspace.notAssessedCount})` },
                    { key: 'مطابق', ar: `مطابق (${workspace.compliantCount})`, en: `مطابق (${workspace.compliantCount})` },
                    { key: 'غير مطابق', ar: `غير مطابق (${workspace.nonCompliantCount})`, en: `غير مطابق (${workspace.nonCompliantCount})` }
                  ] as { key: ChecklistFilterMode; ar: string; en: string }[]).map(tab => (
                    <button
                      key={tab.key}
                      type="button"
                      onClick={() => setFilterMode(tab.key)}
                      className={`px-2.5 py-1 rounded-lg border text-[11px] font-bold transition-colors ${
                        filterMode === tab.key
                          ? 'bg-indigo-700 text-white border-indigo-700'
                          : 'bg-white text-zu-text border-zu-border hover:bg-slate-50'
                      }`}
                    >
                      {isRtl ? tab.ar : tab.en}
                    </button>
                  ))}
                </div>

                <div className="relative min-w-[220px]">
                  <Search className="w-3.5 h-3.5 text-zu-text-muted absolute top-2 start-2.5" />
                  <input
                    value={searchTerm}
                    onChange={e => setSearchTerm(e.target.value)}
                    placeholder={isRtl ? 'بحث في الأسئلة أو المجالات...' : 'Search questions or domains...'}
                    className="w-full ps-8 pe-3 py-1 border border-zu-border rounded-lg bg-white text-[11px]"
                  />
                </div>
              </div>

              {/* Domain Accordions (9 Shared + 4 HEALTH_CENTER) */}
              <div className="space-y-3">
                {filteredDomains.map(domain => {
                  const isExpanded = expandedDomains[domain.domainCode] ?? true;
                  return (
                    <div
                      key={domain.domainId}
                      data-testid={`checklist-domain-${domain.domainCode}`}
                      className="rounded-xl border border-zu-border bg-zu-subtle/20 overflow-hidden"
                    >
                      <button
                        type="button"
                        onClick={() =>
                          setExpandedDomains(prev => ({ ...prev, [domain.domainCode]: !isExpanded }))
                        }
                        className="w-full p-3.5 flex flex-wrap items-center justify-between gap-2 text-start bg-white hover:bg-slate-50 border-b border-zu-border/70"
                      >
                        <div className="flex flex-wrap items-center gap-2">
                          <span dir="ltr" className="px-2 py-0.5 rounded bg-indigo-900 text-white font-mono text-[11px] font-bold">
                            {domain.domainCode}
                          </span>
                          <span
                            className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                              domain.domainScope === 'Shared'
                                ? 'bg-blue-100 text-blue-800'
                                : 'bg-teal-100 text-teal-900'
                            }`}
                          >
                            {domain.domainScope === 'Shared'
                              ? isRtl ? 'مجال مشترك (Shared)' : 'Shared Domain'
                              : isRtl ? 'خاص بالمركز الصحي (UnitSpecific)' : 'HEALTH_CENTER Specific'}
                          </span>
                          <span className="font-bold text-sm text-zu-text">
                            {isRtl ? domain.titleAr : domain.titleEn}
                          </span>
                        </div>

                        <div className="flex items-center gap-2 text-[11px]">
                          <span className="px-2 py-0.5 rounded bg-slate-100 text-slate-800 font-semibold">
                            {domain.assessedQuestions}/{domain.totalQuestions} {isRtl ? 'مُقيّم' : 'Assessed'}
                          </span>
                          <span className="px-2 py-0.5 rounded bg-blue-50 text-blue-800 font-semibold">
                            {domain.requiredEvidenceSlots.length} {isRtl ? 'أدلة' : 'Evidence'}
                          </span>
                          {isExpanded ? <ChevronUp className="w-4 h-4" /> : <ChevronDown className="w-4 h-4" />}
                        </div>
                      </button>

                      {isExpanded && (
                        <div className="p-3.5 space-y-3">
                          <div className="space-y-2">
                            {domain.questions.map(q => (
                              <ChecklistQuestionCard
                                key={q.questionId}
                                question={q}
                                canMutate={canMutate}
                                isRtl={isRtl}
                                onSaveAssessment={handleSaveAssessment}
                                onCreateFinding={handleCreateFinding}
                              />
                            ))}
                          </div>

                          {domain.requiredEvidenceSlots.length > 0 && (
                            <div className="pt-2 border-t border-zu-border space-y-2">
                              <h5 className="font-bold text-xs text-blue-950">
                                {isRtl
                                  ? `الأدلة المطلوبة للمجال (${domain.requiredEvidenceSlots.length})`
                                  : `Domain Required Evidence Slots (${domain.requiredEvidenceSlots.length})`}
                              </h5>
                              <div className="grid grid-cols-1 gap-2">
                                {domain.requiredEvidenceSlots.map(slot => (
                                  <ChecklistEvidenceSlotCard
                                    key={slot.requiredEvidenceItemId}
                                    slot={slot}
                                    auditVersions={auditVersions}
                                    canMutate={canMutate}
                                    isRtl={isRtl}
                                    onSaveObservation={handleSaveSlot}
                                    onLinkEvidence={handleLinkEvidence}
                                    onUnlinkEvidence={handleUnlinkEvidence}
                                  />
                                ))}
                              </div>
                            </div>
                          )}
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </>
          ) : null}
        </div>
      </div>
    </div>
  );
};

